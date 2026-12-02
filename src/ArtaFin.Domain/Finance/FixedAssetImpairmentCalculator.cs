using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

/// <summary>
/// Pure calculations for impairment loss recognition and prospective depreciation.
/// Historical posted amounts are inputs and are never rewritten.
/// </summary>
public static class FixedAssetImpairmentCalculator
{
    public static decimal CalculateLoss(
        decimal acquisitionCost,
        decimal residualValue,
        decimal postedDepreciation,
        decimal postedImpairment,
        decimal recoverableAmount)
    {
        if (acquisitionCost <= 0m || residualValue < 0m || residualValue > acquisitionCost)
            throw new ArgumentOutOfRangeException(nameof(acquisitionCost));
        if (postedDepreciation < 0m || postedImpairment < 0m)
            throw new ArgumentOutOfRangeException(nameof(postedDepreciation));

        var depreciableBase = acquisitionCost - residualValue;
        if (postedDepreciation + postedImpairment > depreciableBase)
            throw new DomainException("Posted depreciation and impairment exceed the asset's depreciable base.");

        var carryingAmount = acquisitionCost - postedDepreciation - postedImpairment;
        if (recoverableAmount < residualValue || recoverableAmount >= carryingAmount)
            throw new DomainException(
                "Recoverable amount must be below carrying amount and cannot be below the asset's residual value.");

        return carryingAmount - recoverableAmount;
    }

    /// <summary>
    /// Calculates an IAS 36 impairment reversal, limited both by the remaining
    /// impairment balance and by the carrying amount that would exist had no
    /// impairment ever been recognized.
    /// </summary>
    public static decimal CalculateReversalAmount(
        decimal currentCarryingAmount,
        decimal recoverableAmount,
        decimal carryingAmountWithoutImpairment,
        decimal remainingImpairmentBalance)
    {
        if (currentCarryingAmount < 0m || recoverableAmount < 0m ||
            carryingAmountWithoutImpairment < 0m || remainingImpairmentBalance < 0m)
            throw new ArgumentOutOfRangeException(nameof(currentCarryingAmount));

        var reversalHeadroom = Math.Max(0m,
            Math.Min(recoverableAmount, carryingAmountWithoutImpairment) - currentCarryingAmount);
        return Math.Min(reversalHeadroom, remainingImpairmentBalance);
    }

    public static Money CalculateNextDepreciationAmount(
        decimal acquisitionCost,
        decimal residualValue,
        decimal postedDepreciation,
        decimal impairmentEffectiveBeforePeriod,
        int remainingPeriods,
        Currency currency,
        MidpointRounding rounding)
    {
        if (acquisitionCost <= 0m)
            throw new ArgumentOutOfRangeException(nameof(acquisitionCost));
        if (residualValue < 0m || residualValue > acquisitionCost)
            throw new ArgumentOutOfRangeException(nameof(residualValue));
        if (remainingPeriods <= 0)
            throw new ArgumentOutOfRangeException(nameof(remainingPeriods));
        if (postedDepreciation < 0m)
            throw new ArgumentOutOfRangeException(nameof(postedDepreciation));
        if (impairmentEffectiveBeforePeriod < 0m)
            throw new ArgumentOutOfRangeException(nameof(impairmentEffectiveBeforePeriod));

        var remaining = acquisitionCost - residualValue -
            postedDepreciation - impairmentEffectiveBeforePeriod;
        if (remaining < 0m)
            throw new DomainException("Posted depreciation and impairment exceed the asset's depreciable base.");

        var amount = remainingPeriods == 1
            ? remaining
            : decimal.Round(remaining / remainingPeriods, currency.MinorUnit, rounding);
        return new Money(amount, currency);
    }
}
