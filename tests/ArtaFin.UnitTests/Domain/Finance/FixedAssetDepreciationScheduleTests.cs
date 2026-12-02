using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Domain.Finance;

public sealed class FixedAssetDepreciationScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly Guid CostAccountId = Guid.NewGuid();
    private static readonly Guid AccumulatedAccountId = Guid.NewGuid();
    private static readonly Guid ExpenseAccountId = Guid.NewGuid();

    private static FixedAsset CreateCapitalizedAsset(
        decimal cost = 100m, decimal residual = 0m, int life = 3,
        DateOnly? inServiceDate = null)
    {
        var asset = FixedAsset.Create(
            Guid.NewGuid(), BookId, "FA-DEP-01", "Test asset", "Equipment",
            new DateOnly(2026, 1, 15), inServiceDate ?? new DateOnly(2026, 2, 18),
            cost, residual, life, "EUR", CostAccountId, AccumulatedAccountId,
            ExpenseAccountId, Now);
        asset.Capitalize(Guid.NewGuid(), Now.AddMinutes(1));
        return asset;
    }

    private static FixedAssetDepreciationPolicy CreatePolicy(
        DepreciationStartConvention convention = DepreciationStartConvention.InServiceMonth,
        MidpointRounding rounding = MidpointRounding.ToEven,
        DateOnly? effectiveFrom = null) =>
        FixedAssetDepreciationPolicy.Create(
            Guid.NewGuid(), BookId, 2, effectiveFrom ?? new DateOnly(2026, 1, 1),
            convention, rounding);

    [Fact]
    public void Calculate_StraightLineSchedule_ReconcilesFinalRoundingRemainder()
    {
        var asset = CreateCapitalizedAsset(cost: 100m, life: 3);
        var policy = CreatePolicy();

        var schedule = FixedAssetDepreciationSchedule.Calculate(asset, policy);

        Assert.Equal(3, schedule.Count);
        Assert.Equal(new DateOnly(2026, 2, 1), schedule[0].Period);
        Assert.Equal(33.33m, schedule[0].DepreciationAmount.Amount);
        Assert.Equal(33.33m, schedule[1].DepreciationAmount.Amount);
        Assert.Equal(33.34m, schedule[2].DepreciationAmount.Amount);
        Assert.Equal(100m, schedule.Sum(x => x.DepreciationAmount.Amount));
        Assert.All(schedule, x =>
        {
            Assert.Equal(policy.Id, x.PolicyId);
            Assert.Equal(2, x.PolicyVersion);
        });
    }

    [Fact]
    public void Calculate_FollowingMonthConvention_StartsInNextCalendarMonth()
    {
        var asset = CreateCapitalizedAsset(inServiceDate: new DateOnly(2026, 2, 18));
        var schedule = FixedAssetDepreciationSchedule.Calculate(
            asset, CreatePolicy(DepreciationStartConvention.FollowingMonth));

        Assert.Equal(new DateOnly(2026, 3, 1), schedule[0].Period);
    }

    [Fact]
    public void Calculate_UsesExplicitMidpointRoundingPolicy()
    {
        var asset = CreateCapitalizedAsset(cost: 9.99m, life: 6);
        var toEven = FixedAssetDepreciationSchedule.Calculate(
            asset, CreatePolicy(rounding: MidpointRounding.ToEven));
        var away = FixedAssetDepreciationSchedule.Calculate(
            asset, CreatePolicy(rounding: MidpointRounding.AwayFromZero));

        Assert.Equal(1.66m, toEven[0].DepreciationAmount.Amount);
        Assert.Equal(1.67m, away[0].DepreciationAmount.Amount);
        Assert.Equal(9.99m, toEven.Sum(x => x.DepreciationAmount.Amount));
        Assert.Equal(9.99m, away.Sum(x => x.DepreciationAmount.Amount));
    }

    [Fact]
    public void Calculate_DoesNotDepreciateResidualValue()
    {
        var asset = CreateCapitalizedAsset(cost: 100m, residual: 10m, life: 3);
        var schedule = FixedAssetDepreciationSchedule.Calculate(asset, CreatePolicy());

        Assert.Equal(90m, schedule.Sum(x => x.DepreciationAmount.Amount));
    }

    [Fact]
    public void Calculate_ReturnsNoPeriodsWhenAssetHasNoDepreciableBase()
    {
        var asset = CreateCapitalizedAsset(cost: 100m, residual: 100m, life: 3);

        Assert.Empty(FixedAssetDepreciationSchedule.Calculate(asset, CreatePolicy()));
    }

    [Fact]
    public void Calculate_RejectsPolicyFromAnotherFinancialBook()
    {
        var asset = CreateCapitalizedAsset();
        var otherBookPolicy = FixedAssetDepreciationPolicy.Create(
            Guid.NewGuid(), Guid.NewGuid(), 1, new DateOnly(2026, 1, 1),
            DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven);

        Assert.Throws<DomainException>(() =>
            FixedAssetDepreciationSchedule.Calculate(asset, otherBookPolicy));
    }

    [Fact]
    public void Calculate_RejectsPolicyNotEffectiveForFirstDepreciationPeriod()
    {
        var asset = CreateCapitalizedAsset();
        var policy = CreatePolicy(effectiveFrom: new DateOnly(2026, 3, 1));

        Assert.Throws<DomainException>(() =>
            FixedAssetDepreciationSchedule.Calculate(asset, policy));
    }

    [Fact]
    public void CreatePolicy_RequiresEffectiveDateAtMonthStart()
    {
        Assert.Throws<ArgumentException>(() =>
            FixedAssetDepreciationPolicy.Create(
                Guid.NewGuid(), BookId, 1, new DateOnly(2026, 1, 2),
                DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven));
    }

    [Fact]
    public void CreatePolicy_RejectsNonPositiveVersion()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FixedAssetDepreciationPolicy.Create(
                Guid.NewGuid(), BookId, 0, new DateOnly(2026, 1, 1),
                DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven));
    }
}
