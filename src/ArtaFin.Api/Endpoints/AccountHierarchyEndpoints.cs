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
            .WithSummary("Get the account hierarchy for a financial book")
            .WithDescription(
                "Returns the explicitly persisted parent-child account tree. " +
                "Accounts are not grouped by code prefixes. Roots and siblings are sorted by account code.")
            .RequireAuthorization("Permission:Accounts.Read")
            .Produces<AccountHierarchyResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status500InternalServerError);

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

/// <summary>
/// The hierarchy response for one financial book. <see cref="Roots"/> contains
/// the top-level accounts; it is an empty array when the book has no accounts.
/// </summary>
internal sealed record AccountHierarchyResponse(
    Guid FinancialBookId,
    IReadOnlyList<AccountHierarchyNode> Roots);
