namespace ArtaFin.Application.Features.Accounts.DeleteAccount;

/// <summary>
/// The account is a parent in the chart of accounts and cannot be deleted while children reference it.
/// </summary>
public sealed class AccountHasChildAccountsException()
    : Exception("The account has child accounts. Reassign or detach them before deleting this account.");
