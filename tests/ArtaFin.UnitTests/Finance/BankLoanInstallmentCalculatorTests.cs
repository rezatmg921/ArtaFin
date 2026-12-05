using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Finance;

public sealed class BankLoanInstallmentCalculatorTests
{
    [Fact]
    public void Calculate_SplitsEqualInstallmentsAndClosesPrincipalExactly()
    {
        var dates = new[]
        {
            new DateOnly(2027, 2, 1),
            new DateOnly(2027, 3, 1),
            new DateOnly(2027, 4, 1)
        };

        var result = BankLoanInstallmentCalculator.Calculate(
            new Money(1_000_000m, "IRR"), 0.12m, dates);

        Assert.Equal(3, result.Count);
        Assert.Equal(1_000_000m, result[0].InterestComponent.Amount);
        Assert.Equal(0m, result[^1].ClosingPrincipal.Amount);
        Assert.Equal(1_000_000m, result.Sum(x => x.PrincipalComponent.Amount));
        Assert.Equal(result[0].TotalPayment.Amount, result[1].TotalPayment.Amount);
        Assert.Equal(dates[2], result[^1].DueDate);
        Assert.All(result, row =>
        {
            Assert.Equal("IRR", row.TotalPayment.Currency);
            Assert.Equal(row.PrincipalComponent.Amount + row.InterestComponent.Amount,
                row.TotalPayment.Amount);
        });
    }

    [Fact]
    public void Calculate_ZeroRateDividesPrincipalAndAdjustsFinalInstallment()
    {
        var result = BankLoanInstallmentCalculator.Calculate(
            new Money(100m, "IRR"), 0m,
            [new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 1), new DateOnly(2027, 4, 1)]);

        Assert.Equal(33.33m, result[0].PrincipalComponent.Amount);
        Assert.Equal(33.33m, result[1].PrincipalComponent.Amount);
        Assert.Equal(33.34m, result[2].PrincipalComponent.Amount);
        Assert.All(result, row => Assert.Equal(0m, row.InterestComponent.Amount));
        Assert.Equal(0m, result[^1].ClosingPrincipal.Amount);
    }

    [Fact]
    public void Calculate_RejectsNonIncreasingDueDates()
    {
        Assert.Throws<ArgumentException>(() =>
            BankLoanInstallmentCalculator.Calculate(
                new Money(1_000m, "IRR"), 0.12m,
                [new DateOnly(2027, 3, 1), new DateOnly(2027, 2, 1)]));
    }

    [Fact]
    public void Calculate_RejectsRateThatWouldNotAmortizePrincipal()
    {
        Assert.Throws<ArgumentException>(() =>
            BankLoanInstallmentCalculator.Calculate(
                new Money(1_000m, "IRR"), 12m,
                [new DateOnly(2027, 2, 1)]));
    }
}
