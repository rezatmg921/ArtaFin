using ArtaFin.Application.Features.Reports.GetBalanceSheet;
using MediatR;

namespace ArtaFin.Api.Endpoints;

internal static class BalanceSheetEndpoints
{
    public static IEndpointRouteBuilder MapBalanceSheetEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/financial-books/{financialBookId:guid}/reports/balance-sheet",
                GetAsync)
            .WithName("GetBalanceSheet")
            .WithTags("Reports")
            .RequireAuthorization("Permission:Reports.Read")
            .Produces<BalanceSheetResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return endpoints;
    }

    private static async Task<IResult> GetAsync(
        Guid financialBookId,
        ISender sender,
        CancellationToken cancellationToken,
        DateOnly? asOf = null)
    {
        var result = await sender.Send(
            new GetBalanceSheetQuery(financialBookId, asOf.HasValue ? new DateTimeOffset(asOf.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null),
            cancellationToken);

        return Results.Ok(new BalanceSheetResponse(
            DateOnly.FromDateTime(result.AsOf.UtcDateTime),
            result.Currency,
            result.Assets.Select(ToResponse).ToArray(),
            result.Liabilities.Select(ToResponse).ToArray(),
            result.Equity.Select(ToResponse).ToArray(),
            result.UnclosedNetIncome,
            result.TotalAssets,
            result.TotalLiabilities,
            result.TotalEquity,
            result.TotalLiabilitiesAndEquity,
            result.Difference,
            result.Assets.Where(account => account.BalanceSheetClassification == ArtaFin.Domain.Finance.BalanceSheetClassification.Current).Select(ToResponse).ToArray(),
            result.Assets.Where(account => account.BalanceSheetClassification == ArtaFin.Domain.Finance.BalanceSheetClassification.NonCurrent).Select(ToResponse).ToArray(),
            result.Assets.Where(account => account.BalanceSheetClassification == ArtaFin.Domain.Finance.BalanceSheetClassification.Unclassified).Select(ToResponse).ToArray(),
            result.Liabilities.Where(account => account.BalanceSheetClassification == ArtaFin.Domain.Finance.BalanceSheetClassification.Current).Select(ToResponse).ToArray(),
            result.Liabilities.Where(account => account.BalanceSheetClassification == ArtaFin.Domain.Finance.BalanceSheetClassification.NonCurrent).Select(ToResponse).ToArray(),
            result.Liabilities.Where(account => account.BalanceSheetClassification == ArtaFin.Domain.Finance.BalanceSheetClassification.Unclassified).Select(ToResponse).ToArray(),
            result.CurrentAssets,
            result.NonCurrentAssets,
            result.UnclassifiedAssets,
            result.CurrentLiabilities,
            result.NonCurrentLiabilities,
            result.UnclassifiedLiabilities));
    }

    private static BalanceSheetAccountResponse ToResponse(
        BalanceSheetAccountResult account) =>
        new(account.AccountId, account.Code, account.Name,
            account.Type.ToString(), account.Amount, account.BalanceSheetClassification.ToString());
}

internal sealed record BalanceSheetResponse(
    DateOnly AsOf,
    string Currency,
    IReadOnlyList<BalanceSheetAccountResponse> Assets,
    IReadOnlyList<BalanceSheetAccountResponse> Liabilities,
    IReadOnlyList<BalanceSheetAccountResponse> Equity,
    decimal UnclosedNetIncome,
    decimal TotalAssets,
    decimal TotalLiabilities,
    decimal TotalEquity,
    decimal TotalLiabilitiesAndEquity,
    decimal Difference,
    IReadOnlyList<BalanceSheetAccountResponse> CurrentAssets,
    IReadOnlyList<BalanceSheetAccountResponse> NonCurrentAssets,
    IReadOnlyList<BalanceSheetAccountResponse> UnclassifiedAssets,
    IReadOnlyList<BalanceSheetAccountResponse> CurrentLiabilities,
    IReadOnlyList<BalanceSheetAccountResponse> NonCurrentLiabilities,
    IReadOnlyList<BalanceSheetAccountResponse> UnclassifiedLiabilities,
    decimal CurrentAssetsTotal,
    decimal NonCurrentAssetsTotal,
    decimal UnclassifiedAssetsTotal,
    decimal CurrentLiabilitiesTotal,
    decimal NonCurrentLiabilitiesTotal,
    decimal UnclassifiedLiabilitiesTotal);

internal sealed record BalanceSheetAccountResponse(
    Guid AccountId,
    string Code,
    string Name,
    string Type,
    decimal Amount,
    string BalanceSheetClassification);
