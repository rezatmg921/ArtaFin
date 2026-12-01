using MediatR;

namespace ArtaFin.Application.Features.Accounts.GetAccountHierarchy;

public sealed record GetAccountHierarchyQuery(Guid FinancialBookId)
    : IRequest<IReadOnlyList<AccountHierarchyNode>>;

public sealed record AccountHierarchyNode(
    Guid Id,
    Guid? ParentAccountId,
    string Code,
    string Name,
    string Type,
    string Status,
    int Level,
    IReadOnlyList<AccountHierarchyNode> Children);
