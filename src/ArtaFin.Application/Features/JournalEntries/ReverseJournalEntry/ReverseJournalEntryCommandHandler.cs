using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.JournalEntries.ReverseJournalEntry;

/// <summary>
/// Coordinates authorization and persistence for a journal entry reversal.
/// The accounting rules themselves remain inside the JournalEntry aggregate.
/// </summary>
public sealed class ReverseJournalEntryCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IJournalEntryRepository journalEntryRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<ReverseJournalEntryCommand, Guid>
{
    public async Task<Guid> Handle(
        ReverseJournalEntryCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.FinancialBookId == Guid.Empty)
            throw new ArgumentException(
                "Financial book id cannot be empty.",
                nameof(command));

        if (command.JournalEntryId == Guid.Empty)
            throw new ArgumentException(
                "Journal entry id cannot be empty.",
                nameof(command));

        if (string.IsNullOrWhiteSpace(command.Description))
            throw new ArgumentException(
                "Description is required.",
                nameof(command));

        var financialBook = await financialBookRepository.GetByIdAsync(
            command.FinancialBookId,
            cancellationToken);

        if (financialBook is null)
            throw new JournalEntryAccessDeniedException();

        var now = timeProvider.GetUtcNow();

        if (!financialBook.IsOwnedBy(currentUser.UserId))
        {
            var membership = await financialBookRepository.GetMemberAsync(
                financialBook.Id,
                currentUser.UserId,
                cancellationToken);

            if (membership is null || !membership.CanPostJournalEntriesAt(now))
                throw new JournalEntryAccessDeniedException();
        }

        var original = await journalEntryRepository.GetByIdAsync(
            financialBook.Id,
            command.JournalEntryId,
            cancellationToken);

        if (original is null)
            throw new JournalEntryAccessDeniedException();

        if (original.Lines.Any(line => !StringComparer.Ordinal.Equals(
                line.Amount.Currency,
                financialBook.BaseCurrency.Code)))
        {
            throw new JournalEntryBaseCurrencyMismatchException();
        }

        if (await journalEntryRepository.HasReversalAsync(
                financialBook.Id,
                original.Id,
                cancellationToken))
        {
            throw new JournalEntryAlreadyReversedException();
        }

        if (await journalEntryRepository.IsLinkedToObligationPaymentAsync(
                financialBook.Id, original.Id, cancellationToken))
        {
            throw new JournalEntryLinkedToPaymentException();
        }

        if (await journalEntryRepository.IsLinkedToFixedAssetEventAsync(
                financialBook.Id, original.Id, cancellationToken))
        {
            throw new JournalEntryLinkedToFixedAssetException();
        }

        var reversal = JournalEntry.Reverse(
            Guid.NewGuid(),
            original,
            now,
            command.Description,
            accountingDate: command.AccountingDate ?? financialBook.GetAccountingDate(now));

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(financialBook.Id, ct);
            await unitOfWork.EnsureAccountingDateIsOpenAsync(financialBook.Id, reversal.AccountingDate, ct);
            await unitOfWork.EnsureCanPostJournalEntriesAsync(
                financialBook.Id, financialBook.OwnerId, currentUser.UserId, now, ct);
            await unitOfWork.EnsureCanPostAsync(financialBook.Id, reversal.Lines, ct);
            await journalEntryRepository.AddAsync(reversal, ct);
            await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        return reversal.Id;
    }
}
