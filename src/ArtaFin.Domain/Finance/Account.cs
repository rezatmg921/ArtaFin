using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

public enum AccountType
{
    Asset = 1,
    Liability = 2,
    Equity = 3,
    Income = 4,
    Expense = 5
}

public enum AccountNormalBalance
{
    Debit = 1,
    Credit = 2
}

public enum AccountStatus
{
    Active = 1,
    Inactive = 2
}

/// <summary>
/// Operational policy controlling whether posting may make this account's
/// normal-balance amount negative. It is independent of accounting type.
/// </summary>
public enum AccountBalancePolicy
{
    PreventNegative = 1,
    AllowNegative = 2
}

/// <summary>
/// Identifies accounts included in cash and cash equivalents for IAS 7 reporting.
/// Cash equivalents require separately evidenced qualifying characteristics.
/// </summary>
public enum CashFlowAccountType
{
    None = 0,
    Cash = 1,
    CashEquivalent = 2
}

/// <summary>
/// Identifies current/non-current presentation for asset and liability accounts.
/// Unclassified is the safe default until the account has been assessed.
/// </summary>
public enum BalanceSheetClassification : byte
{
    Unclassified = 0,
    Current = 1,
    NonCurrent = 2
}

/// <summary>
/// Explicitly identifies liabilities arising from financing activities for IAS 7.44A.
/// Ordinary trade and operating liabilities remain None unless specifically designated.
/// </summary>
public enum FinancingLiabilityType : byte
{
    None = 0,
    Borrowings = 1,
    LeaseLiabilities = 2,
    OtherFinancingLiabilities = 3
}

/// <summary>
/// A ledger account owned by one financial book.
/// Its balance is derived from posted journal entries and is never stored here.
/// </summary>
public sealed class Account : AggregateRoot
{
    public const int MaxCodeLength = 50;
    public const int MaxNameLength = 200;

    public Guid FinancialBookId { get; }
    public Guid? ParentAccountId { get; private set; }
    public string Code { get; }
    public string Name { get; private set; }
    public AccountType Type { get; }
    public AccountNormalBalance NormalBalance { get; }
    public AccountBalancePolicy BalancePolicy { get; private set; }
    public AccountStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? DeactivatedAt { get; private set; }
    public CashFlowAccountType CashFlowAccountType { get; private set; }
    public int? CashEquivalentMaturityDays { get; private set; }
    public bool? CashEquivalentRiskInsignificant { get; private set; }
    public FinancingLiabilityType FinancingLiabilityType { get; private set; }
    public BalanceSheetClassification BalanceSheetClassification { get; private set; }

    private Account(
        Guid id,
        Guid financialBookId,
        string code,
        string name,
        AccountType type,
        AccountNormalBalance normalBalance,
        AccountBalancePolicy balancePolicy,
        DateTimeOffset createdAt,
        BalanceSheetClassification balanceSheetClassification) : base(id)
    {
        FinancialBookId = financialBookId;
        Code = code;
        Name = name;
        Type = type;
        NormalBalance = normalBalance;
        BalancePolicy = balancePolicy;
        CreatedAt = createdAt;
        Status = AccountStatus.Active;
        BalanceSheetClassification = balanceSheetClassification;
    }

    public static Account Create(
        Guid id,
        Guid financialBookId,
        string code,
        string name,
        AccountType type,
        DateTimeOffset createdAt,
        AccountBalancePolicy? balancePolicy = null,
        BalanceSheetClassification balanceSheetClassification = BalanceSheetClassification.Unclassified,
        AccountNormalBalance? normalBalance = null)
    {
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(financialBookId));
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Account code is required.", nameof(code));
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Account name is required.", nameof(name));

        var normalizedCode = code.Trim().ToUpperInvariant();
        var normalizedName = name.Trim();
        if (normalizedCode.Length > MaxCodeLength)
            throw new ArgumentException($"Account code cannot exceed {MaxCodeLength} characters.", nameof(code));
        if (normalizedName.Length > MaxNameLength)
            throw new ArgumentException($"Account name cannot exceed {MaxNameLength} characters.", nameof(name));
        if (!Enum.IsDefined(type))
            throw new ArgumentOutOfRangeException(nameof(type));
        if (!Enum.IsDefined(balanceSheetClassification))
            throw new ArgumentOutOfRangeException(nameof(balanceSheetClassification));
        if (normalBalance.HasValue && !Enum.IsDefined(normalBalance.Value))
            throw new ArgumentOutOfRangeException(nameof(normalBalance));
        if (balanceSheetClassification != BalanceSheetClassification.Unclassified &&
            type is not (AccountType.Asset or AccountType.Liability))
            throw new DomainException("Only asset and liability accounts can have a current/non-current balance sheet classification.");

        var effectiveNormalBalance = normalBalance ?? type switch
        {
            AccountType.Asset or AccountType.Expense => AccountNormalBalance.Debit,
            AccountType.Liability or AccountType.Equity or AccountType.Income => AccountNormalBalance.Credit,
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        var effectiveBalancePolicy = balancePolicy ?? (type == AccountType.Asset
            ? AccountBalancePolicy.PreventNegative
            : AccountBalancePolicy.AllowNegative);

        if (!Enum.IsDefined(effectiveBalancePolicy))
            throw new ArgumentOutOfRangeException(nameof(balancePolicy));

        return new Account(id, financialBookId, normalizedCode, normalizedName,
            type, effectiveNormalBalance, effectiveBalancePolicy, createdAt, balanceSheetClassification);
    }

    /// <summary>
    /// Assigns this account to a parent in the same financial book and account type.
    /// The supplied ancestry must contain the parent and all of its ancestors; the
    /// application layer is responsible for loading that chain before calling this method.
    /// </summary>
    public void ChangeParent(Account? parent, IReadOnlyCollection<Guid>? parentAndAncestorIds = null)
    {
        if (parent is null)
        {
            if (parentAndAncestorIds is not null)
                throw new DomainException("Ancestor ids cannot be supplied when removing an account parent.");

            ParentAccountId = null;
            return;
        }

        if (parent.Id == Id)
            throw new DomainException("An account cannot be its own parent.");
        if (parent.FinancialBookId != FinancialBookId)
            throw new DomainException("Parent and child accounts must belong to the same financial book.");
        if (parent.Type != Type)
            throw new DomainException("Parent and child accounts must have the same account type.");
        if (parentAndAncestorIds is null || !parentAndAncestorIds.Contains(parent.Id))
            throw new DomainException("The parent account ancestry must include the selected parent.");
        if (parentAndAncestorIds.Contains(Id))
            throw new DomainException("Changing the parent would create an account hierarchy cycle.");

        ParentAccountId = parent.Id;
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Account name is required.", nameof(name));

        var normalizedName = name.Trim();
        if (normalizedName.Length > MaxNameLength)
            throw new ArgumentException($"Account name cannot exceed {MaxNameLength} characters.", nameof(name));

        Name = normalizedName;
    }

    public void ChangeBalancePolicy(AccountBalancePolicy balancePolicy)
    {
        if (!Enum.IsDefined(balancePolicy))
            throw new ArgumentOutOfRangeException(nameof(balancePolicy));

        BalancePolicy = balancePolicy;
    }

    /// <summary>
    /// Sets the presentation classification used by the balance sheet.
    /// It is independent from the account's ledger type and balance policy.
    /// </summary>
    public void ConfigureBalanceSheetClassification(BalanceSheetClassification classification)
    {
        if (!Enum.IsDefined(classification))
            throw new ArgumentOutOfRangeException(nameof(classification));
        if (classification != BalanceSheetClassification.Unclassified &&
            Type is not (AccountType.Asset or AccountType.Liability))
            throw new DomainException("Only asset and liability accounts can have a current/non-current balance sheet classification.");

        BalanceSheetClassification = classification;
    }

    /// <summary>
    /// Configures whether this asset account forms part of cash and cash equivalents.
    /// A cash equivalent must have an acquisition maturity of at most 90 days and
    /// an explicitly confirmed insignificant risk of changes in value.
    /// </summary>
    public void ConfigureCashFlowClassification(
        CashFlowAccountType accountType,
        int? cashEquivalentMaturityDays = null,
        bool? cashEquivalentRiskInsignificant = null)
    {
        CashFlowAccountClassificationRules.Validate(
            Type, accountType, cashEquivalentMaturityDays, cashEquivalentRiskInsignificant);

        CashFlowAccountType = accountType;
        CashEquivalentMaturityDays = cashEquivalentMaturityDays;
        CashEquivalentRiskInsignificant = cashEquivalentRiskInsignificant;
    }

    /// <summary>
    /// Explicitly scopes this liability account into the IAS 7.44A financing-liability reconciliation.
    /// </summary>
    public void ConfigureFinancingLiabilityClassification(FinancingLiabilityType liabilityType)
    {
        if (!Enum.IsDefined(liabilityType))
            throw new ArgumentOutOfRangeException(nameof(liabilityType));
        if (liabilityType != FinancingLiabilityType.None && Type != AccountType.Liability)
            throw new DomainException("Only liability accounts can be classified as financing liabilities.");

        FinancingLiabilityType = liabilityType;
    }

    public void Deactivate(DateTimeOffset deactivatedAt)
    {
        if (Status == AccountStatus.Inactive)
            throw new DomainException("Account is already inactive.");
        if (deactivatedAt < CreatedAt)
            throw new DomainException("Account cannot be deactivated before it was created.");

        Status = AccountStatus.Inactive;
        DeactivatedAt = deactivatedAt;
    }

    public void Reactivate(DateTimeOffset reactivatedAt)
    {
        if (Status != AccountStatus.Inactive || DeactivatedAt is null)
            throw new DomainException("Only an inactive account can be reactivated.");
        if (reactivatedAt < DeactivatedAt.Value)
            throw new DomainException("Account cannot be reactivated before deactivation.");

        Status = AccountStatus.Active;
        DeactivatedAt = null;
    }
}
