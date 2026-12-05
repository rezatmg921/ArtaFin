using ArtaFin.Web.Infrastructure;
using ArtaFin.Web.State;

namespace ArtaFin.Web.Services.Security;

/// <summary>
/// Coordinates permission retrieval and authorization queries for the current circuit.
/// </summary>
public sealed class PermissionService(
    ArtaFinApiClient apiClient,
    PermissionState state,
    ILogger<PermissionService> logger) : IPermissionService
{
    private const string LoadErrorMessage = "دریافت مجوزهای کاربر انجام نشد.";
    private readonly SemaphoreSlim _loadLock = new(1, 1);

    public event Action? Changed
    {
        add => state.Changed += value;
        remove => state.Changed -= value;
    }

    public PermissionLoadStatus Status => state.Status;
    public string? ErrorMessage => state.ErrorMessage;
    public bool IsLoaded => Status == PermissionLoadStatus.Loaded;

    public bool Has(string permissionCode) =>
        IsLoaded &&
        !string.IsNullOrWhiteSpace(permissionCode) &&
        state.Codes.Contains(permissionCode);

    public bool HasAny(IEnumerable<string> permissionCodes)
    {
        ArgumentNullException.ThrowIfNull(permissionCodes);

        return IsLoaded && permissionCodes
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Any(state.Codes.Contains);
    }

    public bool HasAll(IEnumerable<string> permissionCodes)
    {
        ArgumentNullException.ThrowIfNull(permissionCodes);

        var codes = permissionCodes
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return IsLoaded && codes.Length > 0 && codes.All(state.Codes.Contains);
    }

    public bool IsAuthorized(
        string? permission = null,
        IEnumerable<string>? anyOf = null,
        IEnumerable<string>? allOf = null)
    {
        var expressionCount =
            (permission is not null ? 1 : 0) +
            (anyOf is not null ? 1 : 0) +
            (allOf is not null ? 1 : 0);

        if (expressionCount != 1)
            return false;

        if (permission is not null)
            return Has(permission);

        if (anyOf is not null)
            return HasAny(anyOf);

        return allOf is not null && HasAll(allOf);
    }

    public async Task LoadAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        await _loadLock.WaitAsync(cancellationToken);

        try
        {
            if (!forceRefresh &&
                Status is PermissionLoadStatus.Loaded or PermissionLoadStatus.Failed)
            {
                return;
            }

            var generation = state.Generation;
            state.SetLoading(generation);

            try
            {
                var codes = await apiClient.GetAsync<IReadOnlyList<string>>(
                    "/api/auth/permissions",
                    cancellationToken);

                if (state.IsCurrent(generation))
                    state.SetLoaded(generation, codes ?? []);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                state.SetNotLoaded(generation);
                throw;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    exception,
                    "Could not load current-user permissions. Permission state is marked as failed.");

                state.SetFailed(generation, LoadErrorMessage);
            }
        }
        finally
        {
            _loadLock.Release();
        }
    }

    public void Invalidate() => state.Invalidate();
}
