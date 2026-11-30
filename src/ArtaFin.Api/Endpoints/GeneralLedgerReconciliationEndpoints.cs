using ArtaFin.Application.Features.Reports.GetGeneralLedgerReconciliation;
using MediatR;

namespace ArtaFin.Api.Endpoints;

internal static class GeneralLedgerReconciliationEndpoints
{
    public static IEndpointRouteBuilder MapGeneralLedgerReconciliationEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/financial-books/{financialBookId:guid}/reports/general-ledger-reconciliation",
                GetAsync)
            .WithName("GetGeneralLedgerReconciliation")
            .WithTags("Reports")
            .RequireAuthorization("Permission:Reports.Read")
            .Produces<GeneralLedgerReconciliationResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();

        return endpoints;
    }

    private static async Task<IResult> GetAsync(
        Guid financialBookId,
        DateTimeOffset from,
        DateTimeOffset to,
        ISender sender,
        CancellationToken cancellationToken)
    {
        if (from >= to)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["to"] = ["To must be later than From. The period includes From and excludes To."]
            });
        }

        var result = await sender.Send(
            new GetGeneralLedgerReconciliationQuery(financialBookId, from, to),
            cancellationToken);

        return Results.Ok(new GeneralLedgerReconciliationResponse(
            result.From,
            result.To,
            result.TrialBalanceAsOf,
            result.Currency,
            result.EquityAccounts.Select(item => new GeneralLedgerReconciliationAccountResponse(
                item.AccountId,
                item.AccountCode,
                item.AccountName,
                item.ExpectedBalance,
                item.LedgerBalance,
                item.Difference,
                item.IsReconciled)).ToArray(),
            result.ExpectedEquity,
            result.LedgerEquity,
            result.EquityDifference,
            result.ExpectedUnclosedNetIncome,
            result.LedgerUnclosedNetIncome,
            result.UnclosedNetIncomeDifference,
            result.ExpectedTotalEquity,
            result.LedgerTotalEquity,
            result.TotalEquityDifference,
            result.IsReconciled));
    }
}

internal sealed record GeneralLedgerReconciliationResponse(
    DateTimeOffset From,
    DateTimeOffset To,
    DateTimeOffset TrialBalanceAsOf,
    string Currency,
    IReadOnlyList<GeneralLedgerReconciliationAccountResponse> EquityAccounts,
    decimal ExpectedEquity,
    decimal LedgerEquity,
    decimal EquityDifference,
    decimal ExpectedUnclosedNetIncome,
    decimal LedgerUnclosedNetIncome,
    decimal UnclosedNetIncomeDifference,
    decimal ExpectedTotalEquity,
    decimal LedgerTotalEquity,
    decimal TotalEquityDifference,
    bool IsReconciled);

internal sealed record GeneralLedgerReconciliationAccountResponse(
    Guid AccountId,
    string AccountCode,
    string AccountName,
    decimal ExpectedBalance,
    decimal LedgerBalance,
    decimal Difference,
    bool IsReconciled);
