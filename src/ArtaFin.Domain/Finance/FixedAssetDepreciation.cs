using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

public enum DepreciationStartConvention : byte
{
    InServiceMonth = 1,
    FollowingMonth = 2
}

/// <summary>
/// Immutable, book-scoped depreciation policy. A new policy version is created
/// instead of editing a policy that may already have produced posted runs.
/// </summary>
public sealed record FixedAssetDepreciationPolicy
{
    public Guid Id { get; }
    public Guid FinancialBookId { get; }
    public int Version { get; }
    public DateOnly EffectiveFrom { get; }
    public DepreciationStartConvention StartConvention { get; }
    public MidpointRounding Rounding { get; }

    private FixedAssetDepreciationPolicy(
        Guid id, Guid financialBookId, int version, DateOnly effectiveFrom,
        DepreciationStartConvention startConvention, MidpointRounding rounding)
    {
        Id = id;
        FinancialBookId = financialBookId;
        Version = version;
        EffectiveFrom = effectiveFrom;
        StartConvention = startConvention;
        Rounding = rounding;
    }

    public static FixedAssetDepreciationPolicy Create(
        Guid id, Guid financialBookId, int version, DateOnly effectiveFrom,
        DepreciationStartConvention startConvention, MidpointRounding rounding)
    {
        if (id == Guid.Empty || financialBookId == Guid.Empty)
            throw new ArgumentException("Policy and financial book ids are required.");
        if (version < 1)
            throw new ArgumentOutOfRangeException(nameof(version), "Policy version must be positive.");
        if (effectiveFrom == default || effectiveFrom.Day != 1)
            throw new ArgumentException("Policy effective date must be the first day of a month.", nameof(effectiveFrom));
        if (!Enum.IsDefined(startConvention))
            throw new ArgumentOutOfRangeException(nameof(startConvention));
        if (!Enum.IsDefined(rounding))
            throw new ArgumentOutOfRangeException(nameof(rounding));

        return new FixedAssetDepreciationPolicy(
            id, financialBookId, version, effectiveFrom, startConvention, rounding);
    }
}

public sealed record FixedAssetDepreciationPeriod(
    int PeriodNumber,
    DateOnly Period,
    Money DepreciationAmount,
    Guid PolicyId,
    int PolicyVersion);

/// <summary>
/// Deterministic straight-line schedule calculator. It does not post journals
/// or mutate the asset; posting and idempotency are handled by the application layer.
/// </summary>
public static class FixedAssetDepreciationSchedule
{
    public static IReadOnlyList<FixedAssetDepreciationPeriod> Calculate(
        FixedAsset asset, FixedAssetDepreciationPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(policy);

        if (asset.FinancialBookId != policy.FinancialBookId)
            throw new DomainException("Depreciation policy belongs to another financial book.");
        if (asset.Status is not (FixedAssetStatus.Active or FixedAssetStatus.FullyDepreciated))
            throw new DomainException("Only a capitalized fixed asset has a depreciation schedule.");

        var firstPeriod = new DateOnly(asset.InServiceDate.Year, asset.InServiceDate.Month, 1);
        if (policy.StartConvention == DepreciationStartConvention.FollowingMonth)
            firstPeriod = firstPeriod.AddMonths(1);

        if (policy.EffectiveFrom > firstPeriod)
            throw new DomainException("Depreciation policy is not effective at the start of this asset's schedule.");

        var depreciableBase = asset.AcquisitionCost - asset.ResidualValue;
        if (depreciableBase == 0m)
            return Array.Empty<FixedAssetDepreciationPeriod>();

        var currency = Currency.FromCode(asset.Currency);
        var regularAmount = decimal.Round(
            depreciableBase / asset.UsefulLifeMonths,
            currency.MinorUnit,
            policy.Rounding);

        var periods = new FixedAssetDepreciationPeriod[asset.UsefulLifeMonths];
        var remaining = depreciableBase;

        for (var index = 0; index < periods.Length; index++)
        {
            var amount = index == periods.Length - 1
                ? remaining
                : Math.Min(regularAmount, remaining);

            if (amount < 0m)
                throw new DomainException("Depreciation rounding produced an invalid negative period amount.");

            periods[index] = new FixedAssetDepreciationPeriod(
                index + 1,
                firstPeriod.AddMonths(index),
                new Money(amount, currency),
                policy.Id,
                policy.Version);

            remaining -= amount;
        }

        if (remaining != 0m)
            throw new DomainException("Depreciation schedule does not reconcile to the depreciable base.");

        return periods;
    }
}
