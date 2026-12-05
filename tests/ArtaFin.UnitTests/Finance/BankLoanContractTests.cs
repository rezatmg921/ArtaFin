using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Finance;

public sealed class BankLoanContractTests
{
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly Guid ObligationId = Guid.NewGuid();
    private static readonly DateOnly DisbursementDate = new(2026, 12, 1);
    private static readonly DateOnly FirstInstallmentDate = new(2027, 1, 1);

    private static BankLoanContract CreateContract(
        decimal annualRate = 0.12m,
        int installmentCount = 3,
        DateOnly? firstInstallmentDate = null,
        BankLoanCalculationConvention convention =
            BankLoanCalculationConvention.NominalAnnualRateDividedBy12) =>
        BankLoanContract.Create(
            Guid.NewGuid(), BookId, ObligationId, " BL-1405-001 ",
            DisbursementDate, new Money(1_000_000m, "IRR"), annualRate,
            firstInstallmentDate ?? FirstInstallmentDate, installmentCount,
            new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), convention);

    [Fact]
    public void Create_StoresExplicitContractTerms()
    {
        var contract = CreateContract();

        Assert.Equal(BookId, contract.FinancialBookId);
        Assert.Equal(ObligationId, contract.FinancialObligationId);
        Assert.Equal("BL-1405-001", contract.ContractNumber);
        Assert.Equal(1_000_000m, contract.Principal.Amount);
        Assert.Equal("IRR", contract.Principal.Currency);
        Assert.Equal(0.12m, contract.NominalAnnualRate);
        Assert.Equal(BankLoanCalculationConvention.NominalAnnualRateDividedBy12,
            contract.CalculationConvention);
        Assert.Equal(3, contract.InstallmentCount);
        Assert.Equal(BankLoanContractStatus.Active, contract.Status);
    }

    [Fact]
    public void Create_RejectsNegativeAnnualRate()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateContract(annualRate: -0.01m));
    }

    [Fact]
    public void Create_RejectsFirstInstallmentOnOrBeforeDisbursement()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateContract(firstInstallmentDate: DisbursementDate));
    }

    [Fact]
    public void Create_RejectsInstallmentCountOutsideSupportedRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateContract(installmentCount: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CreateContract(installmentCount: BankLoanContract.MaxInstallments + 1));
    }

    [Fact]
    public void CalculateSchedule_UsesRecordedTermsAndFirstDueDate()
    {
        var contract = CreateContract();
        DateOnly[] dueDates =
        [
            new(2027, 1, 1),
            new(2027, 2, 1),
            new(2027, 3, 1)
        ];

        var schedule = contract.CalculateSchedule(dueDates);

        Assert.Equal(3, schedule.Count);
        Assert.Equal(10_000m, schedule[0].InterestComponent.Amount);
        Assert.Equal(0m, schedule[^1].ClosingPrincipal.Amount);
    }

    [Fact]
    public void CalculateSchedule_RejectsDateCountDifferentFromContract()
    {
        var contract = CreateContract();

        Assert.Throws<ArgumentException>(() => contract.CalculateSchedule(
            [new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 1)]));
    }

    [Fact]
    public void CalculateSchedule_RejectsFirstDateDifferentFromContract()
    {
        var contract = CreateContract();

        Assert.Throws<ArgumentException>(() => contract.CalculateSchedule(
        [
            new DateOnly(2027, 1, 2),
            new DateOnly(2027, 2, 1),
            new DateOnly(2027, 3, 1)
        ]));
    }

    [Fact]
    public void Complete_AndCancel_AreOneWayTransitions()
    {
        var completed = CreateContract();
        completed.Complete();
        Assert.Equal(BankLoanContractStatus.Completed, completed.Status);
        Assert.Throws<ArtaFin.Domain.Common.DomainException>(completed.Cancel);

        var cancelled = CreateContract();
        cancelled.Cancel();
        Assert.Equal(BankLoanContractStatus.Cancelled, cancelled.Status);
        Assert.Throws<ArtaFin.Domain.Common.DomainException>(cancelled.Complete);
    }
}
