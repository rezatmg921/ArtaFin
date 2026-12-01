namespace ArtaFin.Application.Features.Accounts.ChangeAccountParent;

/// <summary>
/// A posted journal line exists for the account, so changing its hierarchy is prohibited.
/// </summary>
public sealed class AccountHierarchyChangeNotAllowedException()
    : Exception("An account with posted journal entries cannot be moved in the account hierarchy.");
