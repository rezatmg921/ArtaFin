using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.ReverseImpairment;

public sealed class ReverseFixedAssetImpairmentCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    IFixedAssetRepository fixedAssetRepository,
    IFixedAssetDepreciationPolicyRepository policyRepository,
    IFixedAssetDepreciationRunRepository depreciationRunRepository,
    IJournalEntryRepository journalEntryRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<ReverseFixedAssetImpairmentCommand, Guid?>
{
    public async Task<Guid?> Handle(
        ReverseFixedAssetImpairmentCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.FinancialBookId == Guid.Empty || command.FixedAssetId == Guid.Empty)
            throw new ArgumentException("Financial book and fixed asset ids are required.");
        if (command.RecoverableAmount < 0m || command.RecoverableAmount > 9999999999999999.99m)
            throw new ArgumentOutOfRangeException(nameof(command.RecoverableAmount));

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
        if (asset.Status != FixedAssetStatus.Active)
            throw new DomainException("Only an active fixed asset can have its impairment reversed.");
        if (!StringComparer.Ordinal.Equals(asset.Currency, book.BaseCurrency.Code))
            throw new JournalEntryBaseCurrencyMismatchException();

        var currentAccountingDate = book.GetAccountingDate(now);
        var accountingDate = command.AccountingDate ?? currentAccountingDate;
        if (accountingDate < asset.InServiceDate || accountingDate > currentAccountingDate)
            throw new ArgumentException(
                "Impairment reversal date must be on or after the in-service date and cannot be in the future.",
                nameof(command.AccountingDate));

        var existing = await fixedAssetRepository.GetEventByTypeAndDateAsync(
            book.Id, asset.Id, FixedAssetEventType.ImpairmentReversed, accountingDate, cancellationToken);
        if (existing is not null)
            return existing.JournalEntryId;

        if (asset.AccumulatedImpairmentAccountId is not Guid reserveId ||
            asset.ImpairmentExpenseAccountId is not Guid expenseId)
            throw new DomainException("Dedicated impairment accounts must be configured before reversing impairment.");

        var reserve = await GetRequiredAccount(book.Id, reserveId, cancellationToken);
        var expense = await GetRequiredAccount(book.Id, expenseId, cancellationToken);
        if (reserve.Type != AccountType.Asset || reserve.NormalBalance != AccountNormalBalance.Credit)
            throw new DomainException("Accumulated-impairment account must be a credit-normal Asset account.");
        if (expense.Type != AccountType.Expense || expense.NormalBalance != AccountNormalBalance.Debit)
            throw new DomainException("Impairment-expense account must be a debit-normal Expense account.");

        var scheduleStart = new DateOnly(asset.InServiceDate.Year, asset.InServiceDate.Month, 1);
        var policy = await policyRepository.GetEffectiveAsync(book.Id, scheduleStart, cancellationToken);
        if (policy is null)
            throw new DomainException("No depreciation policy was effective when this asset entered service.");
        var originalSchedule = FixedAssetDepreciationSchedule.Calculate(asset, policy);
        var noImpairmentDepreciation = originalSchedule
            .Where(period => period.Period <= new DateOnly(accountingDate.Year, accountingDate.Month, 1))
            .Sum(period => period.DepreciationAmount.Amount);
        var carryingWithoutImpairment = asset.AcquisitionCost - noImpairmentDepreciation;

        var postedDepreciation = await depreciationRunRepository.GetTotalPostedAmountThroughDateAsync(
            book.Id, asset.Id, accountingDate, cancellationToken);
        var postedImpairment = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
            book.Id, asset.Id, FixedAssetEventType.ImpairmentPosted, accountingDate, cancellationToken);
        var priorReversals = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
            book.Id, asset.Id, FixedAssetEventType.ImpairmentReversed, accountingDate, cancellationToken);
        await EnsureNoSubsequentAssetActivityAsync(
            book.Id, asset.Id, postedDepreciation, postedImpairment, priorReversals, cancellationToken);
        var netImpairment = postedImpairment - priorReversals;
        if (netImpairment < 0m)
            throw new DomainException("Posted impairment reversals exceed recognized impairment.");
        var currentCarryingAmount = asset.AcquisitionCost - postedDepreciation - netImpairment;
        var reversalAmount = FixedAssetImpairmentCalculator.CalculateReversalAmount(
            currentCarryingAmount, command.RecoverableAmount,
            carryingWithoutImpairment, netImpairment);
        if (reversalAmount <= 0m)
            throw new DomainException("There is no eligible impairment reversal under the IAS 36 limits.");

        var money = new Money(reversalAmount, asset.Currency);
        var entry = JournalEntry.Post(
            Guid.NewGuid(), book.Id, now,
            $"Reversal of impairment of fixed asset {asset.AssetNumber} - {asset.Name}",
            [
                new JournalLine(reserve.Id, PostingSide.Debit, money),
                new JournalLine(expense.Id, PostingSide.Credit, money)
            ],
            accountingDate: accountingDate);
        var assetEvent = FixedAssetEvent.Create(
            Guid.NewGuid(), asset, FixedAssetEventType.ImpairmentReversed,
            accountingDate, reversalAmount, entry.Id, currentUser.UserId, now);

        Guid? postedJournalEntryId = null;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(book.Id, ct);
            var duplicate = await fixedAssetRepository.GetEventByTypeAndDateAsync(
                book.Id, asset.Id, FixedAssetEventType.ImpairmentReversed, accountingDate, ct);
            if (duplicate is not null)
            {
                postedJournalEntryId = duplicate.JournalEntryId;
                return;
            }

            var latestDepreciation = await depreciationRunRepository.GetTotalPostedAmountThroughDateAsync(
                book.Id, asset.Id, accountingDate, ct);
            var latestImpairment = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
                book.Id, asset.Id, FixedAssetEventType.ImpairmentPosted, accountingDate, ct);
            var latestReversals = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
                book.Id, asset.Id, FixedAssetEventType.ImpairmentReversed, accountingDate, ct);
            await EnsureNoSubsequentAssetActivityAsync(
                book.Id, asset.Id, latestDepreciation, latestImpairment, latestReversals, ct);
            var latestNetImpairment = latestImpairment - latestReversals;
            var latestCarrying = asset.AcquisitionCost - latestDepreciation - latestNetImpairment;
            var recalculated = FixedAssetImpairmentCalculator.CalculateReversalAmount(
                latestCarrying, command.RecoverableAmount, carryingWithoutImpairment, latestNetImpairment);
            if (recalculated != reversalAmount)
                throw new DomainException("The asset carrying amount changed during impairment reversal. Retry the assessment.");

            await unitOfWork.EnsureAccountingDateIsOpenAsync(book.Id, accountingDate, ct);
            await unitOfWork.EnsureCanPostJournalEntriesAsync(
                book.Id, book.OwnerId, currentUser.UserId, now, ct);
            await unitOfWork.EnsureCanPostAsync(book.Id, entry.Lines, ct);
            await journalEntryRepository.AddAsync(entry, ct);
            await fixedAssetRepository.AddEventAsync(assetEvent, ct);
            await unitOfWork.SaveChangesAsync(ct);
            postedJournalEntryId = entry.Id;
        }, cancellationToken);

        return postedJournalEntryId;
    }

    private async Task EnsureNoSubsequentAssetActivityAsync(
        Guid financialBookId, Guid fixedAssetId,
        decimal depreciationThroughDate, decimal impairmentThroughDate, decimal reversalsThroughDate,
        CancellationToken cancellationToken)
    {
        var allDepreciation = await depreciationRunRepository.GetTotalPostedAmountAsync(
            financialBookId, fixedAssetId, cancellationToken);
        var allImpairment = await fixedAssetRepository.GetTotalEventAmountAsync(
            financialBookId, fixedAssetId, FixedAssetEventType.ImpairmentPosted, cancellationToken);
        var allReversals = await fixedAssetRepository.GetTotalEventAmountAsync(
            financialBookId, fixedAssetId, FixedAssetEventType.ImpairmentReversed, cancellationToken);
        if (allDepreciation > depreciationThroughDate ||
            allImpairment > impairmentThroughDate ||
            allReversals > reversalsThroughDate)
            throw new DomainException(
                "A backdated impairment reversal cannot be posted after later depreciation or impairment activity. Reverse or repost subsequent asset transactions first.");
    }

    private async Task<Account> GetRequiredAccount(
        Guid financialBookId, Guid accountId, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(financialBookId, accountId, cancellationToken);
        if (account is null || account.Status != AccountStatus.Active)
            throw new DomainException("Each impairment reversal account must be active and belong to this financial book.");
        return account;
    }
}
