using ArtaFin.Web.State;
namespace ArtaFin.Web.Services.Security;
public interface IPermissionService
{
    event Action? Changed;
    PermissionLoadStatus Status { get; }
    string? ErrorMessage { get; }
    bool IsLoaded { get; }
    bool Has(string permissionCode);
    bool HasAny(IEnumerable<string> permissionCodes);
    bool HasAll(IEnumerable<string> permissionCodes);
    bool IsAuthorized(string? permission = null, IEnumerable<string>? anyOf = null, IEnumerable<string>? allOf = null);
    Task LoadAsync(bool forceRefresh = false, CancellationToken cancellationToken = default);
    void Invalidate();
}