using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

/// <summary>
/// Immutable audit record for an explicit account-parent change.
/// </summary>
public sealed class AccountHierarchyChange : AggregateRoot
{
    public const int MaxReasonLength = 500;

    public Guid FinancialBookId { get; }
    public Guid AccountId { get; }
    public Guid? PreviousParentAccountId { get; }
    public Guid? NewParentAccountId { get; }
    public Guid PerformedByUserId { get; }
    public DateTimeOffset OccurredAt { get; }
    public string Reason { get; }

    private AccountHierarchyChange(
        Guid id,
        Guid financialBookId,
        Guid accountId,
        Guid? previousParentAccountId,
        Guid? newParentAccountId,
        Guid performedByUserId,
        DateTimeOffset occurredAt,
        string reason) : base(id)
    {
        FinancialBookId = financialBookId;
        AccountId = accountId;
        PreviousParentAccountId = previousParentAccountId;
        NewParentAccountId = newParentAccountId;
        PerformedByUserId = performedByUserId;
        OccurredAt = occurredAt;
        Reason = reason;
    }

    public static AccountHierarchyChange Record(
        Guid id,
        Guid financialBookId,
        Guid accountId,
        Guid? previousParentAccountId,
        Guid? newParentAccountId,
        Guid performedByUserId,
        DateTimeOffset occurredAt,
        string reason)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("Change id cannot be empty.", nameof(id));
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(financialBookId));
        if (accountId == Guid.Empty)
            throw new ArgumentException("Account id cannot be empty.", nameof(accountId));
        if (performedByUserId == Guid.Empty)
            throw new ArgumentException("Performing user id cannot be empty.", nameof(performedByUserId));
        if (previousParentAccountId == Guid.Empty || newParentAccountId == Guid.Empty)
            throw new ArgumentException("Parent account ids cannot be empty.");
        if (previousParentAccountId == newParentAccountId)
            throw new DomainException("A hierarchy change must change the parent account.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A reason is required for an account hierarchy change.", nameof(reason));

        var normalizedReason = reason.Trim();
        if (normalizedReason.Length > MaxReasonLength)
            throw new ArgumentException($"Reason cannot exceed {MaxReasonLength} characters.", nameof(reason));

        return new AccountHierarchyChange(
            id, financialBookId, accountId, previousParentAccountId, newParentAccountId,
            performedByUserId, occurredAt, normalizedReason);
    }
}
