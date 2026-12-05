using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

/// <summary>
/// An immutable payment applied to one installment of a finalized bank-loan
/// schedule. Principal and interest are recorded separately because they post
/// to different ledger accounts. Fees and late charges require separate,
/// contract-specific components and are intentionally not inferred here.
/// </summary>
public sealed class BankLoanInstallmentPayment : AggregateRoot
{
    public const int MaxDescriptionLength = 500;
    public const int MaxReversalReasonLength = 450;
    public const int MaxReferenceLength = 100;

    public Guid FinancialBookId { get; private set; }
    public Guid BankLoanContractId { get; private set; }
    public Guid PaymentScheduleId { get; private set; }
    public Guid ScheduleLineId { get; private set; }
    public Guid CashAccountId { get; private set; }
    public Guid? InterestExpenseAccountId { get; private set; }
    public Guid JournalEntryId { get; private set; }
    public decimal PrincipalAmount { get; private set; }
    public decimal InterestAmount { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = null!;
    public Money PaymentMoney => new(Amount, Currency);
    public DateOnly PaymentDate { get; private set; }
    public string Description { get; private set; } = null!;
    public string? Reference { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string IdempotencyKey { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public DateTimeOffset? ReversedAt { get; private set; }
    public Guid? ReversedBy { get; private set; }
    public Guid? ReversalJournalEntryId { get; private set; }
    public string? ReversalReason { get; private set; }
    public string? ReversalIdempotencyKey { get; private set; }
    public string? ReversalRequestHash { get; private set; }

    private BankLoanInstallmentPayment() : base(Guid.NewGuid()) { }

    private BankLoanInstallmentPayment(
        Guid id, Guid financialBookId, Guid bankLoanContractId,
        Guid paymentScheduleId, Guid scheduleLineId, Guid cashAccountId,
        Guid? interestExpenseAccountId, Guid journalEntryId,
        Money principal, Money interest, DateOnly paymentDate,
        string description, string? reference, Guid createdBy,
        DateTimeOffset createdAt, string idempotencyKey, string requestHash) : base(id)
    {
        FinancialBookId = financialBookId;
        BankLoanContractId = bankLoanContractId;
        PaymentScheduleId = paymentScheduleId;
        ScheduleLineId = scheduleLineId;
        CashAccountId = cashAccountId;
        InterestExpenseAccountId = interestExpenseAccountId;
        JournalEntryId = journalEntryId;
        PrincipalAmount = principal.Amount;
        InterestAmount = interest.Amount;
        Amount = principal.Amount + interest.Amount;
        Currency = principal.Currency;
        PaymentDate = paymentDate;
        Description = description;
        Reference = reference;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        IdempotencyKey = idempotencyKey;
        RequestHash = requestHash.ToUpperInvariant();
    }

    public static BankLoanInstallmentPayment Create(
        Guid id, Guid financialBookId, Guid bankLoanContractId,
        Guid paymentScheduleId, Guid scheduleLineId, Guid cashAccountId,
        Guid? interestExpenseAccountId, Guid journalEntryId,
        decimal principalAmount, decimal interestAmount, string currency,
        DateOnly paymentDate, string description, string? reference,
        Guid createdBy, DateTimeOffset createdAt,
        string idempotencyKey, string requestHash)
    {
        if (id == Guid.Empty) throw new ArgumentException("Payment id is required.", nameof(id));
        if (financialBookId == Guid.Empty) throw new ArgumentException("Financial book id is required.", nameof(financialBookId));
        if (bankLoanContractId == Guid.Empty) throw new ArgumentException("Bank loan contract id is required.", nameof(bankLoanContractId));
        if (paymentScheduleId == Guid.Empty) throw new ArgumentException("Payment schedule id is required.", nameof(paymentScheduleId));
        if (scheduleLineId == Guid.Empty) throw new ArgumentException("Schedule line id is required.", nameof(scheduleLineId));
        if (cashAccountId == Guid.Empty) throw new ArgumentException("Cash or bank account id is required.", nameof(cashAccountId));
        if (journalEntryId == Guid.Empty) throw new ArgumentException("Journal entry id is required.", nameof(journalEntryId));
        if (createdBy == Guid.Empty) throw new ArgumentException("Creator id is required.", nameof(createdBy));
        if (principalAmount < 0m) throw new ArgumentOutOfRangeException(nameof(principalAmount));
        if (interestAmount < 0m) throw new ArgumentOutOfRangeException(nameof(interestAmount));
        if (principalAmount == 0m && interestAmount == 0m)
            throw new ArgumentException("A loan installment payment must contain principal or interest.");

        var principal = new Money(principalAmount, currency);
        var interest = new Money(interestAmount, currency);
        if (interest.Amount > 0m && (!interestExpenseAccountId.HasValue || interestExpenseAccountId == Guid.Empty))
            throw new ArgumentException("An interest expense account is required when interest is paid.", nameof(interestExpenseAccountId));
        if (interest.Amount == 0m && interestExpenseAccountId.HasValue && interestExpenseAccountId == Guid.Empty)
            throw new ArgumentException("Interest expense account id cannot be empty.", nameof(interestExpenseAccountId));

        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException("Payment description is required.", nameof(description));
        var normalizedDescription = description.Trim();
        if (normalizedDescription.Length > MaxDescriptionLength)
            throw new ArgumentException($"Description cannot exceed {MaxDescriptionLength} characters.", nameof(description));
        var normalizedReference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (normalizedReference?.Length > MaxReferenceLength)
            throw new ArgumentException($"Reference cannot exceed {MaxReferenceLength} characters.", nameof(reference));

        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 128 || idempotencyKey.Any(char.IsControl))
            throw new ArgumentException("A valid idempotency key is required.", nameof(idempotencyKey));
        if (requestHash is null || requestHash.Length != 64 || !requestHash.All(Uri.IsHexDigit))
            throw new ArgumentException("A valid SHA-256 request hash is required.", nameof(requestHash));

        return new BankLoanInstallmentPayment(
            id, financialBookId, bankLoanContractId, paymentScheduleId,
            scheduleLineId, cashAccountId, interestExpenseAccountId, journalEntryId,
            principal, interest, paymentDate, normalizedDescription, normalizedReference,
            createdBy, createdAt, idempotencyKey, requestHash);
    }

    public void MarkReversed(
        Guid reversalJournalEntryId, Guid reversedBy, DateTimeOffset reversedAt,
        string reason, string idempotencyKey, string requestHash)
    {
        if (ReversedAt.HasValue)
            throw new DomainException("This bank loan installment payment has already been reversed.");
        if (reversalJournalEntryId == Guid.Empty || reversedBy == Guid.Empty)
            throw new ArgumentException("Reversal journal entry and user are required.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > MaxDescriptionLength)
            throw new ArgumentException($"Reversal reason is required and cannot exceed {MaxDescriptionLength} characters.", nameof(reason));
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 128 || idempotencyKey.Any(char.IsControl))
            throw new ArgumentException("A valid reversal idempotency key is required.", nameof(idempotencyKey));
        if (requestHash is null || requestHash.Length != 64 || !requestHash.All(Uri.IsHexDigit))
            throw new ArgumentException("A valid SHA-256 reversal request hash is required.", nameof(requestHash));

        ReversalJournalEntryId = reversalJournalEntryId;
        ReversedBy = reversedBy;
        ReversedAt = reversedAt;
        ReversalReason = reason.Trim();
        ReversalIdempotencyKey = idempotencyKey;
        ReversalRequestHash = requestHash.ToUpperInvariant();
    }
}
