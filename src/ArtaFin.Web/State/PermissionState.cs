using ArtaFin.Web.Infrastructure;

namespace ArtaFin.Web.State;

/// <summary>
/// Circuit-scoped projection of the current user's effective system permissions.
/// The API remains the authorization authority; this state is only for navigation and UX.
/// </summary>
public sealed class PermissionState(
    ArtaFinApiClient apiClient,
    ILogger<PermissionState> logger)
{
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private HashSet<string> _codes = new(StringComparer.Ordinal);

    public event Action? Changed;
    public bool IsLoaded { get; private set; }

    public bool Has(string permissionCode) =>
        IsLoaded && _codes.Contains(permissionCode);

    public async Task LoadAsync()
    {
        await _loadLock.WaitAsync();
        try
        {
            var codes = await apiClient.GetAsync<IReadOnlyList<string>>("/api/auth/permissions");
            _codes = new HashSet<string>(codes ?? [], StringComparer.Ordinal);
            IsLoaded = true;
        }
        catch (ArtaFinApiException exception)
        {
            _codes.Clear();
            IsLoaded = true;
            logger.LogWarning(
                "Could not load current-user permissions. API status: {StatusCode}",
                (int)exception.StatusCode);
        }
        catch (HttpRequestException exception)
        {
            _codes.Clear();
            IsLoaded = true;
            logger.LogWarning(exception, "Could not reach the API to load current-user permissions.");
        }
        finally
        {
            _loadLock.Release();
            Changed?.Invoke();
        }
    }
}
