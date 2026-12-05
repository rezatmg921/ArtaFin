using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

/// <summary>
/// Immutable record of funds received under a bank-loan contract.
/// The corresponding journal entry debits the selected cash/bank account
/// and credits the contract's loan-liability account.
/// </summary>
public sealed class BankLoanDisbursement : AggregateRoot
{
    public const int MaxDescriptionLength = 500;
    public const int MaxReferenceLength = 100;
    public const int MaxIdempotencyKeyLength = 128;

    public Guid FinancialBookId { get; private set; }
    public Guid BankLoanContractId { get; private set; }
    public Guid CashAccountId { get; private set; }
    public Guid JournalEntryId { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = null!;
    public Money DisbursementMoney => new(Amount, Currency);
    public DateOnly DisbursementDate { get; private set; }
    public string Description { get; private set; } = null!;
    public string? Reference { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string IdempotencyKey { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;

    private BankLoanDisbursement() : base(Guid.NewGuid()) { }

    private BankLoanDisbursement(
        Guid id,
        Guid financialBookId,
        Guid bankLoanContractId,
        Guid cashAccountId,
        Guid journalEntryId,
        Money amount,
        DateOnly disbursementDate,
        string description,
        string? reference,
        Guid createdBy,
        DateTimeOffset createdAt,
        string idempotencyKey,
        string requestHash) : base(id)
    {
        FinancialBookId = financialBookId;
        BankLoanContractId = bankLoanContractId;
        CashAccountId = cashAccountId;
        JournalEntryId = journalEntryId;
        Amount = amount.Amount;
        Currency = amount.Currency;
        DisbursementDate = disbursementDate;
        Description = description;
        Reference = reference;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        IdempotencyKey = idempotencyKey;
        RequestHash = requestHash;
    }

    public static BankLoanDisbursement Create(
        Guid id,
        Guid financialBookId,
        Guid bankLoanContractId,
        Guid cashAccountId,
        Guid journalEntryId,
        decimal amount,
        string currency,
        DateOnly disbursementDate,
        string description,
        string? reference,
        Guid createdBy,
        DateTimeOffset createdAt,
        string idempotencyKey,
        string requestHash)
    {
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id is required.", nameof(financialBookId));
        if (bankLoanContractId == Guid.Empty)
            throw new ArgumentException("Bank loan contract id is required.", nameof(bankLoanContractId));
        if (cashAccountId == Guid.Empty)
            throw new ArgumentException("Cash or bank account id is required.", nameof(cashAccountId));
        if (journalEntryId == Guid.Empty)
            throw new ArgumentException("Journal entry id is required.", nameof(journalEntryId));
        if (createdBy == Guid.Empty)
            throw new ArgumentException("Creator user id is required.", nameof(createdBy));

        var money = new Money(amount, currency);
        if (money.Amount <= 0m)
            throw new ArgumentOutOfRangeException(nameof(amount), "Disbursed amount must be greater than zero.");

        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException("Disbursement description is required.", nameof(description));
        var normalizedDescription = description.Trim();
        if (normalizedDescription.Length > MaxDescriptionLength)
            throw new ArgumentException(
                $"Description cannot exceed {MaxDescriptionLength} characters.", nameof(description));

        var normalizedReference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (normalizedReference?.Length > MaxReferenceLength)
            throw new ArgumentException(
                $"Reference cannot exceed {MaxReferenceLength} characters.", nameof(reference));

        if (string.IsNullOrWhiteSpace(idempotencyKey) ||
            idempotencyKey.Length > MaxIdempotencyKeyLength ||
            idempotencyKey.Any(char.IsControl))
            throw new ArgumentException("A valid idempotency key is required.", nameof(idempotencyKey));

        if (requestHash is null || requestHash.Length != 64 || !requestHash.All(Uri.IsHexDigit))
            throw new ArgumentException("A valid SHA-256 request hash is required.", nameof(requestHash));

        return new BankLoanDisbursement(
            id, financialBookId, bankLoanContractId, cashAccountId, journalEntryId,
            money, disbursementDate, normalizedDescription, normalizedReference,
            createdBy, createdAt, idempotencyKey, requestHash);
    }
}
