namespace ArtaFin.Web.State;

/// <summary>
/// Circuit-scoped UI state shared by layout, navigation and feature components.
/// Keep server-authoritative financial data in API responses, not in this state container.
/// </summary>
public sealed class AppState
{
    private Guid? _selectedFinancialBookId;
    private bool _isDarkMode;

    public event Action? Changed;

    public Guid? SelectedFinancialBookId => _selectedFinancialBookId;
    public bool IsDarkMode => _isDarkMode;

    public void SelectFinancialBook(Guid? financialBookId)
    {
        if (_selectedFinancialBookId == financialBookId)
            return;

        _selectedFinancialBookId = financialBookId;
        NotifyStateChanged();
    }

    public void ToggleTheme()
    {
        _isDarkMode = !_isDarkMode;
        NotifyStateChanged();
    }

    private void NotifyStateChanged() => Changed?.Invoke();
}
