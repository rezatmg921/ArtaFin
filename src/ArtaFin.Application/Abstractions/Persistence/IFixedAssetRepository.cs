using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Abstractions.Persistence;

public interface IFixedAssetRepository
{
    Task<bool> ExistsByAssetNumberAsync(Guid financialBookId, string assetNumber, CancellationToken cancellationToken);
    Task AddAsync(FixedAsset asset, CancellationToken cancellationToken);
    Task AddEventAsync(FixedAssetEvent assetEvent, CancellationToken cancellationToken);
    Task<IReadOnlyList<FixedAssetEvent>> ListEventsAsync(
        Guid financialBookId, Guid fixedAssetId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FixedAssetEvent>>([]);
    Task<FixedAssetEvent?> GetEventByTypeAsync(
        Guid financialBookId, Guid fixedAssetId, FixedAssetEventType eventType,
        CancellationToken cancellationToken) =>
        Task.FromResult<FixedAssetEvent?>(null);
    Task<FixedAssetEvent?> GetEventByTypeAndDateAsync(
        Guid financialBookId, Guid fixedAssetId, FixedAssetEventType eventType,
        DateOnly accountingDate, CancellationToken cancellationToken) =>
        Task.FromResult<FixedAssetEvent?>(null);
    Task<decimal> GetTotalEventAmountAsync(
        Guid financialBookId, Guid fixedAssetId, FixedAssetEventType eventType,
        CancellationToken cancellationToken) =>
        Task.FromResult(0m);
    Task<decimal> GetTotalEventAmountThroughDateAsync(
        Guid financialBookId, Guid fixedAssetId, FixedAssetEventType eventType,
        DateOnly throughDate, CancellationToken cancellationToken) =>
        Task.FromResult(0m);
    Task<FixedAsset?> GetByIdAsync(Guid financialBookId, Guid assetId, CancellationToken cancellationToken);
    Task<FixedAsset?> GetForUpdateAsync(Guid financialBookId, Guid assetId, CancellationToken cancellationToken);
    Task<IReadOnlyList<FixedAsset>> ListAsync(Guid financialBookId, FixedAssetStatus? status, int skip, int take, CancellationToken cancellationToken);
}
