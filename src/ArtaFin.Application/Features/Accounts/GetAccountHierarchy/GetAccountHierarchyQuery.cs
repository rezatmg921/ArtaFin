using MediatR;

namespace ArtaFin.Application.Features.Accounts.GetAccountHierarchy;

/// <summary>
/// Requests the explicit parent-child hierarchy for a financial book.
/// </summary>
public sealed record GetAccountHierarchyQuery(Guid FinancialBookId)
    : IRequest<IReadOnlyList<AccountHierarchyNode>>;

/// <summary>
/// One account in the nested hierarchy. <see cref="Level"/> is zero-based,
/// and <see cref="Children"/> contains the direct child accounts only.
/// </summary>
/// <param name="Id">Unique account identifier.</param>
/// <param name="ParentAccountId">Identifier of the direct parent, or null for a root.</param>
/// <param name="Code">Account code.</param>
/// <param name="Name">Account name.</param>
/// <param name="Type">Account type name.</param>
/// <param name="Status">Account status name.</param>
/// <param name="Level">Zero-based depth from the root.</param>
/// <param name="Children">Direct child accounts, ordered by code.</param>
public sealed record AccountHierarchyNode(
    Guid Id,
    Guid? ParentAccountId,
    string Code,
    string Name,
    string Type,
    string Status,
    int Level,
    IReadOnlyList<AccountHierarchyNode> Children);
