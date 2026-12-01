using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Features.Accounts.AuditAccountHierarchy;

/// <summary>
/// Performs a read-only integrity audit of persisted account parent relationships.
/// It never repairs or changes ledger accounts.
/// </summary>
public sealed class AccountHierarchyAuditService(
    IFinancialBookIdReadRepository financialBookRepository,
    IAccountRepository accountRepository)
{
    public async Task<AccountHierarchyAuditReport> AuditAsync(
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
                throw new InvalidOperationException(
                    $"Financial book '{financialBookId}' was not found.");

            targetBookIds = [financialBookId.Value];
        }

        var issues = new List<AccountHierarchyAuditIssue>();
        var accountsAudited = 0;

        foreach (var bookId in targetBookIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var accounts = await accountRepository.GetForHierarchyAsync(bookId, cancellationToken);
            accountsAudited += accounts.Count;

            var entries = accounts.Select(account => new AccountHierarchyAuditEntry(
                account.Id,
                account.ParentAccountId,
                account.Code,
                account.Type)).ToArray();

            issues.AddRange(Analyze(bookId, entries));
        }

        return new AccountHierarchyAuditReport(
            targetBookIds.Count,
            accountsAudited,
            issues.OrderBy(issue => issue.FinancialBookId)
                .ThenBy(issue => issue.AccountCode, StringComparer.OrdinalIgnoreCase)
                .ThenBy(issue => issue.Kind)
                .ToArray());
    }

    public static IReadOnlyList<AccountHierarchyAuditIssue> Analyze(
        Guid financialBookId,
        IReadOnlyCollection<AccountHierarchyAuditEntry> accounts)
    {
        var byId = accounts.ToDictionary(account => account.Id);
        var issues = new List<AccountHierarchyAuditIssue>();

        foreach (var account in accounts)
        {
            if (account.ParentAccountId is not Guid parentId)
                continue;

            if (parentId == account.Id)
            {
                issues.Add(new AccountHierarchyAuditIssue(
                    financialBookId, AccountHierarchyAuditIssueKind.SelfParent,
                    account.Id, account.Code, parentId,
                    "An account cannot be its own parent."));
                continue;
            }

            if (!byId.TryGetValue(parentId, out var parent))
            {
                issues.Add(new AccountHierarchyAuditIssue(
                    financialBookId, AccountHierarchyAuditIssueKind.MissingParent,
                    account.Id, account.Code, parentId,
                    "The referenced parent does not exist in this financial book."));
                continue;
            }

            if (parent.Type != account.Type)
            {
                issues.Add(new AccountHierarchyAuditIssue(
                    financialBookId, AccountHierarchyAuditIssueKind.ParentTypeMismatch,
                    account.Id, account.Code, parentId,
                    $"Child type is {account.Type}, but parent type is {parent.Type}."));
            }
        }

        // Parent relationships form a directed graph in which each node has at most
        // one outgoing edge. Track completed paths so every cycle is reported once.
        var completed = new HashSet<Guid>();
        foreach (var start in accounts.OrderBy(account => account.Code, StringComparer.OrdinalIgnoreCase))
        {
            if (completed.Contains(start.Id))
                continue;

            var path = new List<Guid>();
            var positions = new Dictionary<Guid, int>();
            var currentId = start.Id;

            while (byId.TryGetValue(currentId, out var current) &&
                   !completed.Contains(currentId))
            {
                if (positions.TryGetValue(currentId, out var cycleStart))
                {
                    foreach (var cycleId in path.Skip(cycleStart))
                    {
                        var cycleAccount = byId[cycleId];
                        issues.Add(new AccountHierarchyAuditIssue(
                            financialBookId, AccountHierarchyAuditIssueKind.Cycle,
                            cycleAccount.Id, cycleAccount.Code, cycleAccount.ParentAccountId,
                            "The account belongs to a parent-child cycle."));
                    }

                    break;
                }

                positions.Add(currentId, path.Count);
                path.Add(currentId);

                if (current.ParentAccountId is not Guid parentId ||
                    parentId == currentId ||
                    !byId.ContainsKey(parentId))
                    break;

                currentId = parentId;
            }

            foreach (var visitedId in path)
                completed.Add(visitedId);
        }

        return issues;
    }
}

public sealed record AccountHierarchyAuditEntry(
    Guid Id,
    Guid? ParentAccountId,
    string Code,
    AccountType Type);

public enum AccountHierarchyAuditIssueKind
{
    MissingParent = 1,
    SelfParent = 2,
    ParentTypeMismatch = 3,
    Cycle = 4
}

public sealed record AccountHierarchyAuditIssue(
    Guid FinancialBookId,
    AccountHierarchyAuditIssueKind Kind,
    Guid AccountId,
    string AccountCode,
    Guid? ParentAccountId,
    string Description);

public sealed record AccountHierarchyAuditReport(
    int FinancialBooksAudited,
    int AccountsAudited,
    IReadOnlyList<AccountHierarchyAuditIssue> Issues)
{
    public bool IsClean => Issues.Count == 0;
}
