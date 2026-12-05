using ArtaFin.Domain.Finance;

namespace ArtaFin.Domain.Finance;

/// <summary>
/// Generates equal monthly amortizing installments from an explicitly supplied
/// nominal annual rate. The monthly periodic rate is annualRate / 12.
/// This policy does not infer daily accrual, grace periods, fees, late charges,
/// or contract-specific bank conventions.
/// </summary>
public static class BankLoanInstallmentCalculator
{
    public const int MaxInstallments = 1200;

    public static IReadOnlyList<BankLoanInstallmentCalculation> Calculate(
        Money principal,
        decimal nominalAnnualRate,
        IReadOnlyList<DateOnly> dueDates)
    {
        ArgumentNullException.ThrowIfNull(dueDates);

        if (principal.Amount <= 0m)
            throw new ArgumentOutOfRangeException(nameof(principal), "Loan principal must be positive.");
        if (nominalAnnualRate < 0m)
            throw new ArgumentOutOfRangeException(nameof(nominalAnnualRate), "Annual rate cannot be negative.");
        if (dueDates.Count is < 1 or > MaxInstallments)
            throw new ArgumentOutOfRangeException(nameof(dueDates),
                $"A loan schedule must contain between 1 and {MaxInstallments} installments.");

        for (var index = 0; index < dueDates.Count; index++)
        {
            if (index > 0 && dueDates[index] <= dueDates[index - 1])
                throw new ArgumentException("Installment due dates must be strictly increasing.", nameof(dueDates));
        }

        var currency = principal.CurrencyInfo;
        var periodicRate = checked(nominalAnnualRate / 12m);
        var regularPayment = CalculateRegularPayment(principal.Amount, periodicRate, dueDates.Count);
        regularPayment = decimal.Round(regularPayment, currency.MinorUnit, MidpointRounding.AwayFromZero);

        var results = new List<BankLoanInstallmentCalculation>(dueDates.Count);
        var openingPrincipal = principal.Amount;
        decimal totalInterest = 0m;

        for (var index = 0; index < dueDates.Count; index++)
        {
            var interestAmount = decimal.Round(
                checked(openingPrincipal * periodicRate),
                currency.MinorUnit,
                MidpointRounding.AwayFromZero);

            // The last installment absorbs all rounding drift so principal closes
            // exactly to zero and the schedule reconciles to the original principal.
            var principalAmount = index == dueDates.Count - 1
                ? openingPrincipal
                : regularPayment - interestAmount;

            if (principalAmount <= 0m || principalAmount > openingPrincipal)
                throw new ArgumentException(
                    "The selected rate and term do not produce a positive amortizing installment.");

            var paymentAmount = checked(principalAmount + interestAmount);
            var closingPrincipal = openingPrincipal - principalAmount;

            results.Add(new BankLoanInstallmentCalculation(
                index + 1,
                dueDates[index],
                new Money(openingPrincipal, currency),
                new Money(paymentAmount, currency),
                new Money(principalAmount, currency),
                new Money(interestAmount, currency),
                new Money(closingPrincipal, currency)));

            totalInterest = checked(totalInterest + interestAmount);
            openingPrincipal = closingPrincipal;
        }

        return results.AsReadOnly();
    }

    private static decimal CalculateRegularPayment(decimal principal, decimal periodicRate, int periods)
    {
        if (periodicRate == 0m)
            return principal / periods;

        // Decimal exponentiation avoids floating-point drift in financial amounts.
        var factor = 1m;
        for (var index = 0; index < periods; index++)
            factor = checked(factor * (1m + periodicRate));

        return checked(principal * periodicRate * factor / (factor - 1m));
    }
}

/// <summary>One equal-payment amortization row, with principal and interest separated.</summary>
public sealed record BankLoanInstallmentCalculation(
    int InstallmentNumber,
    DateOnly DueDate,
    Money OpeningPrincipal,
    Money TotalPayment,
    Money PrincipalComponent,
    Money InterestComponent,
    Money ClosingPrincipal);
