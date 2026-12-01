namespace ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;

/// <summary>
/// Identifies the built-in general-purpose chart catalog.
/// Increment <see cref="Version"/> whenever an account template or its accounting
/// classification changes. This is an ArtaFin catalog version, not a claim of
/// certification against a statutory or professional chart of accounts.
/// </summary>
public static class StandardChartCatalogMetadata
{
    public const string Name = "ArtaFin General Chart";
    public const string Version = "artafin-general-2026.2";

    public static IReadOnlyList<StandardChartCatalogValidationIssue> Validate() =>
        StandardChartOfAccounts.ValidateCatalog();
}
