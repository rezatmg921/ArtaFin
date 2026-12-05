using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Abstractions.Persistence;

public interface IBankLoanPaymentScheduleRepository
{
    Task<BankLoanPaymentSchedule?> GetByIdAsync(
        Guid financialBookId, Guid contractId, Guid scheduleId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BankLoanPaymentSchedule>> GetByContractAsync(
        Guid financialBookId, Guid contractId, CancellationToken cancellationToken);
    Task<BankLoanPaymentSchedule?> GetLatestAsync(
        Guid financialBookId, Guid contractId, CancellationToken cancellationToken);
    Task<BankLoanPaymentSchedule?> GetLatestFinalizedAsync(
        Guid financialBookId, Guid contractId, CancellationToken cancellationToken);
    Task AddAsync(BankLoanPaymentSchedule schedule, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
