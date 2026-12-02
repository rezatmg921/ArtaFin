using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

/// <summary>
/// Immutable evidence that one asset depreciation period was posted to the general ledger.
/// A unique book/asset/period key makes posting retries idempotent.
/// </summary>
public sealed class FixedAssetDepreciationRun : Entity
{
    public Guid FinancialBookId { get; private set; }
    public Guid FixedAssetId { get; private set; }
    public DateOnly PeriodStart { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; }
    public Guid PolicyId { get; private set; }
    public int PolicyVersion { get; private set; }
    public DateOnly AccountingDate { get; private set; }
    public Guid JournalEntryId { get; private set; }
    public Guid PerformedByUserId { get; private set; }
    public DateTimeOffset PostedAt { get; private set; }

    private FixedAssetDepreciationRun(
        Guid id, Guid financialBookId, Guid fixedAssetId, DateOnly periodStart,
        decimal amount, string currency, Guid policyId, int policyVersion,
        DateOnly accountingDate, Guid journalEntryId, Guid performedByUserId,
        DateTimeOffset postedAt) : base(id)
    {
        FinancialBookId = financialBookId;
        FixedAssetId = fixedAssetId;
        PeriodStart = periodStart;
        Amount = amount;
        Currency = currency;
        PolicyId = policyId;
        PolicyVersion = policyVersion;
        AccountingDate = accountingDate;
        JournalEntryId = journalEntryId;
        PerformedByUserId = performedByUserId;
        PostedAt = postedAt;
    }

    public static FixedAssetDepreciationRun Create(
        Guid id, FixedAsset asset, FixedAssetDepreciationPeriod period,
        DateOnly accountingDate, Guid journalEntryId, Guid performedByUserId,
        DateTimeOffset postedAt)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(period);
        if (id == Guid.Empty || journalEntryId == Guid.Empty || performedByUserId == Guid.Empty)
            throw new ArgumentException("Run, journal entry, and user ids are required.");
        if (period.Period.Day != 1 || accountingDate == default)
            throw new ArgumentException("A first-of-month depreciation period and accounting date are required.");
        if (period.DepreciationAmount.Amount <= 0m)
            throw new ArgumentOutOfRangeException(nameof(period), "Depreciation amount must be positive.");
        if (period.PolicyId == Guid.Empty || period.PolicyVersion < 1)
            throw new ArgumentException("A valid depreciation policy reference is required.", nameof(period));
        if (!StringComparer.Ordinal.Equals(period.DepreciationAmount.Currency.Code, asset.Currency))
            throw new DomainException("Depreciation amount currency does not match the fixed asset.");

        return new FixedAssetDepreciationRun(
            id, asset.FinancialBookId, asset.Id, period.Period,
            period.DepreciationAmount.Amount, asset.Currency, period.PolicyId,
            period.PolicyVersion, accountingDate, journalEntryId, performedByUserId, postedAt);
    }
}
