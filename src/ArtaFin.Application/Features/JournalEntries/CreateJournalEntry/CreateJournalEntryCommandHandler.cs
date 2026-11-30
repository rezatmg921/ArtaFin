using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;

/// <summary>
/// Coordinates access checks and account validation before asking the Domain
/// to create an immutable, balanced posted journal entry.
/// </summary>
public sealed class CreateJournalEntryCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    IJournalEntryRepository journalEntryRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<CreateJournalEntryCommand, Guid>
{
    public Task<Guid> Handle(
        CreateJournalEntryCommand request,
        CancellationToken cancellationToken) =>
        HandleAsync(request, cancellationToken);

    // Kept as a named method for existing direct unit tests and callers while
    // the API now dispatches the command through MediatR.
    public async Task<Guid> HandleAsync(
        CreateJournalEntryCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.FinancialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(command));

        var financialBook = await financialBookRepository.GetByIdAsync(
            command.FinancialBookId,
            cancellationToken);

        if (financialBook is null)
            throw new JournalEntryAccessDeniedException();

        var now = timeProvider.GetUtcNow();
        var userId = currentUser.UserId;

        if (!financialBook.IsOwnedBy(userId))
        {
            var membership = await financialBookRepository.GetMemberAsync(
                financialBook.Id,
                userId,
                cancellationToken);

            if (membership is null || !membership.CanPostJournalEntriesAt(now))
                throw new JournalEntryAccessDeniedException();
        }

        ArgumentNullException.ThrowIfNull(command.Lines);

        var lines = new List<JournalLine>(command.Lines.Count);
        foreach (var requestedLine in command.Lines)
        {
            ArgumentNullException.ThrowIfNull(requestedLine);

            if (!StringComparer.Ordinal.Equals(
                    requestedLine.Amount.Currency,
                    financialBook.BaseCurrency.Code))
            {
                throw new JournalEntryBaseCurrencyMismatchException();
            }

            var account = await accountRepository.GetByIdAsync(
                financialBook.Id,
                requestedLine.AccountId,
                cancellationToken);

            if (account is null || account.Status != AccountStatus.Active)
                throw new JournalEntryAccountUnavailableException();

            if (requestedLine.EquityMovementType != EquityMovementType.Unclassified &&
                account.Type != AccountType.Equity)
                throw new ArgumentException("Equity movement types can only be used with equity accounts.");

            if (requestedLine.EquityMovementType == EquityMovementType.OwnerContribution &&
                requestedLine.Side != PostingSide.Credit)
                throw new ArgumentException("Owner contributions must be credits to equity accounts.");

            if (requestedLine.EquityMovementType == EquityMovementType.OwnerDistribution &&
                requestedLine.Side != PostingSide.Debit)
                throw new ArgumentException("Owner distributions must be debits to equity accounts.");

            lines.Add(new JournalLine(
                account.Id,
                requestedLine.Side,
                requestedLine.Amount,
                requestedLine.EquityMovementType));
        }

        var equityTransfers = command.Lines
            .Where(line => line.EquityMovementType == EquityMovementType.TransferBetweenEquityAccounts)
            .ToArray();
        if (equityTransfers.Length > 0)
        {
            var transferDebits = equityTransfers
                .Where(line => line.Side == PostingSide.Debit)
                .Sum(line => line.Amount.Amount);
            var transferCredits = equityTransfers
                .Where(line => line.Side == PostingSide.Credit)
                .Sum(line => line.Amount.Amount);

            if (equityTransfers.Length < 2 || transferDebits != transferCredits)
                throw new ArgumentException(
                    "Transfers between equity accounts must include at least two balanced equity lines.");
        }

        var entry = JournalEntry.Post(
            Guid.NewGuid(),
            financialBook.Id,
            now,
            command.Description,
            lines,
            accountingDate: command.AccountingDate ?? financialBook.GetAccountingDate(now));

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireFinancialBookPeriodLockAsync(financialBook.Id, ct);
            await unitOfWork.EnsureAccountingDateIsOpenAsync(financialBook.Id, entry.AccountingDate, ct);
            await unitOfWork.EnsureCanPostJournalEntriesAsync(
                financialBook.Id, financialBook.OwnerId, userId, now, ct);
            await unitOfWork.EnsureCanPostAsync(financialBook.Id, entry.Lines, ct);
            await journalEntryRepository.AddAsync(entry, ct);
            await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        return entry.Id;
    }
}
