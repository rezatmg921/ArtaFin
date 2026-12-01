using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

public enum FinancialPeriodEventType : byte
{
    Closed = 1,
    Reopened = 2
}

/// <summary>Append-only audit record for every financial-period state transition.</summary>
public sealed class FinancialPeriodEvent : Entity
{
    public Guid FinancialBookId { get; }
    public Guid FinancialPeriodId { get; }
    public FinancialPeriodEventType EventType { get; }
    public Guid PerformedByUserId { get; }
    public DateTimeOffset OccurredAt { get; }
    public string? Reason { get; }

    private FinancialPeriodEvent(Guid id, Guid financialBookId, Guid financialPeriodId,
        FinancialPeriodEventType eventType, Guid performedByUserId, DateTimeOffset occurredAt, string? reason) : base(id)
    {
        FinancialBookId = financialBookId;
        FinancialPeriodId = financialPeriodId;
        EventType = eventType;
        PerformedByUserId = performedByUserId;
        OccurredAt = occurredAt;
        Reason = reason;
    }

    public static FinancialPeriodEvent Record(Guid id, FinancialPeriod period,
        FinancialPeriodEventType eventType, Guid actorUserId, DateTimeOffset occurredAt, string? reason = null)
    {
        ArgumentNullException.ThrowIfNull(period);
        if (!Enum.IsDefined(eventType)) throw new ArgumentOutOfRangeException(nameof(eventType));
        if (actorUserId == Guid.Empty) throw new ArgumentException("Actor user id is required.", nameof(actorUserId));
        if (eventType == FinancialPeriodEventType.Reopened && string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A reason is required for reopening.", nameof(reason));
        return new FinancialPeriodEvent(id, period.FinancialBookId, period.Id, eventType,
            actorUserId, occurredAt, string.IsNullOrWhiteSpace(reason) ? null : reason.Trim());
    }
}
