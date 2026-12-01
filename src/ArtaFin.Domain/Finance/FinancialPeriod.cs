using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

public enum FinancialPeriodStatus : byte
{
    Open = 1,
    Closed = 2
}

/// <summary>A non-overlapping accounting date range within one financial book.</summary>
public sealed class FinancialPeriod : AggregateRoot
{
    public const int MaxNameLength = 100;
    public Guid FinancialBookId { get; }
    public string Name { get; private set; }
    public DateOnly StartDate { get; }
    public DateOnly EndDate { get; }
    public FinancialPeriodStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public Guid? ClosedByUserId { get; private set; }
    public DateTimeOffset? ReopenedAt { get; private set; }
    public Guid? ReopenedByUserId { get; private set; }
    public string? ReopenReason { get; private set; }

    private FinancialPeriod(Guid id, Guid financialBookId, string name, DateOnly startDate,
        DateOnly endDate, DateTimeOffset createdAt) : base(id)
    {
        FinancialBookId = financialBookId;
        Name = name;
        StartDate = startDate;
        EndDate = endDate;
        CreatedAt = createdAt;
        Status = FinancialPeriodStatus.Open;
    }

    public static FinancialPeriod Create(Guid id, Guid financialBookId, string name,
        DateOnly startDate, DateOnly endDate, DateTimeOffset createdAt)
    {
        if (financialBookId == Guid.Empty) throw new ArgumentException("Financial book id is required.", nameof(financialBookId));
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Period name is required.", nameof(name));
        var normalized = name.Trim();
        if (normalized.Length > MaxNameLength) throw new ArgumentException($"Period name cannot exceed {MaxNameLength} characters.", nameof(name));
        if (endDate < startDate) throw new ArgumentException("Period end date cannot precede its start date.");
        return new FinancialPeriod(id, financialBookId, normalized, startDate, endDate, createdAt);
    }

    public bool Contains(DateOnly date) => date >= StartDate && date <= EndDate;
    public bool Overlaps(DateOnly startDate, DateOnly endDate) => StartDate <= endDate && startDate <= EndDate;

    public void Close(Guid actorUserId, DateTimeOffset at)
    {
        if (actorUserId == Guid.Empty) throw new ArgumentException("Actor user id is required.", nameof(actorUserId));
        if (Status != FinancialPeriodStatus.Open) throw new DomainException("Only an open financial period can be closed.");
        Status = FinancialPeriodStatus.Closed;
        ClosedAt = at;
        ClosedByUserId = actorUserId;
        ReopenedAt = null;
        ReopenedByUserId = null;
        ReopenReason = null;
    }

    public void Reopen(Guid actorUserId, DateTimeOffset at, string reason)
    {
        if (actorUserId == Guid.Empty) throw new ArgumentException("Actor user id is required.", nameof(actorUserId));
        if (Status != FinancialPeriodStatus.Closed) throw new DomainException("Only a closed financial period can be reopened.");
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A reason is required to reopen a financial period.", nameof(reason));
        var normalized = reason.Trim();
        if (normalized.Length > 500) throw new ArgumentException("Reopen reason cannot exceed 500 characters.", nameof(reason));
        if (ClosedAt is not null && at < ClosedAt) throw new DomainException("A period cannot be reopened before it was closed.");
        Status = FinancialPeriodStatus.Open;
        ReopenedAt = at;
        ReopenedByUserId = actorUserId;
        ReopenReason = normalized;
    }
}
