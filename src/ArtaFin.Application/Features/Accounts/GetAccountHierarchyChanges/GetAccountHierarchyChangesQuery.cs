using MediatR;

namespace ArtaFin.Application.Features.Accounts.GetAccountHierarchyChanges;

public sealed record GetAccountHierarchyChangesQuery(
    Guid FinancialBookId,
    Guid AccountId) : IRequest<IReadOnlyList<AccountHierarchyChangeResponse>?>;

public sealed record AccountHierarchyChangeResponse(
    Guid Id,
    Guid AccountId,
    Guid? PreviousParentAccountId,
    Guid? NewParentAccountId,
    Guid PerformedByUserId,
    DateTimeOffset OccurredAt,
    string Reason);
