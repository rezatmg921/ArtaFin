using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ArtaFin.Infrastructure.Persistence.Repositories;

internal sealed class BankLoanPaymentScheduleRepository(ArtaFinDbContext dbContext)
    : IBankLoanPaymentScheduleRepository
{
    public Task<BankLoanPaymentSchedule?> GetByIdAsync(
        Guid financialBookId, Guid contractId, Guid scheduleId, CancellationToken cancellationToken) =>
        dbContext.BankLoanPaymentSchedules
            .Include(schedule => schedule.Installments)
            .SingleOrDefaultAsync(schedule =>
                schedule.FinancialBookId == financialBookId &&
                schedule.BankLoanContractId == contractId &&
                schedule.Id == scheduleId, cancellationToken);

    public async Task<IReadOnlyList<BankLoanPaymentSchedule>> GetByContractAsync(
        Guid financialBookId, Guid contractId, CancellationToken cancellationToken) =>
        await dbContext.BankLoanPaymentSchedules
            .Include(schedule => schedule.Installments)
            .AsNoTracking()
            .Where(schedule => schedule.FinancialBookId == financialBookId &&
                               schedule.BankLoanContractId == contractId)
            .OrderByDescending(schedule => schedule.Version)
            .ToListAsync(cancellationToken);

    public Task<BankLoanPaymentSchedule?> GetLatestAsync(
        Guid financialBookId, Guid contractId, CancellationToken cancellationToken) =>
        dbContext.BankLoanPaymentSchedules
            .Include(schedule => schedule.Installments)
            .Where(schedule => schedule.FinancialBookId == financialBookId &&
                               schedule.BankLoanContractId == contractId)
            .OrderByDescending(schedule => schedule.Version)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<BankLoanPaymentSchedule?> GetLatestFinalizedAsync(
        Guid financialBookId, Guid contractId, CancellationToken cancellationToken) =>
        dbContext.BankLoanPaymentSchedules
            .Where(schedule => schedule.FinancialBookId == financialBookId &&
                               schedule.BankLoanContractId == contractId &&
                               schedule.Status == BankLoanPaymentScheduleStatus.Finalized)
            .OrderByDescending(schedule => schedule.Version)
            .FirstOrDefaultAsync(cancellationToken);

    public Task AddAsync(BankLoanPaymentSchedule schedule, CancellationToken cancellationToken) =>
        dbContext.BankLoanPaymentSchedules.AddAsync(schedule, cancellationToken).AsTask();

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);
}
