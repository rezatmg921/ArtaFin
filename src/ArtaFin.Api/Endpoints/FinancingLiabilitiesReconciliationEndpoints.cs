using ArtaFin.Application.Features.Reports.GetFinancingLiabilitiesReconciliation;
using MediatR;

namespace ArtaFin.Api.Endpoints;

internal static class FinancingLiabilitiesReconciliationEndpoints
{
    public static IEndpointRouteBuilder MapFinancingLiabilitiesReconciliationEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/financial-books/{financialBookId:guid}/reports/financing-liabilities-reconciliation",
                GetAsync)
            .WithName("GetFinancingLiabilitiesReconciliation")
            .WithTags("Reports")
            .RequireAuthorization("Permission:Reports.Read")
            .Produces<FinancingLiabilitiesReconciliationResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();

        return endpoints;
    }

    private static async Task<IResult> GetAsync(
        Guid financialBookId,
        DateOnly from,
        DateOnly to,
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
            new GetFinancingLiabilitiesReconciliationQuery(financialBookId, new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), new DateTimeOffset(to.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)),
            cancellationToken);
        return Results.Ok(new FinancingLiabilitiesReconciliationResponse(
            DateOnly.FromDateTime(result.From.UtcDateTime),
            DateOnly.FromDateTime(result.To.UtcDateTime),
            result.Currency,
            result.Accounts.Select(item => new FinancingLiabilityMovementResponse(
                item.AccountId,
                item.AccountCode,
                item.AccountName,
                item.Classification.ToString(),
                item.OpeningBalance,
                item.CashChanges,
                item.NonCashChanges,
                item.UnclassifiedChanges,
                item.ClosingBalance,
                item.ReconciliationDifference)).ToArray(),
            result.TotalOpeningBalance,
            result.TotalCashChanges,
            result.TotalNonCashChanges,
            result.TotalUnclassifiedChanges,
            result.TotalClosingBalance,
            result.TotalReconciliationDifference,
            result.IsComplete,
            result.Exceptions));
    }
}

internal sealed record FinancingLiabilitiesReconciliationResponse(
    DateOnly From,
    DateOnly To,
    string Currency,
    IReadOnlyList<FinancingLiabilityMovementResponse> Accounts,
    decimal TotalOpeningBalance,
    decimal TotalCashChanges,
    decimal TotalNonCashChanges,
    decimal TotalUnclassifiedChanges,
    decimal TotalClosingBalance,
    decimal TotalReconciliationDifference,
    bool IsComplete,
    IReadOnlyList<FinancingLiabilityMovementExceptionResult> Exceptions);

internal sealed record FinancingLiabilityMovementResponse(
    Guid AccountId,
    string AccountCode,
    string AccountName,
    string Classification,
    decimal OpeningBalance,
    decimal CashChanges,
    decimal NonCashChanges,
    decimal UnclassifiedChanges,
    decimal ClosingBalance,
    decimal ReconciliationDifference);
