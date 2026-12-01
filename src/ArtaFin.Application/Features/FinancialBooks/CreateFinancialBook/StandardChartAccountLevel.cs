namespace ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;

/// <summary>
/// Conventional account hierarchy levels used by the standard chart catalog.
/// These are catalog metadata only; they do not change persisted ledger accounts.
/// </summary>
public enum StandardChartAccountLevel : byte
{
    Group = 1,
    Control = 2,
    Subsidiary = 3,
    Detail = 4
}
