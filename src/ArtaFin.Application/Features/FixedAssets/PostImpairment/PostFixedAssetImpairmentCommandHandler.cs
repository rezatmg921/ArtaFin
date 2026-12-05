using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.PostImpairment;

public sealed class PostFixedAssetImpairmentCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    IFixedAssetRepository fixedAssetRepository,
    IFixedAssetDepreciationRunRepository depreciationRunRepository,
    IJournalEntryRepository journalEntryRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<PostFixedAssetImpairmentCommand, Guid?>
{
    public async Task<Guid?> Handle(
        PostFixedAssetImpairmentCommand command,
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
            throw new DomainException("Only an active fixed asset can be impaired.");
        if (!StringComparer.Ordinal.Equals(asset.Currency, book.BaseCurrency.Code))
            throw new JournalEntryBaseCurrencyMismatchException();

        var currentAccountingDate = book.GetAccountingDate(now);
        var accountingDate = command.AccountingDate ?? currentAccountingDate;
        if (accountingDate < asset.InServiceDate || accountingDate > currentAccountingDate)
            throw new ArgumentException(
                "Impairment accounting date must be on or after the in-service date and cannot be in the future.",
                nameof(command.AccountingDate));

        var existing = await fixedAssetRepository.GetEventByTypeAndDateAsync(
            book.Id, asset.Id, FixedAssetEventType.ImpairmentPosted, accountingDate, cancellationToken);
        if (existing is not null)
            return existing.JournalEntryId;

        var postedDepreciation = await depreciationRunRepository.GetTotalPostedAmountThroughDateAsync(
            book.Id, asset.Id, accountingDate, cancellationToken);
        var postedImpairment = await GetNetImpairmentThroughDateAsync(
            book.Id, asset.Id, accountingDate, cancellationToken);
        var postedImpairmentGross = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
            book.Id, asset.Id, FixedAssetEventType.ImpairmentPosted, accountingDate, cancellationToken);
        await EnsureNoSubsequentAssetActivityAsync(
            book.Id, asset.Id, accountingDate, postedDepreciation, postedImpairmentGross, cancellationToken);
        var impairmentLoss = FixedAssetImpairmentCalculator.CalculateLoss(
            asset.AcquisitionCost, asset.ResidualValue, postedDepreciation,
            postedImpairment, command.RecoverableAmount);

        if (asset.ImpairmentExpenseAccountId is not Guid impairmentExpenseAccountId ||
            asset.AccumulatedImpairmentAccountId is not Guid accumulatedImpairmentAccountId)
            throw new DomainException("Dedicated impairment expense and accumulated-impairment accounts must be configured before posting impairment.");

        var expenseAccount = await accountRepository.GetByIdAsync(
            book.Id, impairmentExpenseAccountId, cancellationToken);
        var accumulatedAccount = await accountRepository.GetByIdAsync(
            book.Id, accumulatedImpairmentAccountId, cancellationToken);
        if (expenseAccount is null || expenseAccount.Status != AccountStatus.Active ||
            expenseAccount.Type != AccountType.Expense ||
            expenseAccount.NormalBalance != AccountNormalBalance.Debit)
            throw new DomainException("The impairment-expense account must be an active debit-normal Expense account.");
        if (accumulatedAccount is null || accumulatedAccount.Status != AccountStatus.Active ||
            accumulatedAccount.Type != AccountType.Asset ||
            accumulatedAccount.NormalBalance != AccountNormalBalance.Credit)
            throw new DomainException("The accumulated-impairment account must be an active credit-normal Asset account.");

        var amount = new Money(impairmentLoss, asset.Currency);
        var entry = JournalEntry.Post(
            Guid.NewGuid(), book.Id, now,
            $"Impairment of fixed asset {asset.AssetNumber} - {asset.Name}",
            [
                new JournalLine(expenseAccount.Id, PostingSide.Debit, amount),
                new JournalLine(accumulatedAccount.Id, PostingSide.Credit, amount)
            ],
            accountingDate: accountingDate);
        var assetEvent = FixedAssetEvent.Create(
            Guid.NewGuid(), asset, FixedAssetEventType.ImpairmentPosted,
            accountingDate, impairmentLoss, entry.Id, currentUser.UserId, now);

        Guid? postedJournalEntryId = null;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(book.Id, ct);
            var duplicate = await fixedAssetRepository.GetEventByTypeAndDateAsync(
                book.Id, asset.Id, FixedAssetEventType.ImpairmentPosted, accountingDate, ct);
            if (duplicate is not null)
            {
                postedJournalEntryId = duplicate.JournalEntryId;
                return;
            }

            var latestDepreciation = await depreciationRunRepository.GetTotalPostedAmountThroughDateAsync(
                book.Id, asset.Id, accountingDate, ct);
            var latestImpairment = await GetNetImpairmentThroughDateAsync(
                book.Id, asset.Id, accountingDate, ct);
            var latestImpairmentGross = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
                book.Id, asset.Id, FixedAssetEventType.ImpairmentPosted, accountingDate, ct);
            await EnsureNoSubsequentAssetActivityAsync(
                book.Id, asset.Id, accountingDate, latestDepreciation, latestImpairmentGross, ct);
            var recalculatedLoss = FixedAssetImpairmentCalculator.CalculateLoss(
                asset.AcquisitionCost, asset.ResidualValue, latestDepreciation,
                latestImpairment, command.RecoverableAmount);
            if (recalculatedLoss != impairmentLoss)
                throw new DomainException(
                    "The asset carrying amount changed during impairment posting. Retry the assessment.");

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
        Guid financialBookId, Guid fixedAssetId, DateOnly accountingDate,
        decimal depreciationThroughDate, decimal impairmentPostedThroughDate,
        CancellationToken cancellationToken)
    {
        var allDepreciation = await depreciationRunRepository.GetTotalPostedAmountAsync(
            financialBookId, fixedAssetId, cancellationToken);
        var allImpairment = await fixedAssetRepository.GetTotalEventAmountAsync(
            financialBookId, fixedAssetId, FixedAssetEventType.ImpairmentPosted, cancellationToken);
        var allReversals = await fixedAssetRepository.GetTotalEventAmountAsync(
            financialBookId, fixedAssetId, FixedAssetEventType.ImpairmentReversed, cancellationToken);
        var reversalsThroughDate = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
            financialBookId, fixedAssetId, FixedAssetEventType.ImpairmentReversed,
            accountingDate, cancellationToken);
        if (allDepreciation > depreciationThroughDate ||
            allImpairment > impairmentPostedThroughDate ||
            allReversals > reversalsThroughDate)
            throw new DomainException(
                "A backdated impairment cannot be posted after later depreciation or impairment activity. Reverse or repost subsequent asset transactions first.");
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
