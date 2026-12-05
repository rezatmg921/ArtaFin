using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.DisposeFixedAsset;

public sealed class DisposeFixedAssetCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    IFixedAssetRepository fixedAssetRepository,
    IFixedAssetDepreciationRunRepository depreciationRunRepository,
    IJournalEntryRepository journalEntryRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<DisposeFixedAssetCommand, Guid?>
{
    public async Task<Guid?> Handle(
        DisposeFixedAssetCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.FinancialBookId == Guid.Empty || command.FixedAssetId == Guid.Empty)
            throw new ArgumentException("Financial book and fixed asset ids are required.");
        if (command.ProceedsAmount < 0m || command.ProceedsAmount > 9999999999999999.99m)
            throw new ArgumentOutOfRangeException(nameof(command.ProceedsAmount));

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

        var existingDisposal = await fixedAssetRepository.GetEventByTypeAsync(
            book.Id, asset.Id, FixedAssetEventType.Disposed, cancellationToken);
        if (existingDisposal is not null)
            return existingDisposal.JournalEntryId;

        if (asset.Status is not (FixedAssetStatus.Active or FixedAssetStatus.FullyDepreciated))
            throw new DomainException("Only a capitalized fixed asset can be disposed.");
        if (!StringComparer.Ordinal.Equals(asset.Currency, book.BaseCurrency.Code))
            throw new JournalEntryBaseCurrencyMismatchException();

        var currentAccountingDate = book.GetAccountingDate(now);
        var accountingDate = command.AccountingDate ?? currentAccountingDate;
        if (accountingDate < asset.AcquisitionDate || accountingDate > currentAccountingDate)
            throw new ArgumentException(
                "Disposal accounting date must be on or after acquisition and cannot be in the future.",
                nameof(command.AccountingDate));

        var costAccount = await GetRequiredAccount(book.Id, asset.CostAccountId, cancellationToken);
        var accumulatedAccount = await GetRequiredAccount(book.Id, asset.AccumulatedDepreciationAccountId, cancellationToken);
        if (costAccount.Type != AccountType.Asset || costAccount.NormalBalance != AccountNormalBalance.Debit)
            throw new DomainException("The fixed asset cost account must be a debit-normal Asset account.");
        if (accumulatedAccount.Type != AccountType.Asset || accumulatedAccount.NormalBalance != AccountNormalBalance.Credit)
            throw new DomainException("The accumulated-depreciation account must be a credit-normal Asset account.");

        var postedDepreciation = await depreciationRunRepository.GetTotalPostedAmountThroughDateAsync(
            book.Id, asset.Id, accountingDate, cancellationToken);
        var postedImpairmentEvents = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
            book.Id, asset.Id, FixedAssetEventType.ImpairmentPosted, accountingDate, cancellationToken);
        var reversedImpairment = await fixedAssetRepository.GetTotalEventAmountThroughDateAsync(
            book.Id, asset.Id, FixedAssetEventType.ImpairmentReversed, accountingDate, cancellationToken);
        await EnsureNoSubsequentAssetActivityAsync(
            book.Id, asset.Id, postedDepreciation, postedImpairmentEvents, reversedImpairment, cancellationToken);
        var postedImpairment = postedImpairmentEvents - reversedImpairment;
        if (postedImpairment < 0m)
            throw new DomainException("Posted impairment reversals exceed recognized impairment.");
        Account? impairmentReserveAccount = null;
        var hasDedicatedImpairmentAccount = asset.AccumulatedImpairmentAccountId.HasValue;
        if (postedImpairment > 0m && hasDedicatedImpairmentAccount)
        {
            impairmentReserveAccount = await GetRequiredAccount(
                book.Id, asset.AccumulatedImpairmentAccountId!.Value, cancellationToken);
            if (impairmentReserveAccount.Type != AccountType.Asset ||
                impairmentReserveAccount.NormalBalance != AccountNormalBalance.Credit)
                throw new DomainException("The accumulated-impairment account must be a credit-normal Asset account.");
        }
        // Depreciation is constrained by the depreciable base, but IAS 36 impairment
        // losses may reduce carrying amount below residual value. Do not apply the
        // depreciation ceiling to the combined depreciation and impairment balance.
        var depreciableBase = asset.AcquisitionCost - asset.ResidualValue;
        if (postedDepreciation > depreciableBase)
            throw new DomainException("Posted depreciation exceeds the asset's depreciable base.");

        var accumulatedDepreciation = postedDepreciation + postedImpairment;
        var carryingAmount = asset.AcquisitionCost - accumulatedDepreciation;
        if (carryingAmount < 0m)
            throw new DomainException("Posted depreciation and impairment exceed the asset's acquisition cost.");
        var gain = Math.Max(command.ProceedsAmount - carryingAmount, 0m);
        var loss = Math.Max(carryingAmount - command.ProceedsAmount, 0m);

        Account? proceedsAccount = null;
        if (command.ProceedsAmount > 0m)
        {
            if (command.ProceedsAccountId is not Guid proceedsAccountId || proceedsAccountId == Guid.Empty)
                throw new DomainException("A proceeds account is required when disposal proceeds are greater than zero.");
            proceedsAccount = await GetRequiredAccount(book.Id, proceedsAccountId, cancellationToken);
            if (proceedsAccount.Type != AccountType.Asset ||
                proceedsAccount.NormalBalance != AccountNormalBalance.Debit)
                throw new DomainException("The disposal proceeds account must be a debit-normal Asset account.");
            if (proceedsAccount.Id == costAccount.Id || proceedsAccount.Id == accumulatedAccount.Id ||
                proceedsAccount.Id == impairmentReserveAccount?.Id)
                throw new DomainException("The disposal proceeds account must differ from the fixed-asset accounts.");
        }

        Account? gainLossAccount = null;
        if (gain > 0m || loss > 0m)
        {
            if (asset.DisposalGainLossAccountId is not Guid gainLossAccountId)
                throw new DomainException("A disposal gain/loss account must be configured for this asset.");
            gainLossAccount = await GetRequiredAccount(book.Id, gainLossAccountId, cancellationToken);
            if (gain > 0m &&
                (gainLossAccount.Type != AccountType.Income ||
                 gainLossAccount.NormalBalance != AccountNormalBalance.Credit))
                throw new DomainException("The disposal gain account must be a credit-normal Income account.");
            if (loss > 0m &&
                (gainLossAccount.Type != AccountType.Expense ||
                 gainLossAccount.NormalBalance != AccountNormalBalance.Debit))
                throw new DomainException("The disposal loss account must be a debit-normal Expense account.");
        }

        var lines = new List<JournalLine>();
        var legacyCombinedContraBalance = hasDedicatedImpairmentAccount
            ? postedDepreciation
            : postedDepreciation + postedImpairment;
        if (legacyCombinedContraBalance > 0m)
            lines.Add(new JournalLine(accumulatedAccount.Id, PostingSide.Debit,
                new Money(legacyCombinedContraBalance, asset.Currency)));
        if (postedImpairment > 0m && hasDedicatedImpairmentAccount)
            lines.Add(new JournalLine(impairmentReserveAccount!.Id, PostingSide.Debit,
                new Money(postedImpairment, asset.Currency)));
        if (command.ProceedsAmount > 0m)
            lines.Add(new JournalLine(proceedsAccount!.Id, PostingSide.Debit,
                new Money(command.ProceedsAmount, asset.Currency)));
        if (loss > 0m)
            lines.Add(new JournalLine(gainLossAccount!.Id, PostingSide.Debit,
                new Money(loss, asset.Currency)));

        lines.Add(new JournalLine(costAccount.Id, PostingSide.Credit,
            new Money(asset.AcquisitionCost, asset.Currency)));

        if (gain > 0m)
            lines.Add(new JournalLine(gainLossAccount!.Id, PostingSide.Credit,
                new Money(gain, asset.Currency)));

        var entry = JournalEntry.Post(
            Guid.NewGuid(), book.Id, now,
            $"Disposal of fixed asset {asset.AssetNumber} - {asset.Name}",
            lines,
            accountingDate: accountingDate);
        var assetEvent = FixedAssetEvent.Create(
            Guid.NewGuid(), asset, FixedAssetEventType.Disposed,
            accountingDate, asset.AcquisitionCost, entry.Id, currentUser.UserId, now);

        Guid? postedJournalEntryId = null;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(book.Id, ct);
            var duplicate = await fixedAssetRepository.GetEventByTypeAsync(
                book.Id, asset.Id, FixedAssetEventType.Disposed, ct);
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
            if (latestDepreciation != postedDepreciation ||
                latestImpairment - latestReversals != postedImpairment)
                throw new DomainException(
                    "The asset carrying amount changed while disposing the asset. Retry the disposal.");

            await unitOfWork.EnsureAccountingDateIsOpenAsync(book.Id, accountingDate, ct);
            await unitOfWork.EnsureCanPostJournalEntriesAsync(
                book.Id, book.OwnerId, currentUser.UserId, now, ct);
            await unitOfWork.EnsureCanPostAsync(book.Id, entry.Lines, ct);

            asset.MarkDisposed();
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
                "A backdated disposal cannot be posted after later depreciation or impairment activity. Reverse or repost subsequent asset transactions first.");
    }

    private async Task<Account> GetRequiredAccount(
        Guid financialBookId, Guid accountId, CancellationToken cancellationToken)
    {
        var account = await accountRepository.GetByIdAsync(financialBookId, accountId, cancellationToken);
        if (account is null || account.Status != AccountStatus.Active)
            throw new DomainException("Every selected disposal account must be active and belong to this financial book.");
        return account;
    }
}
