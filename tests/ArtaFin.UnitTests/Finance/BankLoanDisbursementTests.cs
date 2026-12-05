using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Finance;

public sealed class BankLoanDisbursementTests
{
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly Guid ContractId = Guid.NewGuid();
    private static readonly Guid CashAccountId = Guid.NewGuid();
    private static readonly Guid JournalEntryId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static BankLoanDisbursement Create(
        decimal amount = 1_000_000m,
        string currency = "IRR",
        string description = "Bank loan disbursement",
        string? reference = "DISB-001",
        string key = "loan-disbursement-001",
        string hash = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA") =>
        BankLoanDisbursement.Create(
            Guid.NewGuid(), BookId, ContractId, CashAccountId, JournalEntryId,
            amount, currency, new DateOnly(2026, 12, 5), description, reference,
            UserId, Now, key, hash);

    [Fact]
    public void Create_PreservesDisbursementAndAuditData()
    {
        var disbursement = Create();

        Assert.Equal(BookId, disbursement.FinancialBookId);
        Assert.Equal(ContractId, disbursement.BankLoanContractId);
        Assert.Equal(CashAccountId, disbursement.CashAccountId);
        Assert.Equal(JournalEntryId, disbursement.JournalEntryId);
        Assert.Equal(1_000_000m, disbursement.Amount);
        Assert.Equal("IRR", disbursement.DisbursementMoney.Currency);
        Assert.Equal(new DateOnly(2026, 12, 5), disbursement.DisbursementDate);
        Assert.Equal("Bank loan disbursement", disbursement.Description);
        Assert.Equal("DISB-001", disbursement.Reference);
        Assert.Equal(UserId, disbursement.CreatedBy);
        Assert.Equal(Now, disbursement.CreatedAt);
        Assert.Equal("loan-disbursement-001", disbursement.IdempotencyKey);
        Assert.Equal(new string('A', 64), disbursement.RequestHash);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_RejectsNonPositiveAmount(decimal amount)
    {
        Assert.ThrowsAny<ArgumentException>(() => Create(amount: amount));
    }

    [Fact]
    public void Create_RejectsMissingDescription()
    {
        Assert.Throws<ArgumentException>(() => Create(description: " "));
    }

    [Fact]
    public void Create_RejectsMissingIdempotencyKey()
    {
        Assert.Throws<ArgumentException>(() => Create(key: " "));
    }

    [Fact]
    public void Create_RejectsInvalidRequestHash()
    {
        Assert.Throws<ArgumentException>(() => Create(hash: "invalid"));
    }

    [Fact]
    public void Create_NormalizesOptionalReference()
    {
        var disbursement = Create(reference: "  ");

        Assert.Null(disbursement.Reference);
    }
}
