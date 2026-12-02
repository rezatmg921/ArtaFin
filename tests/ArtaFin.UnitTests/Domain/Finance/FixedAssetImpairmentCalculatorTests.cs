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
            acquisitionCost: 100m, residualValue: 10m, postedDepreciation: 20m,
            postedImpairment: 5m, recoverableAmount: 60m);
        Assert.Equal(15m, loss);
    }

    [Fact]
    public void CalculateLoss_AllowsRecoverableAmountBelowResidualValue()
    {
        var loss = FixedAssetImpairmentCalculator.CalculateLoss(100m, 10m, 80m, 11m, 5m);
        Assert.Equal(4m, loss);
    }

    [Fact]
    public void CalculateLoss_RejectsRecoverableAmountAtOrAboveCarryingAmount()
    {
        Assert.Throws<DomainException>(() =>
            FixedAssetImpairmentCalculator.CalculateLoss(100m, 10m, 20m, 0m, 80m));
    }

    [Fact]
    public void CalculateLoss_RejectsPostedDepreciationAboveDepreciableBase()
    {
        Assert.Throws<DomainException>(() =>
            FixedAssetImpairmentCalculator.CalculateLoss(100m, 10m, 91m, 0m, 5m));
    }

    [Fact]
    public void CalculateLoss_RejectsPostedImpairmentAboveRemainingCarryingAmount()
    {
        Assert.Throws<DomainException>(() =>
            FixedAssetImpairmentCalculator.CalculateLoss(100m, 10m, 20m, 81m, 0m));
    }

    [Fact]
    public void CalculateLoss_RejectsNegativeRecoverableAmount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FixedAssetImpairmentCalculator.CalculateLoss(100m, 10m, 20m, 0m, -1m));
    }

    [Theory]
    [InlineData("60", "90", "80", "15", "15")]
    [InlineData("60", "95", "75", "15", "15")]
    [InlineData("60", "100", "100", "15", "15")]
    [InlineData("60", "70", "100", "15", "10")]
    public void CalculateReversalAmount_AppliesBothIas36Caps(
        string carrying, string recoverable, string withoutImpairment,
        string remainingImpairment, string expected)
    {
        var amount = FixedAssetImpairmentCalculator.CalculateReversalAmount(
            decimal.Parse(carrying), decimal.Parse(recoverable),
            decimal.Parse(withoutImpairment), decimal.Parse(remainingImpairment));
        Assert.Equal(decimal.Parse(expected), amount);
    }

    [Fact]
    public void CalculateReversalAmount_ReturnsZeroWhenThereIsNoHeadroom()
    {
        Assert.Equal(0m, FixedAssetImpairmentCalculator.CalculateReversalAmount(80m, 95m, 75m, 15m));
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
            100m, 10m, 20m, 10m, 4, Currency.FromCode("USD"), MidpointRounding.ToEven);
        Assert.Equal(15m, amount.Amount);
    }

    [Fact]
    public void CalculateNextDepreciationAmount_ReturnsZeroWhenImpairmentReducesCarryingBelowResidualValue()
    {
        var amount = FixedAssetImpairmentCalculator.CalculateNextDepreciationAmount(
            100m, 10m, 20m, 75m, 4, Currency.FromCode("USD"), MidpointRounding.ToEven);
        Assert.Equal(0m, amount.Amount);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    public void CalculateNextDepreciationAmount_RejectsNonPositiveAcquisitionCost(
        decimal acquisitionCost, decimal residualValue)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FixedAssetImpairmentCalculator.CalculateNextDepreciationAmount(
                acquisitionCost, residualValue, 0m, 0m, 1,
                Currency.FromCode("USD"), MidpointRounding.ToEven));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void CalculateNextDepreciationAmount_RejectsResidualOutsideAcquisitionCost(decimal residualValue)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FixedAssetImpairmentCalculator.CalculateNextDepreciationAmount(
                100m, residualValue, 0m, 0m, 1,
                Currency.FromCode("USD"), MidpointRounding.ToEven));
    }

    [Fact]
    public void CalculateNextDepreciationAmount_RejectsNegativePostedDepreciation()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FixedAssetImpairmentCalculator.CalculateNextDepreciationAmount(
                100m, 10m, -1m, 0m, 1, Currency.FromCode("USD"), MidpointRounding.ToEven));
    }

    [Fact]
    public void CalculateNextDepreciationAmount_RejectsNegativeImpairment()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FixedAssetImpairmentCalculator.CalculateNextDepreciationAmount(
                100m, 10m, 0m, -1m, 1, Currency.FromCode("USD"), MidpointRounding.ToEven));
    }

    [Fact]
    public void CalculateNextDepreciationAmount_LastPeriodAbsorbsRoundingRemainder()
    {
        var amount = FixedAssetImpairmentCalculator.CalculateNextDepreciationAmount(
            100m, 0m, 66.66m, 0m, 1, Currency.FromCode("USD"), MidpointRounding.ToEven);
        Assert.Equal(33.34m, amount.Amount);
    }
}
