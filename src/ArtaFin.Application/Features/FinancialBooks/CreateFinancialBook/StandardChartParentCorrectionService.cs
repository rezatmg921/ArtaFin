using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Features.Accounts.AuditAccountHierarchy;

namespace ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;

/// <summary>
/// Produces read-only suggestions for existing account parents from explicit catalog metadata.
/// This service never changes accounts or writes hierarchy audit records.
/// </summary>
public sealed class StandardChartParentCorrectionService(
    IFinancialBookIdReadRepository financialBookRepository,
    IAccountRepository accountRepository)
{
    public async Task<StandardChartParentCorrectionPlan> PlanAsync(
        Guid? financialBookId = null,
        CancellationToken cancellationToken = default)
    {
        var allBookIds = await financialBookRepository.GetAllIdsAsync(cancellationToken);
        IReadOnlyList<Guid> targetBookIds;

        if (financialBookId is null)
        {
            targetBookIds = allBookIds.OrderBy(id => id).ToArray();
        }
        else
        {
            if (financialBookId == Guid.Empty || !allBookIds.Contains(financialBookId.Value))
                throw new InvalidOperationException($"Financial book '{financialBookId}' was not found.");

            targetBookIds = [financialBookId.Value];
        }

        var suggestions = new List<StandardChartParentCorrectionSuggestion>();
        var blockedAccounts = new List<StandardChartParentCorrectionBlockedAccount>();
        var validationIssues = new List<StandardChartParentCorrectionValidationIssue>();
        var accountsAudited = 0;

        foreach (var bookId in targetBookIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var accounts = await accountRepository.GetForHierarchyAsync(bookId, cancellationToken);
            accountsAudited += accounts.Count;

            var entries = accounts.Select(account => new AccountHierarchyAuditEntry(
                account.Id, account.ParentAccountId, account.Code, account.Type)).ToArray();
            validationIssues.AddRange(AccountHierarchyAuditService.Analyze(bookId, entries)
                .Select(issue => new StandardChartParentCorrectionValidationIssue(
                    bookId, issue.AccountCode, issue.Kind.ToString(), issue.Description)));

            var bookSuggestions = StandardChartOfAccounts.GetParentCorrectionSuggestions(bookId, accounts);
            var accountsById = accounts.ToDictionary(account => account.Id);

            foreach (var suggestion in bookSuggestions)
            {
                // A proposed parent must not already be below the account being moved.
                // Otherwise assigning this edge would introduce a cycle.
                var visited = new HashSet<Guid>();
                var currentId = suggestion.ProposedParentAccountId;
                while (accountsById.TryGetValue(currentId, out var current) &&
                       current.ParentAccountId is Guid parentId &&
                       visited.Add(currentId))
                {
                    if (parentId == suggestion.AccountId)
                    {
                        validationIssues.Add(new StandardChartParentCorrectionValidationIssue(
                            bookId, suggestion.AccountCode, "ProposedParentWouldCreateCycle",
                            $"Assigning parent '{suggestion.ProposedParentCode}' would create a hierarchy cycle."));
                        break;
                    }

                    currentId = parentId;
                }
            }

            foreach (var suggestion in bookSuggestions)
            {
                if (await accountRepository.HasPostedJournalEntriesAsync(
                        bookId, suggestion.AccountId, cancellationToken))
                {
                    blockedAccounts.Add(new StandardChartParentCorrectionBlockedAccount(
                        bookId, suggestion.AccountCode,
                        "حساب دارای سند ثبت‌شده است؛ برای حفظ طبقه‌بندی سوابق تاریخی، والد آن تغییر نمی‌کند."));
                    continue;
                }

                suggestions.Add(suggestion);
            }
        }

        return new StandardChartParentCorrectionPlan(
            StandardChartCatalogMetadata.Version,
            targetBookIds.Count,
            accountsAudited,
            suggestions
                .OrderBy(item => item.FinancialBookId)
                .ThenBy(item => item.AccountCode, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            validationIssues
                .OrderBy(item => item.FinancialBookId)
                .ThenBy(item => item.AccountCode, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Code, StringComparer.Ordinal)
                .ToArray(),
            blockedAccounts
                .OrderBy(item => item.FinancialBookId)
                .ThenBy(item => item.AccountCode, StringComparer.OrdinalIgnoreCase)
                .ToArray());
    }
}

public sealed record StandardChartParentCorrectionSuggestion(
    Guid FinancialBookId,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    Guid? CurrentParentAccountId,
    string? CurrentParentCode,
    Guid ProposedParentAccountId,
    string ProposedParentCode,
    string ProposedParentName);

public sealed record StandardChartParentCorrectionBlockedAccount(
    Guid FinancialBookId,
    string AccountCode,
    string Reason);

public sealed record StandardChartParentCorrectionPlan(
    string CatalogVersion,
    int FinancialBooksProcessed,
    int AccountsAudited,
    IReadOnlyList<StandardChartParentCorrectionSuggestion> Suggestions,
    IReadOnlyList<StandardChartParentCorrectionValidationIssue> ValidationIssues,
    IReadOnlyList<StandardChartParentCorrectionBlockedAccount> BlockedAccounts)
{
    public bool IsClean => Suggestions.Count == 0 && ValidationIssues.Count == 0 && BlockedAccounts.Count == 0;
    public bool IsValid => ValidationIssues.Count == 0;
}

public sealed record StandardChartParentCorrectionValidationIssue(
    Guid FinancialBookId,
    string AccountCode,
    string Code,
    string Description);
