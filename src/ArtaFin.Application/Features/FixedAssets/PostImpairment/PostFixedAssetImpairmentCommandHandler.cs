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

        var postedDepreciation = await depreciationRunRepository.GetTotalPostedAmountAsync(
            book.Id, asset.Id, cancellationToken);
        var postedImpairment = await fixedAssetRepository.GetTotalEventAmountAsync(
            book.Id, asset.Id, FixedAssetEventType.ImpairmentPosted, cancellationToken);
        var depreciableBase = asset.AcquisitionCost - asset.ResidualValue;
        if (postedDepreciation + postedImpairment > depreciableBase)
            throw new DomainException("Posted depreciation and impairment exceed the depreciable base.");

        var carryingAmount = asset.AcquisitionCost - postedDepreciation - postedImpairment;
        if (command.RecoverableAmount < asset.ResidualValue ||
            command.RecoverableAmount >= carryingAmount)
            throw new DomainException(
                "Recoverable amount must be below carrying amount and cannot be below the asset's residual value.");

        var impairmentLoss = carryingAmount - command.RecoverableAmount;
        if (impairmentLoss <= 0m)
            throw new DomainException("No impairment loss exists for the supplied recoverable amount.");

        var expenseAccount = await accountRepository.GetByIdAsync(
            book.Id, asset.DepreciationExpenseAccountId, cancellationToken);
        var accumulatedAccount = await accountRepository.GetByIdAsync(
            book.Id, asset.AccumulatedDepreciationAccountId, cancellationToken);
        if (expenseAccount is null || expenseAccount.Status != AccountStatus.Active ||
            expenseAccount.Type != AccountType.Expense ||
            expenseAccount.NormalBalance != AccountNormalBalance.Debit)
            throw new DomainException("The impairment-loss account must be an active debit-normal Expense account.");
        if (accumulatedAccount is null || accumulatedAccount.Status != AccountStatus.Active ||
            accumulatedAccount.Type != AccountType.Asset ||
            accumulatedAccount.NormalBalance != AccountNormalBalance.Credit)
            throw new DomainException("The accumulated depreciation and impairment account must be an active credit-normal Asset account.");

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

            var latestDepreciation = await depreciationRunRepository.GetTotalPostedAmountAsync(
                book.Id, asset.Id, ct);
            var latestImpairment = await fixedAssetRepository.GetTotalEventAmountAsync(
                book.Id, asset.Id, FixedAssetEventType.ImpairmentPosted, ct);
            if (latestDepreciation + latestImpairment + impairmentLoss > depreciableBase)
                throw new DomainException("The impairment would exceed the remaining depreciable base.");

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
}
