using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.FinancialBooks;

public sealed class StandardChartParentCorrectionServiceTests
{
    [Fact]
    public async Task PlanAsync_ReportsOnlyExistingAccountsWithDifferentExplicitCatalogParent()
    {
        var bookId = Guid.NewGuid();
        var wrongParent = CreateAccount(bookId, "1000");
        var expectedParent = CreateAccount(bookId, "1100");
        var child = CreateAccount(bookId, "1101");
        child.ChangeParent(wrongParent, [wrongParent.Id]);

        var repository = new FakeAccountRepository(wrongParent, expectedParent, child);
        var service = new StandardChartParentCorrectionService(
            new FakeFinancialBookRepository(bookId), repository);

        var plan = await service.PlanAsync(bookId);

        var suggestion = Assert.Single(plan.Suggestions);
        Assert.Equal(StandardChartCatalogMetadata.Version, plan.CatalogVersion);
        Assert.Equal(1, plan.FinancialBooksProcessed);
        Assert.Equal(3, plan.AccountsAudited);
        Assert.Equal("1101", suggestion.AccountCode);
        Assert.Equal(wrongParent.Id, suggestion.CurrentParentAccountId);
        Assert.Equal("1000", suggestion.CurrentParentCode);
        Assert.Equal(expectedParent.Id, suggestion.ProposedParentAccountId);
        Assert.Equal("1100", suggestion.ProposedParentCode);

        // Planning is read-only: the persisted aggregate remains unchanged.
        Assert.Equal(wrongParent.Id, child.ParentAccountId);
        Assert.Equal(3, repository.Accounts.Count);
    }

    [Fact]
    public async Task PlanAsync_DoesNotInferParentsForCatalogEntriesWithoutParentCode()
    {
        var bookId = Guid.NewGuid();
        var accounts = new[]
        {
            CreateAccount(bookId, "1201"),
            CreateAccount(bookId, "2101"),
            CreateAccount(bookId, "2102"),
            CreateAccount(bookId, "5002"),
            CreateAccount(bookId, "1510")
        };
        var service = new StandardChartParentCorrectionService(
            new FakeFinancialBookRepository(bookId),
            new FakeAccountRepository(accounts));

        var plan = await service.PlanAsync(bookId);

        Assert.Empty(plan.Suggestions);
        Assert.True(plan.IsClean);
    }

    [Fact]
    public async Task PlanAsync_FlagsProposalThatWouldCreateCycle()
    {
        var bookId = Guid.NewGuid();
        var proposedParent = CreateAccount(bookId, "1100");
        var child = CreateAccount(bookId, "1101");

        // Existing relationship makes the catalog's proposed edge 1101 -> 1100 cyclic.
        proposedParent.ChangeParent(child, [child.Id]);

        var service = new StandardChartParentCorrectionService(
            new FakeFinancialBookRepository(bookId),
            new FakeAccountRepository(proposedParent, child));

        var plan = await service.PlanAsync(bookId);

        Assert.Contains(plan.ValidationIssues, issue =>
            issue.AccountCode == "1101" &&
            issue.Code == "ProposedParentWouldCreateCycle");
        Assert.False(plan.IsValid);
    }

    [Fact]
    public async Task PlanAsync_RejectsUnknownFinancialBook()
    {
        var service = new StandardChartParentCorrectionService(
            new FakeFinancialBookRepository(Guid.NewGuid()),
            new FakeAccountRepository());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.PlanAsync(Guid.NewGuid()));
    }

    private static Account CreateAccount(Guid bookId, string code) =>
        Account.Create(Guid.NewGuid(), bookId, code, $"Account {code}",
            AccountType.Asset, DateTimeOffset.UtcNow);

    private sealed class FakeFinancialBookRepository(params Guid[] ids)
        : IFinancialBookIdReadRepository
    {
        public Task<IReadOnlyList<Guid>> GetAllIdsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(ids);
    }

    private sealed class FakeAccountRepository(params Account[] accounts) : IAccountRepository
    {
        public List<Account> Accounts { get; } = [.. accounts];

        public Task<Account?> GetByIdAsync(Guid financialBookId, Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult<Account?>(null);

        public Task<AccountReadSnapshot?> GetReadSnapshotByIdAsync(Guid financialBookId, Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult<AccountReadSnapshot?>(null);

        public Task<AccountReadSnapshot?> GetForUpdateAsync(
            Guid financialBookId, Guid accountId, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
            Task.FromResult<AccountReadSnapshot?>(null);

        public Task<bool> ExistsByCodeAsync(Guid financialBookId, string normalizedCode, CancellationToken cancellationToken) =>
            Task.FromResult(Accounts.Any(account =>
                account.FinancialBookId == financialBookId && account.Code == normalizedCode));

        public Task<IReadOnlyList<Account>> GetForHierarchyAsync(Guid financialBookId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Account>>(Accounts
                .Where(account => account.FinancialBookId == financialBookId)
                .ToArray());

        public Task<bool> DeleteIfUnusedAsync(Account account, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<bool> HasPostedJournalEntriesAsync(
            Guid financialBookId, Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task AddAsync(Account account, CancellationToken cancellationToken)
        {
            Accounts.Add(account);
            return Task.CompletedTask;
        }
    }
}
