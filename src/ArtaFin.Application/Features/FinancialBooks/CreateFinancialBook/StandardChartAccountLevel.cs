namespace ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;

/// <summary>
/// Conventional account hierarchy levels used to validate the standard chart catalog.
/// The level remains catalog metadata; explicit ParentCode values drive persisted parent
/// links when newly created standard accounts have a real account parent.
/// </summary>
public enum StandardChartAccountLevel : byte
{
    Group = 1,
    Control = 2,
    Subsidiary = 3,
    Detail = 4
}
