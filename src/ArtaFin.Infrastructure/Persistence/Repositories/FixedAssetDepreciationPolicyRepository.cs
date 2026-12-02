using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ArtaFin.Infrastructure.Persistence.Repositories;

internal sealed class FixedAssetDepreciationPolicyRepository(ArtaFinDbContext dbContext)
    : IFixedAssetDepreciationPolicyRepository
{
    public async Task AddAsync(FixedAssetDepreciationPolicy policy, CancellationToken cancellationToken) =>
        await dbContext.FixedAssetDepreciationPolicies.AddAsync(policy, cancellationToken);

    public Task<IReadOnlyList<FixedAssetDepreciationPolicy>> ListAsync(
        Guid financialBookId, CancellationToken cancellationToken) =>
        dbContext.FixedAssetDepreciationPolicies.AsNoTracking()
            .Where(policy => policy.FinancialBookId == financialBookId)
            .OrderByDescending(policy => policy.Version)
            .ToListAsync(cancellationToken)
            .ContinueWith<IReadOnlyList<FixedAssetDepreciationPolicy>>(
                task => task.GetAwaiter().GetResult(), cancellationToken);

    public async Task<int> GetLatestVersionAsync(Guid financialBookId, CancellationToken cancellationToken) =>
        await dbContext.FixedAssetDepreciationPolicies
            .Where(policy => policy.FinancialBookId == financialBookId)
            .Select(policy => (int?)policy.Version)
            .MaxAsync(cancellationToken) ?? 0;

    public Task<FixedAssetDepreciationPolicy?> GetEffectiveAsync(
        Guid financialBookId, DateOnly accountingDate, CancellationToken cancellationToken) =>
        dbContext.FixedAssetDepreciationPolicies.AsNoTracking()
            .Where(policy => policy.FinancialBookId == financialBookId && policy.EffectiveFrom <= accountingDate)
            .OrderByDescending(policy => policy.EffectiveFrom)
            .ThenByDescending(policy => policy.Version)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<FixedAssetDepreciationPolicy?> GetByVersionAsync(
        Guid financialBookId, int version, CancellationToken cancellationToken) =>
        dbContext.FixedAssetDepreciationPolicies.AsNoTracking().SingleOrDefaultAsync(
            policy => policy.FinancialBookId == financialBookId && policy.Version == version,
            cancellationToken);
}
