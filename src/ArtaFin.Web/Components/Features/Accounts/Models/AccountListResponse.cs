namespace ArtaFin.Web.Components.Features.Accounts.Models;

public sealed record AccountListResponse(
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<AccountItem> Items);

public sealed record AccountItem(
    Guid Id,
    string Code,
    string Name,
    string Type,
    string NormalBalance,
    string BalancePolicy,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DeactivatedAt);
