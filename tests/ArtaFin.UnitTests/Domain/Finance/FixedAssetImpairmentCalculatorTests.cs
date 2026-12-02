using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Domain.Finance;

public sealed class FixedAssetImpairmentCalculatorTests
{
    [Fact]
    public void CalculateLoss_UsesCarryingAmountAfterDepreciationAndPriorImpairment()
    {
        var loss = FixedAssetImpairmentCalculator.CalculateLoss(
            acquisitionCost: 100m,
            residualValue: 10m,
            postedDepreciation: 20m,
            postedImpairment: 5m,
            recoverableAmount: 60m);

        Assert.Equal(15m, loss);
    }

    [Fact]
    public void CalculateLoss_RejectsRecoverableAmountBelowResidualValue()
    {
        Assert.Throws<DomainException>(() =>
            FixedAssetImpairmentCalculator.CalculateLoss(100m, 10m, 20m, 0m, 9m));
    }

    [Fact]
    public void CalculateLoss_RejectsRecoverableAmountAtOrAboveCarryingAmount()
    {
        Assert.Throws<DomainException>(() =>
            FixedAssetImpairmentCalculator.CalculateLoss(100m, 10m, 20m, 0m, 80m));
    }

    [Fact]
    public void CalculateLoss_RejectsAmountsAboveDepreciableBase()
    {
        Assert.Throws<DomainException>(() =>
            FixedAssetImpairmentCalculator.CalculateLoss(100m, 10m, 80m, 11m, 5m));
    }

    [Theory]
    [InlineData(60m, 90m, 80m, 15m, 15m)]
    [InlineData(60m, 95m, 75m, 15m, 15m)]
    [InlineData(60m, 100m, 100m, 15m, 15m)]
    [InlineData(60m, 70m, 100m, 15m, 10m)]
    public void CalculateReversalAmount_AppliesBothIas36Caps(
        decimal carrying, decimal recoverable, decimal withoutImpairment,
        decimal remainingImpairment, decimal expected)
    {
        var amount = FixedAssetImpairmentCalculator.CalculateReversalAmount(
            carrying, recoverable, withoutImpairment, remainingImpairment);

        Assert.Equal(expected, amount);
    }

    [Fact]
    public void CalculateReversalAmount_ReturnsZeroWhenThereIsNoHeadroom()
    {
        Assert.Equal(0m, FixedAssetImpairmentCalculator.CalculateReversalAmount(
            80m, 95m, 75m, 15m));
    }

    [Fact]
    public void CalculateReversalAmount_RejectsNegativeInputs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FixedAssetImpairmentCalculator.CalculateReversalAmount(80m, 90m, -1m, 15m));
    }

    [Fact]
    public void CalculateNextDepreciationAmount_AllocatesImpairmentProspectively()
    {
        var amount = FixedAssetImpairmentCalculator.CalculateNextDepreciationAmount(
            acquisitionCost: 100m,
            residualValue: 10m,
            postedDepreciation: 20m,
            impairmentEffectiveBeforePeriod: 10m,
            remainingPeriods: 4,
            Currency.FromCode("USD"),
            MidpointRounding.ToEven);

        Assert.Equal(15m, amount.Amount);
    }

    [Fact]
    public void CalculateNextDepreciationAmount_LastPeriodAbsorbsRoundingRemainder()
    {
        var amount = FixedAssetImpairmentCalculator.CalculateNextDepreciationAmount(
            acquisitionCost: 100m,
            residualValue: 0m,
            postedDepreciation: 66.66m,
            impairmentEffectiveBeforePeriod: 0m,
            remainingPeriods: 1,
            Currency.FromCode("USD"),
            MidpointRounding.ToEven);

        Assert.Equal(33.34m, amount.Amount);
    }
}
