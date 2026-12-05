namespace ArtaFin.Web.State;

/// <summary>
/// Circuit-scoped UI state shared by layout, navigation and feature components.
/// Keep server-authoritative financial data in API responses, not in this state container.
/// </summary>
public sealed class AppState
{
    private Guid? _selectedFinancialBookId;
    private bool _isDarkMode;
    private long _financialBookRevision;

    /// <summary>Raised for presentation-only state changes such as theme changes.</summary>
    public event Action? Changed;

    /// <summary>Raised only when the selected financial book actually changes.</summary>
    public event Action<Guid?, Guid?>? FinancialBookChanged;

    public Guid? SelectedFinancialBookId => _selectedFinancialBookId;
    public bool IsDarkMode => _isDarkMode;

    /// <summary>
    /// Monotonically increasing version for consumers that need to detect book-context changes.
    /// </summary>
    public long FinancialBookRevision => _financialBookRevision;

    public void SelectFinancialBook(Guid? financialBookId)
    {
        if (_selectedFinancialBookId == financialBookId)
            return;

        var previousBookId = _selectedFinancialBookId;
        _selectedFinancialBookId = financialBookId;
        _financialBookRevision++;

        FinancialBookChanged?.Invoke(previousBookId, financialBookId);
        NotifyStateChanged();
    }

    public void ToggleTheme()
    {
        _isDarkMode = !_isDarkMode;
        NotifyStateChanged();
    }

    private void NotifyStateChanged() => Changed?.Invoke();
}
