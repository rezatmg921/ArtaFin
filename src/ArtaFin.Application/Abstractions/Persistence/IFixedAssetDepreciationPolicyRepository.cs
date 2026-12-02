using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Abstractions.Persistence;

public interface IFixedAssetDepreciationPolicyRepository
{
    Task AddAsync(FixedAssetDepreciationPolicy policy, CancellationToken cancellationToken);
    Task<int> GetLatestVersionAsync(Guid financialBookId, CancellationToken cancellationToken);
    Task<IReadOnlyList<FixedAssetDepreciationPolicy>> ListAsync(Guid financialBookId, CancellationToken cancellationToken);
    Task<FixedAssetDepreciationPolicy?> GetEffectiveAsync(
        Guid financialBookId, DateOnly accountingDate, CancellationToken cancellationToken);
    Task<FixedAssetDepreciationPolicy?> GetByVersionAsync(
        Guid financialBookId, int version, CancellationToken cancellationToken);
}
