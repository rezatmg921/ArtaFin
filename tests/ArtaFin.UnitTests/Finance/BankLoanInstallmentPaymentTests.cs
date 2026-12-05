using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Finance;

public sealed class BankLoanInstallmentPaymentTests
{
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly Guid ContractId = Guid.NewGuid();
    private static readonly Guid ScheduleId = Guid.NewGuid();
    private static readonly Guid ScheduleLineId = Guid.NewGuid();
    private static readonly Guid CashAccountId = Guid.NewGuid();
    private static readonly Guid InterestExpenseAccountId = Guid.NewGuid();
    private static readonly Guid JournalEntryId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static BankLoanInstallmentPayment Create(
        decimal principal = 8_000m,
        decimal interest = 2_000m,
        Guid? interestAccountId = null) =>
        BankLoanInstallmentPayment.Create(
            Guid.NewGuid(), BookId, ContractId, ScheduleId, ScheduleLineId,
            CashAccountId, interest > 0m ? interestAccountId ?? InterestExpenseAccountId : interestAccountId,
            JournalEntryId, principal, interest, "IRR",
            new DateOnly(2026, 12, 5), "Bank loan installment payment",
            "RCPT-001", UserId, Now, "bank-loan-payment-001", new string('A', 64));

    [Fact]
    public void Create_PreservesPrincipalAndInterestSeparately()
    {
        var payment = Create();

        Assert.Equal(BookId, payment.FinancialBookId);
        Assert.Equal(ContractId, payment.BankLoanContractId);
        Assert.Equal(ScheduleId, payment.PaymentScheduleId);
        Assert.Equal(ScheduleLineId, payment.ScheduleLineId);
        Assert.Equal(CashAccountId, payment.CashAccountId);
        Assert.Equal(InterestExpenseAccountId, payment.InterestExpenseAccountId);
        Assert.Equal(JournalEntryId, payment.JournalEntryId);
        Assert.Equal(8_000m, payment.PrincipalAmount);
        Assert.Equal(2_000m, payment.InterestAmount);
        Assert.Equal(10_000m, payment.Amount);
        Assert.Equal("IRR", payment.PaymentMoney.Currency);
        Assert.Equal("RCPT-001", payment.Reference);
        Assert.Equal(UserId, payment.CreatedBy);
        Assert.Equal("bank-loan-payment-001", payment.IdempotencyKey);
        Assert.Equal(new string('A', 64), payment.RequestHash);
    }

    [Fact]
    public void Create_AllowsPrincipalOnlyPaymentWithoutInterestAccount()
    {
        var payment = Create(principal: 10_000m, interest: 0m);

        Assert.Equal(10_000m, payment.Amount);
        Assert.Equal(0m, payment.InterestAmount);
        Assert.Null(payment.InterestExpenseAccountId);
    }

    [Fact]
    public void Create_RequiresInterestExpenseAccountWhenInterestIsPositive()
    {
        Assert.Throws<ArgumentException>(() =>
            BankLoanInstallmentPayment.Create(
                Guid.NewGuid(), BookId, ContractId, ScheduleId, ScheduleLineId,
                CashAccountId, null, JournalEntryId, 8_000m, 2_000m, "IRR",
                new DateOnly(2026, 12, 5), "Payment", null,
                UserId, Now, "payment-002", new string('B', 64)));
    }

    [Theory]
    [InlineData(-1, 2_000)]
    [InlineData(8_000, -1)]
    [InlineData(0, 0)]
    public void Create_RejectsNegativeOrEmptyComponents(decimal principal, decimal interest)
    {
        Assert.ThrowsAny<ArgumentException>(() => Create(principal, interest));
    }

    [Fact]
    public void Create_RejectsInvalidIdempotencyHash()
    {
        Assert.Throws<ArgumentException>(() =>
            BankLoanInstallmentPayment.Create(
                Guid.NewGuid(), BookId, ContractId, ScheduleId, ScheduleLineId,
                CashAccountId, InterestExpenseAccountId, JournalEntryId,
                8_000m, 2_000m, "IRR", new DateOnly(2026, 12, 5),
                "Payment", null, UserId, Now, "payment-003", "invalid"));
    }

    [Fact]
    public void MarkReversed_RecordsAuditMetadataWithoutChangingPayment()
    {
        var payment = Create();
        var reversalId = Guid.NewGuid();
        var reversedAt = Now.AddHours(1);

        payment.MarkReversed(
            reversalId, UserId, reversedAt, "Duplicate bank statement",
            "bank-loan-reversal-001", new string('D', 64));

        Assert.Equal(10_000m, payment.Amount);
        Assert.Equal(8_000m, payment.PrincipalAmount);
        Assert.Equal(2_000m, payment.InterestAmount);
        Assert.Equal(JournalEntryId, payment.JournalEntryId);
        Assert.Equal(reversalId, payment.ReversalJournalEntryId);
        Assert.Equal(UserId, payment.ReversedBy);
        Assert.Equal(reversedAt, payment.ReversedAt);
        Assert.Equal("Duplicate bank statement", payment.ReversalReason);
        Assert.Equal("bank-loan-reversal-001", payment.ReversalIdempotencyKey);
        Assert.Equal(new string('D', 64), payment.ReversalRequestHash);
    }

    [Fact]
    public void MarkReversed_RejectsEmptyReversalIdempotencyKey()
    {
        var payment = Create();

        Assert.Throws<ArgumentException>(() => payment.MarkReversed(
            Guid.NewGuid(), UserId, Now.AddHours(1), "Duplicate", " ",
            new string('D', 64)));
    }

    [Fact]
    public void MarkReversed_RejectsInvalidRequestHash()
    {
        var payment = Create();

        Assert.Throws<ArgumentException>(() => payment.MarkReversed(
            Guid.NewGuid(), UserId, Now.AddHours(1), "Duplicate",
            "reversal-001", "invalid"));
    }

    [Fact]
    public void MarkReversed_RejectsSecondReversal()
    {
        var payment = Create();
        payment.MarkReversed(
            Guid.NewGuid(), UserId, Now.AddHours(1), "Duplicate",
            "reversal-001", new string('D', 64));

        Assert.Throws<ArtaFin.Domain.Common.DomainException>(() =>
            payment.MarkReversed(
                Guid.NewGuid(), UserId, Now.AddHours(2), "Second reversal",
                "reversal-002", new string('E', 64)));
    }
}
