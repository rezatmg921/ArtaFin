using ArtaFin.Application.Features.Accounts.GetAccountHierarchy;
using MediatR;

namespace ArtaFin.Api.Endpoints;

internal static class AccountHierarchyEndpoints
{
    public static IEndpointRouteBuilder MapAccountHierarchyEndpoints(
        this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/financial-books/{financialBookId:guid}/accounts/tree",
                GetTreeAsync)
            .WithName("GetAccountHierarchy")
            .WithTags("Accounts")
            .RequireAuthorization("Permission:Accounts.Read")
            .Produces<AccountHierarchyResponse>()
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound);

        return endpoints;
    }

    private static async Task<IResult> GetTreeAsync(
        Guid financialBookId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var roots = await sender.Send(
            new GetAccountHierarchyQuery(financialBookId),
            cancellationToken);

        return Results.Ok(new AccountHierarchyResponse(financialBookId, roots));
    }
}

internal sealed record AccountHierarchyResponse(
    Guid FinancialBookId,
    IReadOnlyList<AccountHierarchyNode> Roots);
