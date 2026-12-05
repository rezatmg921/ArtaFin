using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.CreateFixedAsset;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.CapitalizeFixedAsset;

public sealed class CapitalizeFixedAssetCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    IFixedAssetRepository fixedAssetRepository,
    IJournalEntryRepository journalEntryRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<CapitalizeFixedAssetCommand, Guid?>
{
    public async Task<Guid?> Handle(
        CapitalizeFixedAssetCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.FinancialBookId == Guid.Empty ||
            command.FixedAssetId == Guid.Empty ||
            command.CreditAccountId == Guid.Empty)
            throw new ArgumentException("Financial book, fixed asset, and credit account ids are required.");

        var book = await financialBookRepository.GetByIdAsync(
            command.FinancialBookId, cancellationToken);
        if (book is null)
            throw new JournalEntryAccessDeniedException();

        var now = timeProvider.GetUtcNow();
        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var membership = await financialBookRepository.GetMemberAsync(
                book.Id, currentUser.UserId, cancellationToken);
            if (membership is null || !membership.CanPostJournalEntriesAt(now))
                throw new JournalEntryAccessDeniedException();
        }

        var asset = await fixedAssetRepository.GetForUpdateAsync(
            book.Id, command.FixedAssetId, cancellationToken);
        if (asset is null)
            return null;

        var existingCapitalization = await fixedAssetRepository.GetEventByTypeAsync(
            book.Id, asset.Id, FixedAssetEventType.Capitalized, cancellationToken);
        if (existingCapitalization is not null)
            return existingCapitalization.JournalEntryId;

        if (asset.Status != FixedAssetStatus.Draft)
            throw new DomainException("Only a draft fixed asset can be capitalized.");

        if (!StringComparer.Ordinal.Equals(asset.Currency, book.BaseCurrency.Code))
            throw new JournalEntryBaseCurrencyMismatchException();

        var currentAccountingDate = book.GetAccountingDate(now);
        var accountingDate = command.AccountingDate ?? currentAccountingDate;
        if (accountingDate < asset.AcquisitionDate || accountingDate > currentAccountingDate)
            throw new ArgumentException(
                "Capitalization accounting date must be on or after the acquisition date and cannot be in the future.",
                nameof(command.AccountingDate));

        var costAccount = await accountRepository.GetByIdAsync(
            book.Id, asset.CostAccountId, cancellationToken);
        if (costAccount is null || costAccount.Status != AccountStatus.Active ||
            costAccount.Type != AccountType.Asset)
            throw new FixedAssetAccountInvalidException(
                "The fixed asset cost account must be an active Asset account in this financial book.");

        var creditAccount = await accountRepository.GetByIdAsync(
            book.Id, command.CreditAccountId, cancellationToken);
        if (creditAccount is null || creditAccount.Status != AccountStatus.Active)
            throw new JournalEntryAccountUnavailableException();
        if (creditAccount.Id == costAccount.Id)
            throw new FixedAssetAccountInvalidException(
                "The capitalization credit account must differ from the fixed asset cost account.");

        var entry = JournalEntry.Post(
            Guid.NewGuid(),
            book.Id,
            now,
            $"Capitalization of fixed asset {asset.AssetNumber} - {asset.Name}",
            [
                new JournalLine(costAccount.Id, PostingSide.Debit,
                    new Money(asset.AcquisitionCost, asset.Currency)),
                new JournalLine(creditAccount.Id, PostingSide.Credit,
                    new Money(asset.AcquisitionCost, asset.Currency))
            ],
            accountingDate: accountingDate);

        var assetEvent = FixedAssetEvent.Create(
            Guid.NewGuid(), asset, FixedAssetEventType.Capitalized,
            accountingDate, asset.AcquisitionCost, entry.Id,
            currentUser.UserId, now);

        Guid? postedJournalEntryId = null;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(book.Id, ct);
            var duplicate = await fixedAssetRepository.GetEventByTypeAsync(
                book.Id, asset.Id, FixedAssetEventType.Capitalized, ct);
            if (duplicate is not null)
            {
                postedJournalEntryId = duplicate.JournalEntryId;
                return;
            }

            await unitOfWork.EnsureAccountingDateIsOpenAsync(book.Id, accountingDate, ct);
            await unitOfWork.EnsureCanPostJournalEntriesAsync(
                book.Id, book.OwnerId, currentUser.UserId, now, ct);
            await unitOfWork.EnsureCanPostAsync(book.Id, entry.Lines, ct);

            asset.Capitalize(entry.Id, now);
            await journalEntryRepository.AddAsync(entry, ct);
            await fixedAssetRepository.AddEventAsync(assetEvent, ct);
            await unitOfWork.SaveChangesAsync(ct);
            postedJournalEntryId = entry.Id;
        }, cancellationToken);

        return postedJournalEntryId;
    }
}
