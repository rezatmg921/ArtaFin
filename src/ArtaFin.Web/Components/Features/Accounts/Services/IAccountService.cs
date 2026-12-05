using ArtaFin.Web.Components.Features.Accounts.Models;

namespace ArtaFin.Web.Components.Features.Accounts.Services;

/// <summary>
/// UI-facing operations for the accounts feature.
/// Keeps API routes and transport details out of Razor components.
/// </summary>
public interface IAccountService
{
    Task<AccountListResponse> ListAsync(
        Guid financialBookId,
        string? search = null,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default);
}
