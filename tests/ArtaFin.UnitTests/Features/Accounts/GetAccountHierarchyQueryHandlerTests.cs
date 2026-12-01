using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.GetAccountHierarchy;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.Accounts;

public sealed class GetAccountHierarchyQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_BuildsNestedHierarchyUsingExplicitParentIds()
    {
        var ownerId = Guid.NewGuid();
        var book = FinancialBook.Create(Guid.NewGuid(), ownerId, "Test book", "IRR", Now);
        var root = CreateAccount(book.Id, "1");
        var child = CreateAccount(book.Id, "100");
        var grandchild = CreateAccount(book.Id, "10001");
        var unrelatedRoot = CreateAccount(book.Id, "10002");
        child.ChangeParent(root, [root.Id]);
        grandchild.ChangeParent(child, [child.Id, root.Id]);

        var handler = CreateHandler(ownerId, book, [grandchild, unrelatedRoot, child, root]);

        var result = await handler.Handle(
            new GetAccountHierarchyQuery(book.Id),
            CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal(root.Id, result[0].Id);
        Assert.Equal(0, result[0].Level);
        Assert.Single(result[0].Children);
        Assert.Equal(child.Id, result[0].Children[0].Id);
        Assert.Equal(1, result[0].Children[0].Level);
        Assert.Equal(grandchild.Id, result[0].Children[0].Children[0].Id);
        Assert.Equal(2, result[0].Children[0].Children[0].Level);
        Assert.Equal(unrelatedRoot.Id, result[1].Id);
        Assert.Equal(0, result[1].Level);
    }

    [Fact]
    public async Task Handle_DoesNotInferParentFromAccountCode()
    {
        var ownerId = Guid.NewGuid();
        var book = FinancialBook.Create(Guid.NewGuid(), ownerId, "Test book", "IRR", Now);
        var first = CreateAccount(book.Id, "10");
        var second = CreateAccount(book.Id, "1001");

        var handler = CreateHandler(ownerId, book, [first, second]);

        var result = await handler.Handle(
            new GetAccountHierarchyQuery(book.Id),
            CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.All(result, node => Assert.Empty(node.Children));
    }

    private static Account CreateAccount(Guid bookId, string code) =>
        Account.Create(Guid.NewGuid(), bookId, code, $"Account {code}", AccountType.Asset, Now);

    private static GetAccountHierarchyQueryHandler CreateHandler(
        Guid userId,
        FinancialBook book,
        IReadOnlyList<Account> accounts) =>
        new(new FakeCurrentUser(userId), new FakeFinancialBookRepository(book),
            new FakeAccountRepository(accounts), new FixedTimeProvider(Now));

    private sealed class FakeCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId { get; } = userId;
    }

    private sealed class FakeFinancialBookRepository(FinancialBook book) : IFinancialBookRepository
    {
        public Task<FinancialBook?> GetByIdAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<FinancialBook?>(book.Id == id ? book : null);

        public Task<FinancialBookMember?> GetMemberAsync(Guid bookId, Guid userId, CancellationToken ct) =>
            Task.FromResult<FinancialBookMember?>(null);

        public Task<FinancialBookMember?> GetMemberByIdAsync(Guid bookId, Guid membershipId, CancellationToken ct) =>
            Task.FromResult<FinancialBookMember?>(null);

        public Task<IReadOnlyList<FinancialBookMemberSummary>> GetActiveMembersAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FinancialBookMemberSummary>>(Array.Empty<FinancialBookMemberSummary>());

        public Task AddMemberAsync(FinancialBookMember member, CancellationToken ct) =>
            throw new NotImplementedException();
    }

    private sealed class FakeAccountRepository(IReadOnlyList<Account> accounts) : IAccountRepository
    {
        public Task<IReadOnlyList<Account>> GetForHierarchyAsync(Guid bookId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Account>>(accounts
                .Where(account => account.FinancialBookId == bookId)
                .ToArray());

        public Task<Account?> GetByIdAsync(Guid bookId, Guid accountId, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<AccountReadSnapshot?> GetReadSnapshotByIdAsync(Guid bookId, Guid accountId, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<AccountReadSnapshot?> GetForUpdateAsync(Guid bookId, Guid accountId, byte[]? expected, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<bool> ExistsByCodeAsync(Guid bookId, string code, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<bool> DeleteIfUnusedAsync(Account account, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task AddAsync(Account account, CancellationToken ct) =>
            throw new NotImplementedException();
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
