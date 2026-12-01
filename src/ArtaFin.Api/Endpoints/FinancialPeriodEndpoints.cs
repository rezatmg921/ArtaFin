using ArtaFin.Application.Features.FinancialPeriods;

namespace ArtaFin.Api.Endpoints;

internal static class FinancialPeriodEndpoints
{
    public static IEndpointRouteBuilder MapFinancialPeriodEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/financial-books/{financialBookId:guid}/financial-periods", GetAllAsync)
            .WithName("GetFinancialPeriods").WithTags("FinancialPeriods")
            .RequireAuthorization().Produces<IReadOnlyList<FinancialPeriodResult>>();

        endpoints.MapGet("/api/financial-books/{financialBookId:guid}/financial-periods/{financialPeriodId:guid}/events", GetEventsAsync)
            .WithName("GetFinancialPeriodEvents").WithTags("FinancialPeriods")
            .RequireAuthorization().Produces<IReadOnlyList<FinancialPeriodEventResult>>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        endpoints.MapPost("/api/financial-books/{financialBookId:guid}/financial-periods", CreateAsync)
            .WithName("CreateFinancialPeriod").WithTags("FinancialPeriods")
            .RequireAuthorization().Produces<FinancialPeriodResult>(StatusCodes.Status201Created)
            .ProducesValidationProblem().ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPost("/api/financial-books/{financialBookId:guid}/financial-periods/{financialPeriodId:guid}/close", CloseAsync)
            .WithName("CloseFinancialPeriod").WithTags("FinancialPeriods")
            .RequireAuthorization().Produces<FinancialPeriodResult>()
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        endpoints.MapPost("/api/financial-books/{financialBookId:guid}/financial-periods/{financialPeriodId:guid}/reopen", ReopenAsync)
            .WithName("ReopenFinancialPeriod").WithTags("FinancialPeriods")
            .RequireAuthorization().Produces<FinancialPeriodResult>()
            .ProducesValidationProblem().ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return endpoints;
    }

    private static async Task<IResult> GetAllAsync(Guid financialBookId, FinancialPeriodService service, CancellationToken cancellationToken) =>
        Results.Ok(await service.GetAllAsync(financialBookId, cancellationToken));

    private static async Task<IResult> GetEventsAsync(Guid financialBookId, Guid financialPeriodId, FinancialPeriodService service, CancellationToken cancellationToken) =>
        Results.Ok(await service.GetEventsAsync(financialBookId, financialPeriodId, cancellationToken));

    private static async Task<IResult> CreateAsync(Guid financialBookId, CreateFinancialPeriodRequest request,
        FinancialPeriodService service, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Name)) errors["name"] = ["Period name is required."];
        else if (request.Name.Trim().Length > 100) errors["name"] = ["Period name cannot exceed 100 characters."];
        if (request.EndDate < request.StartDate) errors["endDate"] = ["End date cannot precede start date."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        var result = await service.CreateAsync(financialBookId, request.Name!, request.StartDate, request.EndDate, cancellationToken);
        return Results.Created($"/api/financial-books/{financialBookId}/financial-periods/{result.Id}", result);
    }

    private static async Task<IResult> CloseAsync(Guid financialBookId, Guid financialPeriodId,
        FinancialPeriodService service, CancellationToken cancellationToken) =>
        Results.Ok(await service.CloseAsync(financialBookId, financialPeriodId, cancellationToken));

    private static async Task<IResult> ReopenAsync(Guid financialBookId, Guid financialPeriodId,
        ReopenFinancialPeriodRequest request, FinancialPeriodService service, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["reason"] = [string.IsNullOrWhiteSpace(request.Reason) ? "A reason is required." : "Reason cannot exceed 500 characters."]
            });
        return Results.Ok(await service.ReopenAsync(financialBookId, financialPeriodId, request.Reason, cancellationToken));
    }
}

internal sealed record CreateFinancialPeriodRequest(string? Name, DateOnly StartDate, DateOnly EndDate);
internal sealed record ReopenFinancialPeriodRequest(string? Reason);
