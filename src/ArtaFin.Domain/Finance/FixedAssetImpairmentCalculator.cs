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
        if (postedDepreciation < 0m || postedImpairment < 0m || recoverableAmount < 0m)
            throw new ArgumentOutOfRangeException(nameof(postedDepreciation));

        var depreciableBase = acquisitionCost - residualValue;
        if (postedDepreciation > depreciableBase)
            throw new DomainException("Posted depreciation exceeds the asset's depreciable base.");
        if (postedImpairment > acquisitionCost - postedDepreciation)
            throw new DomainException("Posted impairment exceeds the asset's remaining carrying amount.");

        var carryingAmount = acquisitionCost - postedDepreciation - postedImpairment;
        if (recoverableAmount >= carryingAmount)
            throw new DomainException("Recoverable amount must be below the asset's carrying amount.");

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

        var depreciableBase = acquisitionCost - residualValue;
        if (postedDepreciation > depreciableBase)
            throw new DomainException("Posted depreciation exceeds the asset's depreciable base.");
        var carryingAmountAfterImpairment = acquisitionCost -
            postedDepreciation - impairmentEffectiveBeforePeriod;
        if (carryingAmountAfterImpairment < 0m)
            throw new DomainException("Posted impairment exceeds the asset's remaining carrying amount.");

        // An impairment may reduce carrying amount below residual value.
        // In that case no further depreciation is charged until estimates change.
        var remaining = Math.Max(0m, carryingAmountAfterImpairment - residualValue);
        var amount = remainingPeriods == 1
            ? remaining
            : decimal.Round(remaining / remainingPeriods, currency.MinorUnit, rounding);
        return new Money(amount, currency);
    }
}
