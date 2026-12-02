using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ArtaFin.Infrastructure.Persistence.Repositories;

internal sealed class FixedAssetRepository(ArtaFinDbContext dbContext) : IFixedAssetRepository
{
    public Task<bool> ExistsByAssetNumberAsync(Guid financialBookId, string assetNumber, CancellationToken cancellationToken) =>
        dbContext.FixedAssets.AnyAsync(asset =>
            asset.FinancialBookId == financialBookId && asset.AssetNumber == assetNumber, cancellationToken);

    public async Task AddAsync(FixedAsset asset, CancellationToken cancellationToken) =>
        await dbContext.FixedAssets.AddAsync(asset, cancellationToken);

    public async Task AddEventAsync(FixedAssetEvent assetEvent, CancellationToken cancellationToken) =>
        await dbContext.FixedAssetEvents.AddAsync(assetEvent, cancellationToken);

    public async Task<IReadOnlyList<FixedAssetEvent>> ListEventsAsync(
        Guid financialBookId, Guid fixedAssetId, CancellationToken cancellationToken) =>
        await dbContext.FixedAssetEvents.AsNoTracking()
            .Where(item => item.FinancialBookId == financialBookId && item.FixedAssetId == fixedAssetId)
            .OrderBy(item => item.AccountingDate)
            .ThenBy(item => item.OccurredAt)
            .ThenBy(item => item.Id)
            .ToListAsync(cancellationToken);

    public Task<FixedAssetEvent?> GetEventByTypeAsync(
        Guid financialBookId, Guid fixedAssetId, FixedAssetEventType eventType,
        CancellationToken cancellationToken) =>
        dbContext.FixedAssetEvents.AsNoTracking().SingleOrDefaultAsync(
            item => item.FinancialBookId == financialBookId &&
                    item.FixedAssetId == fixedAssetId && item.EventType == eventType,
            cancellationToken);

    public Task<FixedAssetEvent?> GetEventByTypeAndDateAsync(
        Guid financialBookId, Guid fixedAssetId, FixedAssetEventType eventType,
        DateOnly accountingDate, CancellationToken cancellationToken) =>
        dbContext.FixedAssetEvents.AsNoTracking().SingleOrDefaultAsync(
            item => item.FinancialBookId == financialBookId &&
                    item.FixedAssetId == fixedAssetId &&
                    item.EventType == eventType &&
                    item.AccountingDate == accountingDate,
            cancellationToken);

    public Task<decimal> GetTotalEventAmountAsync(
        Guid financialBookId, Guid fixedAssetId, FixedAssetEventType eventType,
        CancellationToken cancellationToken) =>
        dbContext.FixedAssetEvents.AsNoTracking()
            .Where(item => item.FinancialBookId == financialBookId &&
                           item.FixedAssetId == fixedAssetId &&
                           item.EventType == eventType)
            .SumAsync(item => item.Amount, cancellationToken);

    public Task<decimal> GetTotalEventAmountThroughDateAsync(
        Guid financialBookId, Guid fixedAssetId, FixedAssetEventType eventType,
        DateOnly throughDate, CancellationToken cancellationToken) =>
        dbContext.FixedAssetEvents.AsNoTracking()
            .Where(item => item.FinancialBookId == financialBookId &&
                           item.FixedAssetId == fixedAssetId &&
                           item.EventType == eventType &&
                           item.AccountingDate <= throughDate)
            .SumAsync(item => item.Amount, cancellationToken);

    public Task<FixedAsset?> GetByIdAsync(Guid financialBookId, Guid assetId, CancellationToken cancellationToken) =>
        dbContext.FixedAssets.AsNoTracking().SingleOrDefaultAsync(
            asset => asset.FinancialBookId == financialBookId && asset.Id == assetId, cancellationToken);

    public Task<FixedAsset?> GetForUpdateAsync(Guid financialBookId, Guid assetId, CancellationToken cancellationToken) =>
        dbContext.FixedAssets.SingleOrDefaultAsync(
            asset => asset.FinancialBookId == financialBookId && asset.Id == assetId, cancellationToken);

    public async Task<IReadOnlyList<FixedAsset>> ListAsync(
        Guid financialBookId, FixedAssetStatus? status, int skip, int take, CancellationToken cancellationToken)
    {
        var query = dbContext.FixedAssets.AsNoTracking().Where(asset => asset.FinancialBookId == financialBookId);
        if (status.HasValue) query = query.Where(asset => asset.Status == status.Value);
        return await query.OrderBy(asset => asset.AssetNumber).ThenBy(asset => asset.Id)
            .Skip(skip).Take(take).ToListAsync(cancellationToken);
    }
}
