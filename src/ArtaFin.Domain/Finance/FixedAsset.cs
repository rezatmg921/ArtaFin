using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

public enum FixedAssetStatus : byte
{
    Draft = 1,
    Active = 2,
    FullyDepreciated = 3,
    Disposed = 4
}

/// <summary>
/// Operational fixed-asset facts. Accounting carrying amounts are derived from
/// linked posted journal entries and are deliberately not stored on this aggregate.
/// </summary>
public sealed class FixedAsset : AggregateRoot
{
    public const int MaxAssetNumberLength = 100;
    public const int MaxNameLength = 200;
    public const int MaxDescriptionLength = 500;
    public const int MaxMetadataLength = 200;

    public Guid FinancialBookId { get; private set; }
    public string AssetNumber { get; private set; }
    public string Name { get; private set; }
    public string? Description { get; private set; }
    public string? Location { get; private set; }
    public string? Custodian { get; private set; }
    public string AssetClass { get; private set; }
    public DateOnly AcquisitionDate { get; private set; }
    public DateOnly InServiceDate { get; private set; }
    public decimal AcquisitionCost { get; private set; }
    public decimal ResidualValue { get; private set; }
    public int UsefulLifeMonths { get; private set; }
    public string Currency { get; private set; }
    public Guid CostAccountId { get; private set; }
    public Guid AccumulatedDepreciationAccountId { get; private set; }
    public Guid DepreciationExpenseAccountId { get; private set; }
    public Guid? AccumulatedImpairmentAccountId { get; private set; }
    public Guid? ImpairmentExpenseAccountId { get; private set; }
    public Guid? DisposalGainLossAccountId { get; private set; }
    public FixedAssetStatus Status { get; private set; }
    public Guid? CapitalizationJournalEntryId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CapitalizedAt { get; private set; }

    private FixedAsset(
        Guid id, Guid financialBookId, string assetNumber, string name, string? description,
        string? location, string? custodian, string assetClass, DateOnly acquisitionDate,
        DateOnly inServiceDate, decimal acquisitionCost, decimal residualValue,
        int usefulLifeMonths, string currency, Guid costAccountId,
        Guid accumulatedDepreciationAccountId, Guid depreciationExpenseAccountId,
        Guid? accumulatedImpairmentAccountId, Guid? impairmentExpenseAccountId,
        Guid? disposalGainLossAccountId, DateTimeOffset createdAt) : base(id)
    {
        FinancialBookId = financialBookId;
        AssetNumber = assetNumber;
        Name = name;
        Description = description;
        Location = location;
        Custodian = custodian;
        AssetClass = assetClass;
        AcquisitionDate = acquisitionDate;
        InServiceDate = inServiceDate;
        AcquisitionCost = acquisitionCost;
        ResidualValue = residualValue;
        UsefulLifeMonths = usefulLifeMonths;
        Currency = currency;
        CostAccountId = costAccountId;
        AccumulatedDepreciationAccountId = accumulatedDepreciationAccountId;
        DepreciationExpenseAccountId = depreciationExpenseAccountId;
        AccumulatedImpairmentAccountId = accumulatedImpairmentAccountId;
        ImpairmentExpenseAccountId = impairmentExpenseAccountId;
        DisposalGainLossAccountId = disposalGainLossAccountId;
        CreatedAt = createdAt;
        Status = FixedAssetStatus.Draft;
    }

    public static FixedAsset Create(
        Guid id, Guid financialBookId, string assetNumber, string name, string assetClass,
        DateOnly acquisitionDate, DateOnly inServiceDate, decimal acquisitionCost,
        decimal residualValue, int usefulLifeMonths, string currency,
        Guid costAccountId, Guid accumulatedDepreciationAccountId,
        Guid depreciationExpenseAccountId, DateTimeOffset createdAt,
        string? description = null, string? location = null, string? custodian = null,
        Guid? disposalGainLossAccountId = null,
        Guid? accumulatedImpairmentAccountId = null, Guid? impairmentExpenseAccountId = null)
    {
        if (id == Guid.Empty) throw new ArgumentException("Asset id cannot be empty.", nameof(id));
        if (financialBookId == Guid.Empty) throw new ArgumentException("Financial book id cannot be empty.", nameof(financialBookId));
        var normalizedNumber = Required(assetNumber, MaxAssetNumberLength, nameof(assetNumber));
        var normalizedName = Required(name, MaxNameLength, nameof(name));
        var normalizedClass = Required(assetClass, MaxNameLength, nameof(assetClass));
        var normalizedDescription = Optional(description, MaxDescriptionLength, nameof(description));
        var normalizedLocation = Optional(location, MaxMetadataLength, nameof(location));
        var normalizedCustodian = Optional(custodian, MaxMetadataLength, nameof(custodian));

        if (acquisitionDate == default || inServiceDate == default || inServiceDate < acquisitionDate)
            throw new ArgumentException("In-service date must be on or after the acquisition date.", nameof(inServiceDate));
        if (acquisitionCost <= 0m || acquisitionCost > 9999999999999999.99m)
            throw new ArgumentOutOfRangeException(nameof(acquisitionCost), "Acquisition cost must be positive and fit decimal(18,2).");
        if (residualValue < 0m || residualValue > acquisitionCost)
            throw new ArgumentOutOfRangeException(nameof(residualValue), "Residual value must be between zero and acquisition cost.");
        if (usefulLifeMonths <= 0 || usefulLifeMonths > 12000)
            throw new ArgumentOutOfRangeException(nameof(usefulLifeMonths), "Useful life must be between 1 and 12000 months.");
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3 || currency.Trim().Any(c => !char.IsAsciiLetter(c)))
            throw new ArgumentException("Currency must be a three-letter ISO code.", nameof(currency));

        if (costAccountId == Guid.Empty || accumulatedDepreciationAccountId == Guid.Empty ||
            depreciationExpenseAccountId == Guid.Empty)
            throw new ArgumentException("Cost, accumulated-depreciation, and depreciation-expense accounts are required.");
        if (accumulatedImpairmentAccountId == Guid.Empty || impairmentExpenseAccountId == Guid.Empty)
            throw new ArgumentException("Impairment account ids cannot be empty when supplied.");
        if (accumulatedImpairmentAccountId.HasValue != impairmentExpenseAccountId.HasValue)
            throw new ArgumentException("Accumulated-impairment and impairment-expense accounts must be configured together.");
        var accountIds = new[] { costAccountId, accumulatedDepreciationAccountId, depreciationExpenseAccountId, accumulatedImpairmentAccountId, impairmentExpenseAccountId, disposalGainLossAccountId };
        if (accountIds.Where(x => x.HasValue).Select(x => x!.Value).Distinct().Count() != accountIds.Count(x => x.HasValue))
            throw new ArgumentException("Fixed-asset accounting accounts must be different.");

        return new FixedAsset(id, financialBookId, normalizedNumber, normalizedName,
            normalizedDescription, normalizedLocation, normalizedCustodian, normalizedClass,
            acquisitionDate, inServiceDate, acquisitionCost, residualValue, usefulLifeMonths,
            currency.Trim().ToUpperInvariant(), costAccountId, accumulatedDepreciationAccountId,
            depreciationExpenseAccountId, accumulatedImpairmentAccountId, impairmentExpenseAccountId,
            disposalGainLossAccountId, createdAt);
    }


    public void ConfigureImpairmentAccounts(Guid accumulatedImpairmentAccountId, Guid impairmentExpenseAccountId)
    {
        if (Status == FixedAssetStatus.Disposed)
            throw new DomainException("Impairment accounts cannot be configured for a disposed fixed asset.");
        if (accumulatedImpairmentAccountId == Guid.Empty || impairmentExpenseAccountId == Guid.Empty)
            throw new ArgumentException("Both impairment account ids are required.");
        var accountIds = new[]
        {
            CostAccountId, AccumulatedDepreciationAccountId, DepreciationExpenseAccountId,
            accumulatedImpairmentAccountId, impairmentExpenseAccountId, DisposalGainLossAccountId
        };
        if (accountIds.Where(x => x.HasValue).Select(x => x!.Value).Distinct().Count() != accountIds.Count(x => x.HasValue))
            throw new ArgumentException("Fixed-asset accounting accounts must be different.");

        AccumulatedImpairmentAccountId = accumulatedImpairmentAccountId;
        ImpairmentExpenseAccountId = impairmentExpenseAccountId;
    }

    public void UpdateDraftMetadata(string name, string assetClass, string? description, string? location, string? custodian)
    {
        if (Status != FixedAssetStatus.Draft)
            throw new DomainException("Only a draft fixed asset can be edited.");
        Name = Required(name, MaxNameLength, nameof(name));
        AssetClass = Required(assetClass, MaxNameLength, nameof(assetClass));
        Description = Optional(description, MaxDescriptionLength, nameof(description));
        Location = Optional(location, MaxMetadataLength, nameof(location));
        Custodian = Optional(custodian, MaxMetadataLength, nameof(custodian));
    }

    public void Capitalize(Guid journalEntryId, DateTimeOffset capitalizedAt)
    {
        if (Status != FixedAssetStatus.Draft)
            throw new DomainException("Only a draft fixed asset can be capitalized.");
        if (journalEntryId == Guid.Empty)
            throw new ArgumentException("Capitalization journal entry id is required.", nameof(journalEntryId));
        if (capitalizedAt < CreatedAt)
            throw new DomainException("Capitalization cannot precede asset creation.");
        Status = FixedAssetStatus.Active;
        CapitalizationJournalEntryId = journalEntryId;
        CapitalizedAt = capitalizedAt;
    }

    public void MarkFullyDepreciated()
    {
        if (Status != FixedAssetStatus.Active)
            throw new DomainException("Only an active fixed asset can become fully depreciated.");
        Status = FixedAssetStatus.FullyDepreciated;
    }

    public void MarkDisposed()
    {
        if (Status is not (FixedAssetStatus.Active or FixedAssetStatus.FullyDepreciated))
            throw new DomainException("Only a capitalized asset can be disposed.");
        Status = FixedAssetStatus.Disposed;
    }

    private static string Required(string? value, int maxLength, string parameter)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("A value is required.", parameter);
        var normalized = value.Trim();
        if (normalized.Length > maxLength) throw new ArgumentException($"Value cannot exceed {maxLength} characters.", parameter);
        return normalized;
    }

    private static string? Optional(string? value, int maxLength, string parameter)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        if (normalized.Length > maxLength) throw new ArgumentException($"Value cannot exceed {maxLength} characters.", parameter);
        return normalized;
    }
}
