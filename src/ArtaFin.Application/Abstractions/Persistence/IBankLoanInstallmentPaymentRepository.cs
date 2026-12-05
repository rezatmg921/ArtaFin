using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Abstractions.Persistence;

/// <summary>Persistence port for immutable bank-loan installment payments.</summary>
public interface IBankLoanInstallmentPaymentRepository
{
    Task<BankLoanInstallmentPayment?> GetByIdAsync(
        Guid financialBookId, Guid paymentId, CancellationToken cancellationToken);

    Task<BankLoanInstallmentPayment?> GetByIdempotencyKeyAsync(
        Guid financialBookId, Guid userId, string idempotencyKey, CancellationToken cancellationToken);

    Task<IReadOnlyList<BankLoanInstallmentPayment>> ListByScheduleLineAsync(
        Guid financialBookId, Guid scheduleLineId, CancellationToken cancellationToken);

    Task<(decimal Principal, decimal Interest)> GetPaidAmountsForScheduleLineAsync(
        Guid financialBookId, Guid scheduleLineId, CancellationToken cancellationToken);

    Task AddAsync(BankLoanInstallmentPayment payment, CancellationToken cancellationToken);
}
