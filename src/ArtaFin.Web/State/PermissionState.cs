using ArtaFin.Web.Infrastructure;

namespace ArtaFin.Web.State;

/// <summary>
/// Explicit lifecycle for the UI projection of effective permissions.
/// </summary>
public enum PermissionLoadStatus
{
    NotLoaded,
    Loading,
    Loaded,
    Failed
}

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
    private long _generation;

    public event Action? Changed;

    public PermissionLoadStatus Status { get; private set; } = PermissionLoadStatus.NotLoaded;
    public bool IsLoaded => Status == PermissionLoadStatus.Loaded;
    public string? ErrorMessage { get; private set; }

    public bool Has(string permissionCode) =>
        IsLoaded && !string.IsNullOrWhiteSpace(permissionCode) && _codes.Contains(permissionCode);

    public bool HasAny(IEnumerable<string> permissionCodes)
    {
        ArgumentNullException.ThrowIfNull(permissionCodes);
        return IsLoaded && permissionCodes.Any(code =>
            !string.IsNullOrWhiteSpace(code) && _codes.Contains(code));
    }

    public bool HasAll(IEnumerable<string> permissionCodes)
    {
        ArgumentNullException.ThrowIfNull(permissionCodes);
        var codes = permissionCodes.Where(code => !string.IsNullOrWhiteSpace(code)).ToArray();
        return IsLoaded && codes.Length > 0 && codes.All(_codes.Contains);
    }

    /// <summary>
    /// Loads permissions once per circuit. Concurrent callers are serialized;
    /// a failed load remains explicitly failed until a forced retry or invalidation.
    /// </summary>
    public async Task LoadAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        await _loadLock.WaitAsync(cancellationToken);

        try
        {
            if (!forceRefresh && Status is PermissionLoadStatus.Loaded or PermissionLoadStatus.Failed)
                return;

            var generation = Interlocked.Read(ref _generation);
            Status = PermissionLoadStatus.Loading;
            ErrorMessage = null;
            NotifyStateChanged();

            try
            {
                var codes = await apiClient.GetAsync<IReadOnlyList<string>>(
                    "/api/auth/permissions",
                    cancellationToken);

                // An invalidation while the request was in flight makes its response stale.
                if (generation != Interlocked.Read(ref _generation))
                    return;

                _codes = new HashSet<string>(codes ?? [], StringComparer.Ordinal);
                Status = PermissionLoadStatus.Loaded;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                if (generation == Interlocked.Read(ref _generation))
                {
                    Status = PermissionLoadStatus.NotLoaded;
                    NotifyStateChanged();
                }

                throw;
            }
            catch (Exception exception)
            {
                if (generation != Interlocked.Read(ref _generation))
                    return;

                _codes.Clear();
                Status = PermissionLoadStatus.Failed;
                ErrorMessage = "دریافت مجوزهای کاربر انجام نشد.";
                logger.LogWarning(
                    exception,
                    "Could not load current-user permissions. Permission state is marked as failed.");
            }

            if (generation == Interlocked.Read(ref _generation))
                NotifyStateChanged();
        }
        finally
        {
            _loadLock.Release();
        }
    }

    /// <summary>
    /// Clears the UI permission projection. Call after an authentication/session change.
    /// </summary>
    public void Invalidate()
    {
        Interlocked.Increment(ref _generation);
        _codes.Clear();
        ErrorMessage = null;
        Status = PermissionLoadStatus.NotLoaded;
        NotifyStateChanged();
    }

    private void NotifyStateChanged() => Changed?.Invoke();
}
