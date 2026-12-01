using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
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
        var book = CreateBook(ownerId);
        var root = CreateAccount(book.Id, "1");
        var child = CreateAccount(book.Id, "100");
        var grandchild = CreateAccount(book.Id, "10001");
        var unrelatedRoot = CreateAccount(book.Id, "10002");
        child.ChangeParent(root, [root.Id]);
        grandchild.ChangeParent(child, [child.Id, root.Id]);

        var handler = CreateHandler(ownerId, book, [grandchild, unrelatedRoot, child, root]);
        var result = await handler.Handle(new GetAccountHierarchyQuery(book.Id), CancellationToken.None);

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
        var book = CreateBook(ownerId);
        var first = CreateAccount(book.Id, "10");
        var second = CreateAccount(book.Id, "1001");
        var handler = CreateHandler(ownerId, book, [first, second]);

        var result = await handler.Handle(new GetAccountHierarchyQuery(book.Id), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.All(result, node => Assert.Empty(node.Children));
    }

    [Fact]
    public async Task Handle_SortsRootsAndSiblingsByCode()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var root = CreateAccount(book.Id, "1");
        var rootTen = CreateAccount(book.Id, "10");
        var rootTwo = CreateAccount(book.Id, "2");
        var childTen = CreateAccount(book.Id, "1-10");
        var childTwo = CreateAccount(book.Id, "1-2");
        childTen.ChangeParent(root, [root.Id]);
        childTwo.ChangeParent(root, [root.Id]);
        var handler = CreateHandler(ownerId, book, [rootTwo, childTen, rootTen, childTwo, root]);

        var result = await handler.Handle(new GetAccountHierarchyQuery(book.Id), CancellationToken.None);

        Assert.Equal(new[] { "1", "10", "2" }, result.Select(node => node.Code));
        Assert.Equal(new[] { "1-10", "1-2" }, result[0].Children.Select(node => node.Code));
    }

    [Fact]
    public async Task Handle_ReturnsEmptyRootsWhenBookHasNoAccounts()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var handler = CreateHandler(ownerId, book, []);

        var result = await handler.Handle(new GetAccountHierarchyQuery(book.Id), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task Handle_AllowsActiveFinancialBookMemberToReadHierarchy()
    {
        var ownerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var member = FinancialBookMember.Grant(Guid.NewGuid(), book.Id, memberId, FinancialBookRole.Viewer, Now);
        var account = CreateAccount(book.Id, "1000");
        var handler = CreateHandler(memberId, book, [account], member);

        var result = await handler.Handle(new GetAccountHierarchyQuery(book.Id), CancellationToken.None);

        var node = Assert.Single(result);
        Assert.Equal(account.Id, node.Id);
    }

    [Fact]
    public async Task Handle_RejectsRevokedFinancialBookMember()
    {
        var ownerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var member = FinancialBookMember.Grant(
            Guid.NewGuid(), book.Id, memberId, FinancialBookRole.Viewer, Now.AddDays(-2));
        member.Revoke(Now.AddDays(-1));
        var handler = CreateHandler(memberId, book, [], member);

        await Assert.ThrowsAsync<FinancialBookAccessDeniedException>(() =>
            handler.Handle(new GetAccountHierarchyQuery(book.Id), CancellationToken.None));
    }

    [Fact]
    public async Task Handle_RejectsMembershipThatHasNotStarted()
    {
        var ownerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var member = FinancialBookMember.Grant(
            Guid.NewGuid(), book.Id, memberId, FinancialBookRole.Viewer, Now.AddDays(1));
        var handler = CreateHandler(memberId, book, [], member);

        await Assert.ThrowsAsync<FinancialBookAccessDeniedException>(() =>
            handler.Handle(new GetAccountHierarchyQuery(book.Id), CancellationToken.None));
    }

    [Fact]
    public async Task Handle_RejectsMissingFinancialBook()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var handler = CreateHandler(ownerId, book, []);

        await Assert.ThrowsAsync<FinancialBookAccessDeniedException>(() =>
            handler.Handle(new GetAccountHierarchyQuery(Guid.NewGuid()), CancellationToken.None));
    }

    [Fact]
    public async Task Handle_RejectsEmptyFinancialBookId()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var handler = CreateHandler(ownerId, book, []);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            handler.Handle(new GetAccountHierarchyQuery(Guid.Empty), CancellationToken.None));
    }

    private static FinancialBook CreateBook(Guid ownerId) =>
        FinancialBook.Create(Guid.NewGuid(), ownerId, "Test book", "IRR", Now);

    private static Account CreateAccount(Guid bookId, string code) =>
        Account.Create(Guid.NewGuid(), bookId, code, $"Account {code}", AccountType.Asset, Now);

    private static GetAccountHierarchyQueryHandler CreateHandler(
        Guid userId,
        FinancialBook book,
        IReadOnlyList<Account> accounts,
        FinancialBookMember? member = null) =>
        new(new FakeCurrentUser(userId), new FakeFinancialBookRepository(book, member),
            new FakeAccountRepository(accounts), new FixedTimeProvider(Now));

    private sealed class FakeCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId { get; } = userId;
    }

    private sealed class FakeFinancialBookRepository(
        FinancialBook book,
        FinancialBookMember? member) : IFinancialBookRepository
    {
        public Task<FinancialBook?> GetByIdAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<FinancialBook?>(book.Id == id ? book : null);

        public Task<FinancialBookMember?> GetMemberAsync(Guid bookId, Guid userId, CancellationToken ct) =>
            Task.FromResult<FinancialBookMember?>(
                member is not null && member.FinancialBookId == bookId && member.UserId == userId
                    ? member
                    : null);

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
