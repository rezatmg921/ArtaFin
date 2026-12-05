using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Finance;

public sealed class BankLoanPaymentScheduleTests
{
    private static BankLoanContract CreateContract() =>
        BankLoanContract.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "LOAN-001",
            new DateOnly(2026, 12, 1), new Money(1_000_000m, "IRR"), 0.12m,
            new DateOnly(2027, 1, 1), 3, DateTimeOffset.UtcNow);

    private static DateOnly[] DueDates() =>
    [
        new(2027, 1, 1),
        new(2027, 2, 1),
        new(2027, 3, 1)
    ];

    [Fact]
    public void Create_StoresCalculatedPrincipalAndInterestComponents()
    {
        var contract = CreateContract();
        var schedule = BankLoanPaymentSchedule.Create(
            Guid.NewGuid(), contract, 1, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DueDates());

        Assert.Equal(contract.FinancialBookId, schedule.FinancialBookId);
        Assert.Equal(contract.Id, schedule.BankLoanContractId);
        Assert.Equal(1, schedule.Version);
        Assert.Equal(BankLoanPaymentScheduleStatus.Draft, schedule.Status);
        Assert.Equal(3, schedule.Installments.Count);
        Assert.Equal(1, schedule.Installments[0].InstallmentNumber);
        Assert.Equal(new DateOnly(2027, 2, 1), schedule.Installments[1].DueDate);
        Assert.Equal(10_000m, schedule.Installments[0].InterestComponentAmount);
        Assert.Equal(
            schedule.Installments[0].PrincipalComponentAmount + schedule.Installments[0].InterestComponentAmount,
            schedule.Installments[0].TotalPaymentAmount);
        Assert.Equal(0m, schedule.Installments[^1].ClosingPrincipalAmount);
    }

    [Fact]
    public void Create_RejectsInconsistentVersionAndSupersededSchedule()
    {
        var contract = CreateContract();

        Assert.Throws<ArgumentException>(() => BankLoanPaymentSchedule.Create(
            Guid.NewGuid(), contract, 1, Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, DueDates()));
        Assert.Throws<ArgumentException>(() => BankLoanPaymentSchedule.Create(
            Guid.NewGuid(), contract, 2, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DueDates()));
    }

    [Fact]
    public void Create_RejectsDatesThatDoNotMatchContract()
    {
        var contract = CreateContract();

        Assert.Throws<ArgumentException>(() => BankLoanPaymentSchedule.Create(
            Guid.NewGuid(), contract, 1, null, Guid.NewGuid(), DateTimeOffset.UtcNow,
            [new DateOnly(2027, 1, 2), new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 1)]));
    }

    [Fact]
    public void Finalize_RecordsActorAndTimeAndCannotBeRepeated()
    {
        var schedule = BankLoanPaymentSchedule.Create(
            Guid.NewGuid(), CreateContract(), 1, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DueDates());
        var actor = Guid.NewGuid();
        var finalizedAt = DateTimeOffset.UtcNow;

        schedule.Finalize(actor, finalizedAt);

        Assert.Equal(BankLoanPaymentScheduleStatus.Finalized, schedule.Status);
        Assert.Equal(actor, schedule.FinalizedBy);
        Assert.Equal(finalizedAt, schedule.FinalizedAt);
        Assert.Throws<DomainException>(() => schedule.Finalize(actor, finalizedAt));
    }

    [Fact]
    public void MarkSuperseded_OnlyAllowsFinalizedSchedule()
    {
        var schedule = BankLoanPaymentSchedule.Create(
            Guid.NewGuid(), CreateContract(), 1, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DueDates());

        Assert.Throws<DomainException>(() => schedule.MarkSuperseded());
        schedule.Finalize(Guid.NewGuid(), DateTimeOffset.UtcNow);
        schedule.MarkSuperseded();

        Assert.Equal(BankLoanPaymentScheduleStatus.Superseded, schedule.Status);
    }
}
