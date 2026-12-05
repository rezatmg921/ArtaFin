using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Abstractions.Persistence;

public interface IBankLoanContractRepository
{
    Task<BankLoanContract?> GetByIdAsync(
        Guid financialBookId, Guid contractId, CancellationToken cancellationToken);
}
