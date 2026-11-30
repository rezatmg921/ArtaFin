namespace ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;

public sealed record CreateFinancialBookCommand(string Name, string BaseCurrency, string TimeZoneId = "UTC");
