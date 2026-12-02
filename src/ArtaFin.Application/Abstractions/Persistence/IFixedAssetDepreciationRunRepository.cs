using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Abstractions.Persistence;

public interface IFixedAssetDepreciationRunRepository
{
    Task<FixedAssetDepreciationRun?> GetByPeriodAsync(
        Guid financialBookId, Guid fixedAssetId, DateOnly periodStart, CancellationToken cancellationToken);
    Task<decimal> GetTotalPostedAmountAsync(
        Guid financialBookId, Guid fixedAssetId, CancellationToken cancellationToken);
    Task<decimal> GetTotalPostedAmountThroughDateAsync(
        Guid financialBookId, Guid fixedAssetId, DateOnly throughDate, CancellationToken cancellationToken) =>
        GetTotalPostedAmountAsync(financialBookId, fixedAssetId, cancellationToken);
    Task AddAsync(FixedAssetDepreciationRun run, CancellationToken cancellationToken);
    Task<IReadOnlyList<FixedAssetDepreciationRun>> ListAsync(
        Guid financialBookId, Guid fixedAssetId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FixedAssetDepreciationRun>>([]);
}
