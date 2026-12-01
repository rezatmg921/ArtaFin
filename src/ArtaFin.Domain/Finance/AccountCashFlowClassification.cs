using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

/// <summary>
/// Immutable, effective-dated cash-flow classification for an account.
/// A row applies from EffectiveFrom until the next classification row.
/// </summary>
public sealed class AccountCashFlowClassification
{
    private AccountCashFlowClassification() { }

    public Guid FinancialBookId { get; private set; }
    public Guid AccountId { get; private set; }
    public DateOnly EffectiveFrom { get; private set; }
    public CashFlowAccountType CashFlowAccountType { get; private set; }
    public int? CashEquivalentMaturityDays { get; private set; }
    public bool? CashEquivalentRiskInsignificant { get; private set; }

    public static AccountCashFlowClassification Create(
        Account account,
        DateOnly effectiveFrom,
        CashFlowAccountType accountType,
        int? cashEquivalentMaturityDays = null,
        bool? cashEquivalentRiskInsignificant = null)
    {
        ArgumentNullException.ThrowIfNull(account);
        CashFlowAccountClassificationRules.Validate(
            account.Type, accountType, cashEquivalentMaturityDays, cashEquivalentRiskInsignificant);

        return new AccountCashFlowClassification
        {
            FinancialBookId = account.FinancialBookId,
            AccountId = account.Id,
            EffectiveFrom = effectiveFrom,
            CashFlowAccountType = accountType,
            CashEquivalentMaturityDays = cashEquivalentMaturityDays,
            CashEquivalentRiskInsignificant = cashEquivalentRiskInsignificant
        };
    }

    public static AccountCashFlowClassification CreateBaseline(Account account) =>
        Create(account, DateOnly.MinValue, account.CashFlowAccountType,
            account.CashEquivalentMaturityDays, account.CashEquivalentRiskInsignificant);
}

internal static class CashFlowAccountClassificationRules
{
    public static void Validate(
        AccountType accountLedgerType,
        CashFlowAccountType accountType,
        int? cashEquivalentMaturityDays,
        bool? cashEquivalentRiskInsignificant)
    {
        if (!Enum.IsDefined(accountType))
            throw new ArgumentOutOfRangeException(nameof(accountType));
        if (accountType != CashFlowAccountType.None && accountLedgerType != AccountType.Asset)
            throw new DomainException("Only asset accounts can be classified as cash or cash equivalents.");
        if (accountType == CashFlowAccountType.Cash)
        {
            if (cashEquivalentMaturityDays.HasValue || cashEquivalentRiskInsignificant.HasValue)
                throw new DomainException("Cash accounts must not contain cash-equivalent assessment fields.");
        }
        else if (accountType == CashFlowAccountType.CashEquivalent)
        {
            if (!cashEquivalentMaturityDays.HasValue || cashEquivalentMaturityDays.Value is < 0 or > 90)
                throw new DomainException("Cash equivalents must have an acquisition maturity between 0 and 90 days.");
            if (cashEquivalentRiskInsignificant != true)
                throw new DomainException("Cash equivalents require confirmation that the risk of changes in value is insignificant.");
        }
        else if (cashEquivalentMaturityDays.HasValue || cashEquivalentRiskInsignificant.HasValue)
        {
            throw new DomainException("Accounts not classified as cash equivalents must not contain cash-equivalent assessment fields.");
        }
    }
}
