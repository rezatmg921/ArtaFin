using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ArtaFin.Infrastructure.Persistence.Repositories;

internal sealed class BankLoanInstallmentPaymentRepository(ArtaFinDbContext dbContext)
    : IBankLoanInstallmentPaymentRepository
{
    public Task<BankLoanInstallmentPayment?> GetByIdAsync(
        Guid financialBookId, Guid paymentId, CancellationToken cancellationToken) =>
        dbContext.BankLoanInstallmentPayments.SingleOrDefaultAsync(payment =>
            payment.FinancialBookId == financialBookId &&
            payment.Id == paymentId, cancellationToken);

    public Task<BankLoanInstallmentPayment?> GetByIdempotencyKeyAsync(
        Guid financialBookId, Guid userId, string idempotencyKey,
        CancellationToken cancellationToken) =>
        dbContext.BankLoanInstallmentPayments.SingleOrDefaultAsync(payment =>
            payment.FinancialBookId == financialBookId &&
            payment.CreatedBy == userId &&
            payment.IdempotencyKey == idempotencyKey, cancellationToken);

    public async Task<IReadOnlyList<BankLoanInstallmentPayment>> ListByScheduleLineAsync(
        Guid financialBookId, Guid scheduleLineId, CancellationToken cancellationToken) =>
        await dbContext.BankLoanInstallmentPayments
            .AsNoTracking()
            .Where(payment => payment.FinancialBookId == financialBookId &&
                              payment.ScheduleLineId == scheduleLineId)
            .OrderBy(payment => payment.PaymentDate)
            .ThenBy(payment => payment.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<(decimal Principal, decimal Interest)> GetPaidAmountsForScheduleLineAsync(
        Guid financialBookId, Guid scheduleLineId, CancellationToken cancellationToken)
    {
        var totals = await dbContext.BankLoanInstallmentPayments
            .AsNoTracking()
            .Where(payment => payment.FinancialBookId == financialBookId &&
                              payment.ScheduleLineId == scheduleLineId &&
                              payment.ReversedAt == null)
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Principal = group.Sum(payment => payment.PrincipalAmount),
                Interest = group.Sum(payment => payment.InterestAmount)
            })
            .SingleOrDefaultAsync(cancellationToken);

        return totals is null ? (0m, 0m) : (totals.Principal, totals.Interest);
    }

    public Task AddAsync(
        BankLoanInstallmentPayment payment, CancellationToken cancellationToken) =>
        dbContext.BankLoanInstallmentPayments.AddAsync(payment, cancellationToken).AsTask();
}
