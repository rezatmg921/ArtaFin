using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

/// <summary>A personal or shared ledger boundary with an explicit owner.</summary>
public sealed class FinancialBook : AggregateRoot
{
    public const int MaxNameLength = 200;
    public const int MaxTimeZoneIdLength = 100;

    public Guid OwnerId { get; }
    public string Name { get; }
    public Currency BaseCurrency { get; }
    public DateTimeOffset CreatedAt { get; }
    public string TimeZoneId { get; }

    private FinancialBook(Guid id, Guid ownerId, string name, Currency baseCurrency,
        DateTimeOffset createdAt, string timeZoneId) : base(id)
    {
        OwnerId = ownerId;
        Name = name;
        BaseCurrency = baseCurrency;
        CreatedAt = createdAt;
        TimeZoneId = timeZoneId;
    }

    public static FinancialBook Create(Guid id, Guid ownerId, string name,
        string baseCurrency, DateTimeOffset createdAt, string timeZoneId = "UTC")
    {
        if (ownerId == Guid.Empty)
            throw new ArgumentException("Owner id cannot be empty.", nameof(ownerId));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Financial book name is required.", nameof(name));

        var normalizedName = name.Trim();
        if (normalizedName.Length > MaxNameLength)
            throw new ArgumentException($"Financial book name cannot exceed {MaxNameLength} characters.", nameof(name));

        var currency = Currency.FromCode(baseCurrency);
        if (string.IsNullOrWhiteSpace(timeZoneId))
            throw new ArgumentException("Time zone id is required.", nameof(timeZoneId));
        var normalizedTimeZoneId = timeZoneId.Trim();
        if (normalizedTimeZoneId.Length > MaxTimeZoneIdLength)
            throw new ArgumentException($"Time zone id cannot exceed {MaxTimeZoneIdLength} characters.", nameof(timeZoneId));
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(normalizedTimeZoneId); }
        catch (TimeZoneNotFoundException exception) { throw new ArgumentException("Time zone id is not recognized.", nameof(timeZoneId), exception); }
        catch (InvalidTimeZoneException exception) { throw new ArgumentException("Time zone id is invalid.", nameof(timeZoneId), exception); }
        return new FinancialBook(id, ownerId, normalizedName, currency, createdAt, normalizedTimeZoneId);
    }

    public DateOnly GetAccountingDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId)).DateTime);

    public bool IsOwnedBy(Guid userId) => userId != Guid.Empty && OwnerId == userId;
}
