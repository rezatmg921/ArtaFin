using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ArtaFin.Infrastructure.Persistence.Repositories;

internal sealed class FixedAssetDepreciationRunRepository(ArtaFinDbContext dbContext)
    : IFixedAssetDepreciationRunRepository
{
    public Task<FixedAssetDepreciationRun?> GetByPeriodAsync(
        Guid financialBookId, Guid fixedAssetId, DateOnly periodStart, CancellationToken cancellationToken) =>
        dbContext.FixedAssetDepreciationRuns.AsNoTracking().SingleOrDefaultAsync(
            run => run.FinancialBookId == financialBookId &&
                   run.FixedAssetId == fixedAssetId && run.PeriodStart == periodStart,
            cancellationToken);

    public async Task<decimal> GetTotalPostedAmountAsync(
        Guid financialBookId, Guid fixedAssetId, CancellationToken cancellationToken) =>
        await dbContext.FixedAssetDepreciationRuns
            .Where(run => run.FinancialBookId == financialBookId && run.FixedAssetId == fixedAssetId)
            .SumAsync(run => (decimal?)run.Amount, cancellationToken) ?? 0m;

    public async Task<decimal> GetTotalPostedAmountThroughDateAsync(
        Guid financialBookId, Guid fixedAssetId, DateOnly throughDate, CancellationToken cancellationToken) =>
        await dbContext.FixedAssetDepreciationRuns
            .Where(run => run.FinancialBookId == financialBookId &&
                          run.FixedAssetId == fixedAssetId &&
                          run.AccountingDate <= throughDate)
            .SumAsync(run => (decimal?)run.Amount, cancellationToken) ?? 0m;

    public async Task<IReadOnlyList<FixedAssetDepreciationRun>> ListAsync(
        Guid financialBookId, Guid fixedAssetId, CancellationToken cancellationToken) =>
        await dbContext.FixedAssetDepreciationRuns.AsNoTracking()
            .Where(run => run.FinancialBookId == financialBookId && run.FixedAssetId == fixedAssetId)
            .OrderBy(run => run.PeriodStart)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(FixedAssetDepreciationRun run, CancellationToken cancellationToken) =>
        await dbContext.FixedAssetDepreciationRuns.AddAsync(run, cancellationToken);
}
