using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ArtaFin.Infrastructure.Persistence.Repositories;

internal sealed class BankLoanContractRepository(ArtaFinDbContext dbContext) : IBankLoanContractRepository
{
    public Task<BankLoanContract?> GetByIdAsync(
        Guid financialBookId, Guid contractId, CancellationToken cancellationToken) =>
        dbContext.BankLoanContracts.AsNoTracking().SingleOrDefaultAsync(
            contract => contract.FinancialBookId == financialBookId && contract.Id == contractId,
            cancellationToken);
}
