using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

public enum FixedAssetEventType : byte
{
    Capitalized = 1,
    DepreciationPosted = 2,
    ImpairmentPosted = 3,
    RevaluationPosted = 4,
    Disposed = 5,
    CorrectionPosted = 6,
    ImpairmentReversed = 7
}

/// <summary>
/// Immutable audit evidence linking a fixed-asset lifecycle action to its posted journal entry.
/// </summary>
public sealed class FixedAssetEvent : Entity
{
    public Guid FinancialBookId { get; private set; }
    public Guid FixedAssetId { get; private set; }
    public FixedAssetEventType EventType { get; private set; }
    public DateOnly AccountingDate { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; }
    public Guid JournalEntryId { get; private set; }
    public Guid PerformedByUserId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public Guid? CorrectsEventId { get; private set; }

    private FixedAssetEvent(Guid id, Guid financialBookId, Guid fixedAssetId,
        FixedAssetEventType eventType, DateOnly accountingDate, decimal amount,
        string currency, Guid journalEntryId, Guid performedByUserId,
        DateTimeOffset occurredAt, Guid? correctsEventId) : base(id)
    {
        FinancialBookId = financialBookId;
        FixedAssetId = fixedAssetId;
        EventType = eventType;
        AccountingDate = accountingDate;
        Amount = amount;
        Currency = currency;
        JournalEntryId = journalEntryId;
        PerformedByUserId = performedByUserId;
        OccurredAt = occurredAt;
        CorrectsEventId = correctsEventId;
    }

    public static FixedAssetEvent Create(Guid id, FixedAsset asset, FixedAssetEventType eventType,
        DateOnly accountingDate, decimal amount, Guid journalEntryId, Guid performedByUserId,
        DateTimeOffset occurredAt, Guid? correctsEventId = null)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (id == Guid.Empty || journalEntryId == Guid.Empty || performedByUserId == Guid.Empty)
            throw new ArgumentException("Event, journal entry, and user ids are required.");
        if (!Enum.IsDefined(eventType)) throw new ArgumentOutOfRangeException(nameof(eventType));
        if (accountingDate == default || amount <= 0m || amount > 9999999999999999.99m)
            throw new ArgumentOutOfRangeException(nameof(amount), "Accounting date and positive amount are required.");
        if (correctsEventId == id)
            throw new DomainException("A fixed-asset event cannot correct itself.");
        return new FixedAssetEvent(id, asset.FinancialBookId, asset.Id, eventType,
            accountingDate, amount, asset.Currency, journalEntryId, performedByUserId,
            occurredAt, correctsEventId);
    }
}
