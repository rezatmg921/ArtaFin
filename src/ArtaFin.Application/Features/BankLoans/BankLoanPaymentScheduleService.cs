using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Features.BankLoans;

public sealed class BankLoanPaymentScheduleService(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IBankLoanContractRepository contractRepository,
    IBankLoanPaymentScheduleRepository scheduleRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<BankLoanPaymentScheduleResult> CreateAsync(
        Guid financialBookId,
        Guid contractId,
        IReadOnlyList<DateOnly> dueDates,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dueDates);
        await EnsureCanManageAsync(financialBookId, cancellationToken);

        BankLoanPaymentSchedule? created = null;
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var contract = await contractRepository.GetByIdAsync(
                financialBookId, contractId, token);
            if (contract is null)
                throw new BankLoanContractNotFoundException();
            if (contract.Status != BankLoanContractStatus.Active)
                throw new BankLoanPaymentScheduleStateConflictException(
                    "A payment schedule can only be created for an active bank loan contract.");

            var latest = await scheduleRepository.GetLatestAsync(financialBookId, contractId, token);
            if (latest?.Status == BankLoanPaymentScheduleStatus.Draft)
                throw new BankLoanPaymentScheduleDraftAlreadyExistsException();
            if (latest?.Status == BankLoanPaymentScheduleStatus.Superseded)
                throw new BankLoanPaymentScheduleStateConflictException(
                    "The latest schedule version is superseded; review the schedule history.");

            created = BankLoanPaymentSchedule.Create(
                Guid.NewGuid(), contract, (latest?.Version ?? 0) + 1, latest?.Id,
                currentUser.UserId, timeProvider.GetUtcNow(), dueDates);

            await scheduleRepository.AddAsync(created, token);
            await scheduleRepository.SaveChangesAsync(token);
        }, cancellationToken);

        return ToResult(created!);
    }

    public async Task<IReadOnlyList<BankLoanPaymentScheduleResult>> GetByContractAsync(
        Guid financialBookId,
        Guid contractId,
        CancellationToken cancellationToken)
    {
        await EnsureCanReadAsync(financialBookId, cancellationToken);
        if (await contractRepository.GetByIdAsync(financialBookId, contractId, cancellationToken) is null)
            throw new BankLoanContractNotFoundException();

        var schedules = await scheduleRepository.GetByContractAsync(
            financialBookId, contractId, cancellationToken);
        return schedules.Select(ToResult).ToArray();
    }

    public async Task<BankLoanPaymentScheduleResult> FinalizeAsync(
        Guid financialBookId,
        Guid contractId,
        Guid scheduleId,
        CancellationToken cancellationToken)
    {
        await EnsureCanManageAsync(financialBookId, cancellationToken);
        BankLoanPaymentSchedule? finalized = null;

        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var contract = await contractRepository.GetByIdAsync(financialBookId, contractId, token);
            if (contract is null)
                throw new BankLoanContractNotFoundException();
            if (contract.Status != BankLoanContractStatus.Active)
                throw new BankLoanPaymentScheduleStateConflictException(
                    "A payment schedule can only be finalized for an active bank loan contract.");

            finalized = await scheduleRepository.GetByIdAsync(
                financialBookId, contractId, scheduleId, token);
            if (finalized is null)
                throw new BankLoanPaymentScheduleNotFoundException();
            if (finalized.Status != BankLoanPaymentScheduleStatus.Draft)
                throw new BankLoanPaymentScheduleStateConflictException(
                    "Only a draft bank loan payment schedule can be finalized.");

            var latest = await scheduleRepository.GetLatestAsync(financialBookId, contractId, token);
            if (latest is null || latest.Id != finalized.Id)
                throw new BankLoanPaymentScheduleStateConflictException(
                    "Only the latest schedule draft can be finalized.");

            var previousFinalized = await scheduleRepository.GetLatestFinalizedAsync(
                financialBookId, contractId, token);
            if (previousFinalized is not null && previousFinalized.Id != finalized.Id)
                previousFinalized.MarkSuperseded();

            finalized.Finalize(currentUser.UserId, timeProvider.GetUtcNow());
            await scheduleRepository.SaveChangesAsync(token);
        }, cancellationToken);

        return ToResult(finalized!);
    }

    private async Task EnsureCanReadAsync(Guid financialBookId, CancellationToken cancellationToken)
    {
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(financialBookId));

        var book = await financialBookRepository.GetByIdAsync(financialBookId, cancellationToken);
        if (book is null)
            throw new JournalEntryAccessDeniedException();
        if (book.IsOwnedBy(currentUser.UserId))
            return;

        var member = await financialBookRepository.GetMemberAsync(
            financialBookId, currentUser.UserId, cancellationToken);
        if (member is null || !member.IsActiveAt(timeProvider.GetUtcNow()))
            throw new JournalEntryAccessDeniedException();
    }

    private async Task EnsureCanManageAsync(Guid financialBookId, CancellationToken cancellationToken)
    {
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(financialBookId));

        var book = await financialBookRepository.GetByIdAsync(financialBookId, cancellationToken);
        if (book is null)
            throw new JournalEntryAccessDeniedException();
        if (book.IsOwnedBy(currentUser.UserId))
            return;

        var member = await financialBookRepository.GetMemberAsync(
            financialBookId, currentUser.UserId, cancellationToken);
        if (member is null || !member.CanPostJournalEntriesAt(timeProvider.GetUtcNow()))
            throw new JournalEntryAccessDeniedException();
    }

    private static BankLoanPaymentScheduleResult ToResult(BankLoanPaymentSchedule schedule) =>
        new(
            schedule.Id,
            schedule.FinancialBookId,
            schedule.BankLoanContractId,
            schedule.Version,
            schedule.SupersedesScheduleId,
            schedule.Status.ToString(),
            schedule.CreatedBy,
            schedule.CreatedAt,
            schedule.FinalizedBy,
            schedule.FinalizedAt,
            schedule.Installments.OrderBy(line => line.InstallmentNumber)
                .Select(line => new BankLoanPaymentScheduleLineResult(
                    line.InstallmentNumber,
                    line.DueDate,
                    line.OpeningPrincipalAmount,
                    line.TotalPaymentAmount,
                    line.PrincipalComponentAmount,
                    line.InterestComponentAmount,
                    line.ClosingPrincipalAmount))
                .ToArray());
}

public sealed record BankLoanPaymentScheduleLineResult(
    int InstallmentNumber,
    DateOnly DueDate,
    decimal OpeningPrincipalAmount,
    decimal TotalPaymentAmount,
    decimal PrincipalComponentAmount,
    decimal InterestComponentAmount,
    decimal ClosingPrincipalAmount);

public sealed record BankLoanPaymentScheduleResult(
    Guid Id,
    Guid FinancialBookId,
    Guid BankLoanContractId,
    int Version,
    Guid? SupersedesScheduleId,
    string Status,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    Guid? FinalizedBy,
    DateTimeOffset? FinalizedAt,
    IReadOnlyList<BankLoanPaymentScheduleLineResult> Installments);

public sealed class BankLoanContractNotFoundException : Exception { }
public sealed class BankLoanPaymentScheduleNotFoundException : Exception { }
public sealed class BankLoanPaymentScheduleDraftAlreadyExistsException : Exception { }
public sealed class BankLoanPaymentScheduleStateConflictException(string message) : Exception(message);
