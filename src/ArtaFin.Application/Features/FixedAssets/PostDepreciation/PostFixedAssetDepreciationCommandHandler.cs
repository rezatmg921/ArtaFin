using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.PostDepreciation;

public sealed class PostFixedAssetDepreciationCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    IFixedAssetRepository fixedAssetRepository,
    IFixedAssetDepreciationPolicyRepository policyRepository,
    IFixedAssetDepreciationRunRepository runRepository,
    IJournalEntryRepository journalEntryRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<PostFixedAssetDepreciationCommand, Guid?>
{
    public async Task<Guid?> Handle(
        PostFixedAssetDepreciationCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.FinancialBookId == Guid.Empty || command.FixedAssetId == Guid.Empty)
            throw new ArgumentException("Financial book and fixed asset ids are required.");
        if (command.PeriodStart == default || command.PeriodStart.Day != 1)
            throw new ArgumentException("Depreciation period must be the first day of a month.", nameof(command.PeriodStart));

        var book = await financialBookRepository.GetByIdAsync(command.FinancialBookId, cancellationToken);
        if (book is null)
            throw new JournalEntryAccessDeniedException();

        var now = timeProvider.GetUtcNow();
        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var membership = await financialBookRepository.GetMemberAsync(book.Id, currentUser.UserId, cancellationToken);
            if (membership is null || !membership.CanPostJournalEntriesAt(now))
                throw new JournalEntryAccessDeniedException();
        }

        var asset = await fixedAssetRepository.GetForUpdateAsync(book.Id, command.FixedAssetId, cancellationToken);
        if (asset is null)
            return null;

        // A retry of the final period must still return its original journal entry
        // after the asset has transitioned to FullyDepreciated.
        var previouslyPosted = await runRepository.GetByPeriodAsync(
            book.Id, asset.Id, command.PeriodStart, cancellationToken);
        if (previouslyPosted is not null)
            return previouslyPosted.JournalEntryId;

        if (asset.Status != FixedAssetStatus.Active)
            throw new DomainException("Only an active fixed asset can be depreciated.");
        if (!StringComparer.Ordinal.Equals(asset.Currency, book.BaseCurrency.Code))
            throw new JournalEntryBaseCurrencyMismatchException();

        var currentAccountingDate = book.GetAccountingDate(now);
        var accountingDate = command.AccountingDate ?? currentAccountingDate;
        var periodEnd = command.PeriodStart.AddMonths(1).AddDays(-1);
        if (accountingDate < command.PeriodStart ||
            accountingDate > periodEnd ||
            accountingDate > currentAccountingDate)
            throw new ArgumentException(
                "Depreciation accounting date must fall within the requested month and cannot be in the future.",
                nameof(command.AccountingDate));

        var scheduleStart = new DateOnly(asset.InServiceDate.Year, asset.InServiceDate.Month, 1);
        var policy = await policyRepository.GetEffectiveAsync(book.Id, scheduleStart, cancellationToken);
        if (policy is null)
            throw new DomainException("No depreciation policy was effective when this asset entered service.");

        var schedule = FixedAssetDepreciationSchedule.Calculate(asset, policy);
        var scheduledPeriod = schedule.SingleOrDefault(item => item.Period == command.PeriodStart);
        if (scheduledPeriod is null)
            throw new DomainException("The requested period is outside the fixed asset depreciation schedule.");

        var currency = Currency.FromCode(asset.Currency);
        foreach (var priorPeriod in schedule.Where(item => item.Period < command.PeriodStart))
        {
            var priorRun = await runRepository.GetByPeriodAsync(
                book.Id, asset.Id, priorPeriod.Period, cancellationToken);
            if (priorRun is not null)
                continue;

            // A period in which impairment had already reduced carrying amount to
            // residual value has no depreciation journal to post. Such zero-value
            // periods do not block a later period (or a later impairment reversal).
            var priorPeriodOpeningDate = priorPeriod.Period.AddDays(-1);
            var depreciationThroughPriorPeriod = await runRepository.GetTotalPostedAmountThroughDateAsync(
                book.Id, asset.Id, priorPeriodOpeningDate, cancellationToken);
            var impairmentThroughPriorPeriod = await GetNetImpairmentThroughDateAsync(
                book.Id, asset.Id, priorPeriodOpeningDate, cancellationToken);
            var priorAmount = FixedAssetImpairmentCalculator.CalculateNextDepreciationAmount(
                asset.AcquisitionCost, asset.ResidualValue, depreciationThroughPriorPeriod,
                impairmentThroughPriorPeriod,
                schedule.Count(item => item.Period >= priorPeriod.Period), currency, policy.Rounding);
            if (priorAmount.Amount > 0m)
                throw new DomainException(
                    "Depreciation periods must be posted in chronological order. Post every earlier period with a non-zero depreciation amount first.");
        }

        // Impairment is allocated prospectively over the remaining scheduled periods.
        // Previously posted depreciation and impairment events remain immutable.
        var priorPeriodEnd = command.PeriodStart.AddDays(-1);
        var alreadyDepreciated = await runRepository.GetTotalPostedAmountThroughDateAsync(
            book.Id, asset.Id, priorPeriodEnd, cancellationToken);
        var alreadyImpaired = await GetNetImpairmentThroughDateAsync(
            book.Id, asset.Id, priorPeriodEnd, cancellationToken);
        await EnsureNoSubsequentAssetActivityAsync(
            book.Id, asset.Id, accountingDate, alreadyDepreciated, cancellationToken);
        var remainingPeriods = schedule.Count(item => item.Period >= command.PeriodStart);
        var nextDepreciationAmount = FixedAssetImpairmentCalculator.CalculateNextDepreciationAmount(
            asset.AcquisitionCost, asset.ResidualValue, alreadyDepreciated,
            alreadyImpaired, remainingPeriods, currency, policy.Rounding);
        var period = scheduledPeriod with
        {
            DepreciationAmount = nextDepreciationAmount
        };
        if (period.DepreciationAmount.Amount <= 0m)
        {
            // Serialize the no-op decision with impairment reversals and other
            // depreciation postings. If the basis changed and this period now has
            // a positive amount, require a retry so the journal is built from the
            // locked, current assessment rather than silently skipping depreciation.
            Guid? existingJournalEntryId = null;
            await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await unitOfWork.AcquireFinancialBookPeriodLockAsync(book.Id, ct);
                var existing = await runRepository.GetByPeriodAsync(
                    book.Id, asset.Id, command.PeriodStart, ct);
                if (existing is not null)
                {
                    existingJournalEntryId = existing.JournalEntryId;
                    return;
                }

                var latestDepreciation = await runRepository.GetTotalPostedAmountThroughDateAsync(
                    book.Id, asset.Id, priorPeriodEnd, ct);
                var latestImpairment = await GetNetImpairmentThroughDateAsync(
                    book.Id, asset.Id, priorPeriodEnd, ct);
                await EnsureNoSubsequentAssetActivityAsync(
                    book.Id, asset.Id, accountingDate, latestDepreciation, ct);
                var latestAmount = FixedAssetImpairmentCalculator.CalculateNextDepreciationAmount(
                    asset.AcquisitionCost, asset.ResidualValue, latestDepreciation,
                    latestImpairment, remainingPeriods, currency, policy.Rounding);
                if (latestAmount.Amount > 0m)
                    throw new DomainException(
                        "The asset depreciation basis changed while evaluating a zero-value period. Retry the depreciation run.");
            }, cancellationToken);
            return existingJournalEntryId;
        }

        var expenseAccount = await accountRepository.GetByIdAsync(
            book.Id, asset.DepreciationExpenseAccountId, cancellationToken);
        var accumulatedAccount = await accountRepository.GetByIdAsync(
            book.Id, asset.AccumulatedDepreciationAccountId, cancellationToken);
        if (expenseAccount is null || expenseAccount.Status != AccountStatus.Active ||
            expenseAccount.Type != AccountType.Expense ||
            expenseAccount.NormalBalance != AccountNormalBalance.Debit)
            throw new DomainException("The depreciation expense account must be an active debit-normal Expense account.");
        if (accumulatedAccount is null || accumulatedAccount.Status != AccountStatus.Active ||
            accumulatedAccount.Type != AccountType.Asset ||
            accumulatedAccount.NormalBalance != AccountNormalBalance.Credit)
            throw new DomainException("The accumulated-depreciation account must be an active credit-normal Asset account.");

        var entry = JournalEntry.Post(
            Guid.NewGuid(), book.Id, now,
            $"Depreciation of fixed asset {asset.AssetNumber} - {asset.Name} ({command.PeriodStart:yyyy-MM})",
            [
                new JournalLine(expenseAccount.Id, PostingSide.Debit, period.DepreciationAmount),
                new JournalLine(accumulatedAccount.Id, PostingSide.Credit, period.DepreciationAmount)
            ],
            accountingDate: accountingDate);

        var assetEvent = FixedAssetEvent.Create(
            Guid.NewGuid(), asset, FixedAssetEventType.DepreciationPosted,
            accountingDate, period.DepreciationAmount.Amount, entry.Id,
            currentUser.UserId, now);
        var run = FixedAssetDepreciationRun.Create(
            Guid.NewGuid(), asset, period, accountingDate, entry.Id, currentUser.UserId, now);

        Guid? postedJournalEntryId = null;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(book.Id, ct);

            // The same book lock is used by every depreciation posting and policy
            // version allocation. The unique database key remains the final guard.
            var existing = await runRepository.GetByPeriodAsync(
                book.Id, asset.Id, command.PeriodStart, ct);
            if (existing is not null)
            {
                postedJournalEntryId = existing.JournalEntryId;
                return;
            }

            var alreadyDepreciated = await runRepository.GetTotalPostedAmountThroughDateAsync(
                book.Id, asset.Id, priorPeriodEnd, ct);
            var impairmentTotal = await GetNetImpairmentThroughDateAsync(
                book.Id, asset.Id, priorPeriodEnd, ct);
            await EnsureNoSubsequentAssetActivityAsync(
                book.Id, asset.Id, accountingDate, alreadyDepreciated, ct);
            var recalculatedAmount = FixedAssetImpairmentCalculator.CalculateNextDepreciationAmount(
                asset.AcquisitionCost, asset.ResidualValue, alreadyDepreciated,
                impairmentTotal, schedule.Count(item => item.Period >= command.PeriodStart),
                currency, policy.Rounding);
            if (recalculatedAmount.Amount != period.DepreciationAmount.Amount)
                throw new DomainException(
                    "The asset depreciation basis changed while posting. Retry the depreciation run.");
            var depreciableBase = asset.AcquisitionCost - asset.ResidualValue - impairmentTotal;
            if (alreadyDepreciated + period.DepreciationAmount.Amount > depreciableBase)
                throw new DomainException("Posting this period would exceed the remaining depreciable base.");

            await unitOfWork.EnsureAccountingDateIsOpenAsync(book.Id, accountingDate, ct);
            await unitOfWork.EnsureCanPostJournalEntriesAsync(
                book.Id, book.OwnerId, currentUser.UserId, now, ct);
            await unitOfWork.EnsureCanPostAsync(book.Id, entry.Lines, ct);

            await journalEntryRepository.AddAsync(entry, ct);
            await fixedAssetRepository.AddEventAsync(assetEvent, ct);
            await runRepository.AddAsync(run, ct);

            if (alreadyDepreciated + period.DepreciationAmount.Amount == depreciableBase)
                asset.MarkFullyDepreciated();

            await unitOfWork.SaveChangesAsync(ct);
            postedJournalEntryId = entry.Id;
        }, cancellationToken);

        return postedJournalEntryId;
    }

    private async Task EnsureNoSubsequentAssetActivityAsync(
        Guid financialBookId, Guid fixedAssetId, DateOnly throughDate,
        decimal depreciationThroughDate, CancellationToken cancellationToken)
    {
        var allDepreciation = await runRepository.GetTotalPostedAmountAsync(
            financialBookId, fixedAssetId, cancellationToken);
        var allImpairment = await fixedAssetRepository.GetTotalEventAmountAsync(
            financialBookId, fixedAssetId, FixedAssetEventType.ImpairmentPosted, cancellationToken);
        var allReversals = await fixedAssetRepository.GetTotalEventAmountAsync(
            financialBookId, fixedAssetId, FixedAssetEventType.ImpairmentReversed, cancellationToken);
        var impairmentThroughDate = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
            financialBookId, fixedAssetId, FixedAssetEventType.ImpairmentPosted, throughDate, cancellationToken);
        var reversalsThroughDate = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
            financialBookId, fixedAssetId, FixedAssetEventType.ImpairmentReversed, throughDate, cancellationToken);
        if (allDepreciation > depreciationThroughDate ||
            allImpairment > impairmentThroughDate ||
            allReversals > reversalsThroughDate)
            throw new DomainException(
                "A backdated depreciation run cannot be posted after later depreciation or impairment activity. Reverse or repost subsequent asset transactions first.");
    }

    private async Task<decimal> GetNetImpairmentThroughDateAsync(
        Guid financialBookId, Guid fixedAssetId, DateOnly throughDate, CancellationToken cancellationToken)
    {
        var posted = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
            financialBookId, fixedAssetId, FixedAssetEventType.ImpairmentPosted, throughDate, cancellationToken);
        var reversed = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
            financialBookId, fixedAssetId, FixedAssetEventType.ImpairmentReversed, throughDate, cancellationToken);
        var net = posted - reversed;
        if (net < 0m)
            throw new DomainException("Posted impairment reversals exceed recognized impairment.");
        return net;
    }
}
