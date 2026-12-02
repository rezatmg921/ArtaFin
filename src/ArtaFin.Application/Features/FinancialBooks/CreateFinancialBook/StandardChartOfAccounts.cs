using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;

/// <summary>
/// Creates the initial posting accounts for a newly created financial book.
/// Existing account codes are deliberately left untouched so this operation is safe to rerun.
/// </summary>
internal static class StandardChartOfAccounts
{
    private static readonly IReadOnlyList<AccountTemplate> Templates =
    [
        new("1000", "صندوق", AccountType.Asset, CashFlowAccountType.Cash, ParentCode: "1",
            Level: StandardChartAccountLevel.Control),
        new("1001", "بانک", AccountType.Asset, CashFlowAccountType.Cash, ParentCode: "1",
            Level: StandardChartAccountLevel.Control),
        new("1002", "تنخواه‌گردان", AccountType.Asset, CashFlowAccountType.Cash, ParentCode: "1",
            Level: StandardChartAccountLevel.Control),
        new("1100", "حساب‌های دریافتنی", AccountType.Asset, ParentCode: "1",
            Level: StandardChartAccountLevel.Control),
        new("1101", "اسناد دریافتنی", AccountType.Asset, ParentCode: "1100",
            Level: StandardChartAccountLevel.Subsidiary),
        new("1102", "مطالبات از مشتریان", AccountType.Asset, ParentCode: "1100",
            Level: StandardChartAccountLevel.Subsidiary),
        new("1200", "موجودی مواد و کالا", AccountType.Asset, ParentCode: "1",
            Level: StandardChartAccountLevel.Control),
        new("1201", "ملزومات اداری", AccountType.Asset),
        new("1300", "پیش‌پرداخت‌ها", AccountType.Asset, ParentCode: "1",
            Level: StandardChartAccountLevel.Control),
        new("1301", "پیش‌پرداخت اجاره", AccountType.Asset, ParentCode: "1300",
            Level: StandardChartAccountLevel.Subsidiary),
        new("1302", "پیش‌پرداخت بیمه", AccountType.Asset, ParentCode: "1300",
            Level: StandardChartAccountLevel.Subsidiary),
        new("1500", "دارایی‌های ثابت مشهود", AccountType.Asset, ParentCode: "1",
            Level: StandardChartAccountLevel.Control),
        new("1501", "تجهیزات اداری", AccountType.Asset, ParentCode: "1500",
            Level: StandardChartAccountLevel.Subsidiary),
        new("1502", "وسایل نقلیه", AccountType.Asset, ParentCode: "1500",
            Level: StandardChartAccountLevel.Subsidiary),
        new("1503", "ساختمان", AccountType.Asset, ParentCode: "1500",
            Level: StandardChartAccountLevel.Subsidiary),
        new("1504", "زمین", AccountType.Asset, ParentCode: "1500",
            Level: StandardChartAccountLevel.Subsidiary),
        new("1510", "استهلاک انباشته دارایی‌های ثابت مشهود", AccountType.Asset,
            NormalBalance: AccountNormalBalance.Credit,
            BalanceSheetClassification: BalanceSheetClassification.NonCurrent),
        new("1600", "دارایی حق استفاده", AccountType.Asset, ParentCode: "1",
            Level: StandardChartAccountLevel.Control),
        new("1601", "حق استفاده از ساختمان", AccountType.Asset, ParentCode: "1600",
            Level: StandardChartAccountLevel.Subsidiary),
        new("1602", "حق استفاده از تجهیزات", AccountType.Asset, ParentCode: "1600",
            Level: StandardChartAccountLevel.Subsidiary),

        new("2000", "حساب‌های پرداختنی", AccountType.Liability, ParentCode: "2",
            Level: StandardChartAccountLevel.Control),
        new("2001", "اسناد پرداختنی", AccountType.Liability, ParentCode: "2000",
            Level: StandardChartAccountLevel.Subsidiary),
        new("2002", "بدهی به تأمین‌کنندگان", AccountType.Liability, ParentCode: "2000",
            Level: StandardChartAccountLevel.Subsidiary),
        new("2100", "حقوق پرداختنی", AccountType.Liability, ParentCode: "2",
            Level: StandardChartAccountLevel.Control),
        new("2101", "مالیات پرداختنی", AccountType.Liability),
        new("2102", "بیمه پرداختنی", AccountType.Liability),
        new("2200", "تسهیلات مالی کوتاه‌مدت", AccountType.Liability, ParentCode: "2",
            Level: StandardChartAccountLevel.Control),
        new("2300", "بدهی‌های بلندمدت", AccountType.Liability, ParentCode: "2",
            Level: StandardChartAccountLevel.Control),
        new("2301", "بدهی اجاره تأمین مالی", AccountType.Liability,
            FinancingLiabilityType: FinancingLiabilityType.LeaseLiabilities, ParentCode: "2300",
            Level: StandardChartAccountLevel.Subsidiary),
        new("2302", "تسهیلات مالی بلندمدت", AccountType.Liability, ParentCode: "2300",
            Level: StandardChartAccountLevel.Subsidiary),

        new("3000", "سرمایه", AccountType.Equity, ParentCode: "3",
            Level: StandardChartAccountLevel.Control),
        new("3001", "سرمایه اولیه", AccountType.Equity, ParentCode: "3000",
            Level: StandardChartAccountLevel.Subsidiary),
        new("3100", "اندوخته قانونی", AccountType.Equity, ParentCode: "3",
            Level: StandardChartAccountLevel.Control),
        new("3200", "سود و زیان انباشته", AccountType.Equity, ParentCode: "3",
            Level: StandardChartAccountLevel.Control),
        new("3300", "سود و زیان دوره", AccountType.Equity, ParentCode: "3",
            Level: StandardChartAccountLevel.Control),

        new("4000", "درآمد عملیاتی", AccountType.Income, ParentCode: "4",
            Level: StandardChartAccountLevel.Control),
        new("4001", "درآمد خدمات", AccountType.Income, ParentCode: "4000",
            Level: StandardChartAccountLevel.Subsidiary),
        new("4002", "درآمد فروش کالا", AccountType.Income, ParentCode: "4000",
            Level: StandardChartAccountLevel.Subsidiary),
        new("4003", "درآمد اجاره", AccountType.Income, ParentCode: "4000",
            Level: StandardChartAccountLevel.Subsidiary),
        new("4100", "درآمدهای غیرعملیاتی", AccountType.Income, ParentCode: "4",
            Level: StandardChartAccountLevel.Control),
        new("4101", "درآمد سود سپرده", AccountType.Income, ParentCode: "4100",
            Level: StandardChartAccountLevel.Subsidiary),
        new("4102", "سود فروش دارایی", AccountType.Income, ParentCode: "4100",
            Level: StandardChartAccountLevel.Subsidiary),

        new("5000", "بهای تمام‌شده خدمات", AccountType.Expense, ParentCode: "5",
            Level: StandardChartAccountLevel.Control),
        new("5001", "بهای تمام‌شده خدمات ارائه‌شده", AccountType.Expense, ParentCode: "5000",
            Level: StandardChartAccountLevel.Subsidiary),
        new("5002", "بهای تمام‌شده کالای فروش‌رفته", AccountType.Expense),
        new("5100", "هزینه مستقیم پروژه‌ها", AccountType.Expense, ParentCode: "5",
            Level: StandardChartAccountLevel.Control),

        new("6000", "هزینه‌های اداری و عمومی", AccountType.Expense, ParentCode: "5",
            Level: StandardChartAccountLevel.Control),
        new("6001", "هزینه ملزومات اداری", AccountType.Expense, ParentCode: "6000",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6002", "هزینه آب و برق", AccountType.Expense, ParentCode: "6000",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6003", "هزینه تلفن و اینترنت", AccountType.Expense, ParentCode: "6000",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6004", "هزینه تعمیر و نگهداری", AccountType.Expense, ParentCode: "6000",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6100", "هزینه‌های مالی", AccountType.Expense, ParentCode: "5",
            Level: StandardChartAccountLevel.Control),
        new("6101", "هزینه بهره تأمین مالی", AccountType.Expense, ParentCode: "6100",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6102", "کارمزد بانکی", AccountType.Expense, ParentCode: "6100",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6103", "هزینه بهره اجاره", AccountType.Expense, ParentCode: "6100",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6200", "هزینه حقوق و دستمزد", AccountType.Expense, ParentCode: "5",
            Level: StandardChartAccountLevel.Control),
        new("6201", "حقوق کارکنان", AccountType.Expense, ParentCode: "6200",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6202", "بیمه سهم کارفرما", AccountType.Expense, ParentCode: "6200",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6300", "هزینه استهلاک", AccountType.Expense, ParentCode: "5",
            Level: StandardChartAccountLevel.Control),
        new("6301", "استهلاک تجهیزات", AccountType.Expense, ParentCode: "6300",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6302", "استهلاک ساختمان", AccountType.Expense, ParentCode: "6300",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6400", "هزینه‌های عملیاتی", AccountType.Expense, ParentCode: "5",
            Level: StandardChartAccountLevel.Control),
        new("6401", "هزینه اجاره", AccountType.Expense, ParentCode: "6400",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6402", "هزینه حمل‌ونقل", AccountType.Expense, ParentCode: "6400",
            Level: StandardChartAccountLevel.Subsidiary),
        new("6403", "هزینه تبلیغات", AccountType.Expense, ParentCode: "6400",
            Level: StandardChartAccountLevel.Subsidiary)
    ];

    // Group nodes organize the catalog but are intentionally not seeded as ledger accounts.
    private static readonly IReadOnlyList<StandardChartAccountDefinition> RootGroups =
    [
        new("1", "دارایی‌ها", AccountType.Asset, Level: StandardChartAccountLevel.Group),
        new("2", "بدهی‌ها", AccountType.Liability, Level: StandardChartAccountLevel.Group),
        new("3", "حقوق مالکانه", AccountType.Equity, Level: StandardChartAccountLevel.Group),
        new("4", "درآمدها", AccountType.Income, Level: StandardChartAccountLevel.Group),
        new("5", "هزینه‌ها", AccountType.Expense, Level: StandardChartAccountLevel.Group)
    ];

    public static IReadOnlyList<StandardChartCatalogValidationIssue> ValidateCatalog()
    {
        var accountDefinitions = Templates.Select(template =>
            new StandardChartAccountDefinition(
                template.Code,
                template.Name,
                template.Type,
                template.CashFlowAccountType,
                template.FinancingLiabilityType,
                template.NormalBalance,
                template.BalanceSheetClassification,
                template.ParentCode,
                template.Level));

        return StandardChartCatalogValidator.Validate(RootGroups.Concat(accountDefinitions));
    }

    public static async Task<StandardChartBookPlan> GetPlanAsync(
        Guid financialBookId,
        IAccountRepository accountRepository,
        CancellationToken cancellationToken)
    {
        EnsureCatalogIsValid();
        var missingAccounts = new List<(string Code, string Name)>();
        var conflicts = new List<StandardAccountConflict>();

        foreach (var template in Templates)
        {
            var existing = await accountRepository.GetByCodeAsync(
                financialBookId, template.Code, cancellationToken);

            if (existing is null)
            {
                missingAccounts.Add((template.Code, template.Name));
                continue;
            }

            var differences = new List<string>();
            if (existing.Type != template.Type)
                differences.Add($"Type: expected {template.Type}, found {existing.Type}");

            var expectedNormalBalance = template.NormalBalance ?? template.Type switch
            {
                AccountType.Asset or AccountType.Expense => AccountNormalBalance.Debit,
                AccountType.Liability or AccountType.Equity or AccountType.Income => AccountNormalBalance.Credit,
                _ => throw new ArgumentOutOfRangeException(nameof(template.Type))
            };
            if (existing.NormalBalance != expectedNormalBalance)
                differences.Add($"NormalBalance: expected {expectedNormalBalance}, found {existing.NormalBalance}");

            if (existing.BalanceSheetClassification != template.BalanceSheetClassification)
                differences.Add($"BalanceSheetClassification: expected {template.BalanceSheetClassification}, found {existing.BalanceSheetClassification}");

            if (existing.CashFlowAccountType != template.CashFlowAccountType)
                differences.Add($"CashFlowAccountType: expected {template.CashFlowAccountType}, found {existing.CashFlowAccountType}");

            if (existing.FinancingLiabilityType != template.FinancingLiabilityType)
                differences.Add($"FinancingLiabilityType: expected {template.FinancingLiabilityType}, found {existing.FinancingLiabilityType}");

            if (existing.Status != AccountStatus.Active)
                differences.Add($"Status: expected Active, found {existing.Status}");

            if (differences.Count > 0)
                conflicts.Add(new StandardAccountConflict(template.Code, existing.Name, differences));
        }

        return new StandardChartBookPlan(missingAccounts, conflicts);
    }

    public static async Task<int> SeedAsync(
        Guid financialBookId,
        IAccountRepository accountRepository,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        EnsureCatalogIsValid();
        var createdAt = timeProvider.GetUtcNow();
        var createdCount = 0;

        // Load the current book hierarchy once. Existing accounts are never modified by
        // standard-chart maintenance; the lookup is used only to attach newly created
        // children to an explicitly declared, persisted parent.
        var accounts = await accountRepository.GetForHierarchyAsync(
            financialBookId, cancellationToken);
        var accountsByCode = accounts.ToDictionary(
            account => account.Code, StringComparer.OrdinalIgnoreCase);
        var accountsById = accounts.ToDictionary(account => account.Id);

        foreach (var template in Templates)
        {
            if (accountsByCode.ContainsKey(template.Code))
                continue;

            var account = Account.Create(
                Guid.NewGuid(),
                financialBookId,
                template.Code,
                template.Name,
                template.Type,
                createdAt,
                balanceSheetClassification: template.BalanceSheetClassification,
                normalBalance: template.NormalBalance);

            if (template.CashFlowAccountType != CashFlowAccountType.None)
                account.ConfigureCashFlowClassification(template.CashFlowAccountType);

            if (template.FinancingLiabilityType != FinancingLiabilityType.None)
                account.ConfigureFinancingLiabilityClassification(template.FinancingLiabilityType);

            // Group codes (1..5) are virtual catalog nodes and intentionally have no
            // persisted Account row. Only link a child when its declared parent exists
            // as a real account in this financial book.
            if (template.ParentCode is not null &&
                accountsByCode.TryGetValue(template.ParentCode, out var parent))
            {
                var ancestryIds = new List<Guid>();
                var visited = new HashSet<Guid>();
                Account? current = parent;

                while (current is not null)
                {
                    if (!visited.Add(current.Id))
                        throw new InvalidOperationException(
                            $"The existing account hierarchy contains a cycle while creating account '{template.Code}'.");

                    ancestryIds.Add(current.Id);
                    if (current.ParentAccountId is not Guid ancestorId)
                        break;

                    if (!accountsById.TryGetValue(ancestorId, out current))
                        throw new InvalidOperationException(
                            $"The existing account hierarchy contains a missing parent '{ancestorId}' while creating account '{template.Code}'.");
                }

                account.ChangeParent(parent, ancestryIds);
            }

            await accountRepository.AddAsync(account, cancellationToken);
            accountsByCode.Add(account.Code, account);
            accountsById.Add(account.Id, account);
            createdCount++;
        }

        return createdCount;
    }

    internal static IReadOnlyList<StandardChartParentCorrectionSuggestion> GetParentCorrectionSuggestions(
        Guid financialBookId,
        IReadOnlyCollection<Account> accounts)
    {
        var accountsByCode = accounts.ToDictionary(
            account => account.Code, StringComparer.OrdinalIgnoreCase);
        var accountsById = accounts.ToDictionary(account => account.Id);
        var suggestions = new List<StandardChartParentCorrectionSuggestion>();

        foreach (var template in Templates.Where(item => item.ParentCode is not null))
        {
            if (!accountsByCode.TryGetValue(template.Code, out var account) ||
                !accountsByCode.TryGetValue(template.ParentCode!, out var expectedParent) ||
                account.ParentAccountId == expectedParent.Id)
            {
                continue;
            }

            // Catalog validation guarantees matching account types. Keep this guard
            // here as a defensive boundary in case persisted data or templates change.
            if (account.Type != expectedParent.Type)
                continue;

            var currentParentCode = account.ParentAccountId is Guid currentParentId &&
                                    accountsById.TryGetValue(currentParentId, out var currentParent)
                ? currentParent.Code
                : null;

            suggestions.Add(new StandardChartParentCorrectionSuggestion(
                financialBookId,
                account.Id,
                account.Code,
                account.Name,
                account.ParentAccountId,
                currentParentCode,
                expectedParent.Id,
                expectedParent.Code,
                expectedParent.Name));
        }

        return suggestions
            .OrderBy(item => item.AccountCode, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static void EnsureCatalogIsValid()
    {
        var issues = ValidateCatalog();
        if (issues.Count == 0)
            return;

        var details = string.Join("; ", issues.Select(issue =>
            $"code '{issue.Code}': {issue.Message}"));
        throw new InvalidOperationException(
            $"The standard chart catalog '{StandardChartCatalogMetadata.Version}' is invalid. No accounts were processed. Issues: {details}");
    }

    private sealed record AccountTemplate(
        string Code,
        string Name,
        AccountType Type,
        CashFlowAccountType CashFlowAccountType = CashFlowAccountType.None,
        FinancingLiabilityType FinancingLiabilityType = FinancingLiabilityType.None,
        AccountNormalBalance? NormalBalance = null,
        BalanceSheetClassification BalanceSheetClassification = BalanceSheetClassification.Unclassified,
        string? ParentCode = null,
        StandardChartAccountLevel? Level = null);
}

public sealed record StandardAccountConflict(
    string Code,
    string ExistingName,
    IReadOnlyList<string> Differences);

public sealed record StandardChartBookPlan(
    IReadOnlyList<(string Code, string Name)> MissingAccounts,
    IReadOnlyList<StandardAccountConflict> Conflicts);
