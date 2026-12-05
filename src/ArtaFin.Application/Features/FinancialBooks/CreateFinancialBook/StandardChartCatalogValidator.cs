using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;

/// <summary>
/// A normalized account definition exposed to catalog validation.
/// </summary>
public sealed record StandardChartAccountDefinition(
    string Code,
    string Name,
    AccountType Type,
    CashFlowAccountType CashFlowAccountType = CashFlowAccountType.None,
    FinancingLiabilityType FinancingLiabilityType = FinancingLiabilityType.None,
    AccountNormalBalance? NormalBalance = null,
    BalanceSheetClassification BalanceSheetClassification = BalanceSheetClassification.Unclassified,
    string? ParentCode = null,
    StandardChartAccountLevel? Level = null);

public sealed record StandardChartCatalogValidationIssue(
    string Code,
    string Message);

/// <summary>
/// Validates structural and cross-field rules for a standard chart catalog.
/// It deliberately does not claim regulatory or professional certification.
/// </summary>
public static class StandardChartCatalogValidator
{
    public static IReadOnlyList<StandardChartCatalogValidationIssue> Validate(
        IEnumerable<StandardChartAccountDefinition> accounts)
    {
        ArgumentNullException.ThrowIfNull(accounts);

        var definitions = accounts.ToList();
        var issues = new List<StandardChartCatalogValidationIssue>();

        foreach (var duplicateGroup in definitions
                     .Where(account => !string.IsNullOrWhiteSpace(account.Code))
                     .GroupBy(account => account.Code.Trim(), StringComparer.OrdinalIgnoreCase)
                     .Where(group => group.Count() > 1))
        {
            issues.Add(new StandardChartCatalogValidationIssue(
                duplicateGroup.Key,
                "Account code is duplicated in the catalog."));
        }

        var uniqueAccountsByCode = definitions
            .Where(account => !string.IsNullOrWhiteSpace(account.Code))
            .GroupBy(account => account.Code.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.OrdinalIgnoreCase);

        foreach (var account in definitions)
        {
            var code = account.Code ?? string.Empty;
            var name = account.Name ?? string.Empty;

            if (string.IsNullOrWhiteSpace(code))
                issues.Add(new StandardChartCatalogValidationIssue(code, "Account code is required."));
            else if (!string.Equals(code, code.Trim(), StringComparison.Ordinal))
                issues.Add(new StandardChartCatalogValidationIssue(code, "Account code must not contain leading or trailing whitespace."));
            else if (code.Length > Account.MaxCodeLength)
                issues.Add(new StandardChartCatalogValidationIssue(code, $"Account code cannot exceed {Account.MaxCodeLength} characters."));

            if (string.IsNullOrWhiteSpace(name))
                issues.Add(new StandardChartCatalogValidationIssue(code, "Account name is required."));
            else if (!string.Equals(name, name.Trim(), StringComparison.Ordinal))
                issues.Add(new StandardChartCatalogValidationIssue(code, "Account name must not contain leading or trailing whitespace."));
            else if (name.Length > Account.MaxNameLength)
                issues.Add(new StandardChartCatalogValidationIssue(code, $"Account name cannot exceed {Account.MaxNameLength} characters."));

            if (account.Level.HasValue && !Enum.IsDefined(account.Level.Value))
                issues.Add(new StandardChartCatalogValidationIssue(code, $"Unknown account hierarchy level '{account.Level}'."));

            if (account.ParentCode is not null)
            {
                if (string.IsNullOrWhiteSpace(account.ParentCode))
                {
                    issues.Add(new StandardChartCatalogValidationIssue(code,
                        "Parent account code cannot be empty or whitespace."));
                }
                else
                {
                    var normalizedParentCode = account.ParentCode.Trim();

                    if (!string.Equals(account.ParentCode, normalizedParentCode, StringComparison.Ordinal))
                    {
                        issues.Add(new StandardChartCatalogValidationIssue(code,
                            "Parent account code must not contain leading or trailing whitespace."));
                    }
                    else if (string.Equals(code, normalizedParentCode, StringComparison.OrdinalIgnoreCase))
                    {
                        issues.Add(new StandardChartCatalogValidationIssue(code,
                            "An account cannot be its own parent."));
                    }
                    else if (!uniqueAccountsByCode.TryGetValue(normalizedParentCode, out var parent))
                    {
                        issues.Add(new StandardChartCatalogValidationIssue(code,
                            $"Parent account '{normalizedParentCode}' does not exist uniquely in the catalog."));
                    }
                    else
                    {
                        if (!account.Level.HasValue || !parent.Level.HasValue)
                        {
                            issues.Add(new StandardChartCatalogValidationIssue(code,
                                "Both parent and child accounts must declare hierarchy levels."));
                        }
                        else if (parent.Level.Value >= account.Level.Value)
                        {
                            issues.Add(new StandardChartCatalogValidationIssue(code,
                                "Parent account must be at a higher hierarchy level than its child."));
                        }

                        if (parent.Type != account.Type)
                        {
                            issues.Add(new StandardChartCatalogValidationIssue(code,
                                "Parent and child accounts must have the same accounting type."));
                        }
                    }
                }
            }

            if (!Enum.IsDefined(account.Type))
                issues.Add(new StandardChartCatalogValidationIssue(code, $"Unknown account type '{account.Type}'."));

            if (account.NormalBalance.HasValue && !Enum.IsDefined(account.NormalBalance.Value))
                issues.Add(new StandardChartCatalogValidationIssue(code, $"Unknown normal balance '{account.NormalBalance}'."));

            if (!Enum.IsDefined(account.BalanceSheetClassification))
                issues.Add(new StandardChartCatalogValidationIssue(code, $"Unknown balance sheet classification '{account.BalanceSheetClassification}'."));
            else if (account.BalanceSheetClassification != BalanceSheetClassification.Unclassified &&
                     account.Type is not (AccountType.Asset or AccountType.Liability))
                issues.Add(new StandardChartCatalogValidationIssue(code,
                    "Only asset and liability accounts can have current/non-current classification."));

            if (!Enum.IsDefined(account.CashFlowAccountType))
                issues.Add(new StandardChartCatalogValidationIssue(code, $"Unknown cash flow classification '{account.CashFlowAccountType}'."));
            else if (account.CashFlowAccountType != CashFlowAccountType.None && account.Type != AccountType.Asset)
                issues.Add(new StandardChartCatalogValidationIssue(code,
                    "Only asset accounts can be classified as cash or cash equivalents."));

            if (!Enum.IsDefined(account.FinancingLiabilityType))
                issues.Add(new StandardChartCatalogValidationIssue(code, $"Unknown financing liability classification '{account.FinancingLiabilityType}'."));
            else if (account.FinancingLiabilityType != FinancingLiabilityType.None && account.Type != AccountType.Liability)
                issues.Add(new StandardChartCatalogValidationIssue(code,
                    "Only liability accounts can have a financing liability classification."));
        }

        return issues;
    }
}
