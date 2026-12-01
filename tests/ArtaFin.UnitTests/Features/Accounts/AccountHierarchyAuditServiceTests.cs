using ArtaFin.Application.Features.Accounts.AuditAccountHierarchy;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.Accounts;

public sealed class AccountHierarchyAuditServiceTests
{
    private static readonly Guid BookId = Guid.NewGuid();

    [Fact]
    public void Analyze_ReturnsNoIssuesForValidHierarchy()
    {
        var root = Guid.NewGuid();
        var child = Guid.NewGuid();
        var grandchild = Guid.NewGuid();

        var issues = AccountHierarchyAuditService.Analyze(BookId,
        [
            new(root, null, "1000", AccountType.Asset),
            new(child, root, "1100", AccountType.Asset),
            new(grandchild, child, "1101", AccountType.Asset)
        ]);

        Assert.Empty(issues);
    }

    [Fact]
    public void Analyze_ReportsMissingParentAndSelfParent()
    {
        var missingParent = Guid.NewGuid();
        var self = Guid.NewGuid();

        var issues = AccountHierarchyAuditService.Analyze(BookId,
        [
            new(Guid.NewGuid(), missingParent, "1100", AccountType.Asset),
            new(self, self, "1200", AccountType.Asset)
        ]);

        Assert.Contains(issues, issue =>
            issue.Kind == AccountHierarchyAuditIssueKind.MissingParent &&
            issue.ParentAccountId == missingParent);
        Assert.Contains(issues, issue =>
            issue.Kind == AccountHierarchyAuditIssueKind.SelfParent &&
            issue.AccountId == self);
    }

    [Fact]
    public void Analyze_ReportsParentTypeMismatch()
    {
        var parent = Guid.NewGuid();
        var child = Guid.NewGuid();

        var issues = AccountHierarchyAuditService.Analyze(BookId,
        [
            new(parent, null, "2000", AccountType.Liability),
            new(child, parent, "2001", AccountType.Expense)
        ]);

        var issue = Assert.Single(issues);
        Assert.Equal(AccountHierarchyAuditIssueKind.ParentTypeMismatch, issue.Kind);
        Assert.Equal(child, issue.AccountId);
    }

    [Fact]
    public void Analyze_ReportsEveryAccountInCycleOnce()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var third = Guid.NewGuid();

        var issues = AccountHierarchyAuditService.Analyze(BookId,
        [
            new(first, second, "1000", AccountType.Asset),
            new(second, third, "1100", AccountType.Asset),
            new(third, first, "1200", AccountType.Asset)
        ]);

        var cycleIssues = issues
            .Where(issue => issue.Kind == AccountHierarchyAuditIssueKind.Cycle)
            .ToArray();

        Assert.Equal(3, cycleIssues.Length);
        Assert.Equal(3, cycleIssues.Select(issue => issue.AccountId).Distinct().Count());
    }

    [Fact]
    public void Analyze_DoesNotReportAnUnrelatedRootAsPartOfCycle()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var root = Guid.NewGuid();

        var issues = AccountHierarchyAuditService.Analyze(BookId,
        [
            new(first, second, "1000", AccountType.Asset),
            new(second, first, "1100", AccountType.Asset),
            new(root, null, "9000", AccountType.Asset)
        ]);

        Assert.Equal(2, issues.Count(issue =>
            issue.Kind == AccountHierarchyAuditIssueKind.Cycle));
        Assert.DoesNotContain(issues, issue => issue.AccountId == root);
    }
}
