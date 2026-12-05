namespace ArtaFin.Web.State;

/// <summary>Lifecycle of the circuit-local projection of effective permissions.</summary>
public enum PermissionLoadStatus
{
    NotLoaded,
    Loading,
    Loaded,
    Failed
}

/// <summary>
/// Stores only the current circuit's permission snapshot and lifecycle.
/// Fetching and permission evaluation belong to IPermissionService.
/// </summary>
public sealed class PermissionState
{
    private HashSet<string> _codes = new(StringComparer.Ordinal);
    private long _generation;

    public event Action? Changed;

    public PermissionLoadStatus Status { get; private set; } = PermissionLoadStatus.NotLoaded;
    public string? ErrorMessage { get; private set; }

    internal long Generation => Interlocked.Read(ref _generation);

    internal bool Contains(string code) => _codes.Contains(code);

    internal bool ContainsAny(IEnumerable<string> codes) => codes.Any(_codes.Contains);

    internal bool ContainsAll(IReadOnlyCollection<string> codes) =>
        codes.Count > 0 && codes.All(_codes.Contains);

    internal bool IsCurrent(long generation) => generation == Generation;

    internal void SetLoading(long generation)
    {
        if (!IsCurrent(generation))
            return;

        Status = PermissionLoadStatus.Loading;
        ErrorMessage = null;
        NotifyChanged();
    }

    internal void SetLoaded(long generation, IEnumerable<string> codes)
    {
        if (!IsCurrent(generation))
            return;

        _codes = new HashSet<string>(
            codes.Where(code => !string.IsNullOrWhiteSpace(code)),
            StringComparer.Ordinal);
        Status = PermissionLoadStatus.Loaded;
        ErrorMessage = null;
        NotifyChanged();
    }

    internal void SetFailed(long generation, string errorMessage)
    {
        if (!IsCurrent(generation))
            return;

        _codes.Clear();
        Status = PermissionLoadStatus.Failed;
        ErrorMessage = errorMessage;
        NotifyChanged();
    }

    internal void SetNotLoaded(long generation)
    {
        if (!IsCurrent(generation))
            return;

        _codes.Clear();
        Status = PermissionLoadStatus.NotLoaded;
        ErrorMessage = null;
        NotifyChanged();
    }

    internal void Invalidate()
    {
        Interlocked.Increment(ref _generation);
        _codes.Clear();
        Status = PermissionLoadStatus.NotLoaded;
        ErrorMessage = null;
        NotifyChanged();
    }

    private void NotifyChanged() => Changed?.Invoke();
}
