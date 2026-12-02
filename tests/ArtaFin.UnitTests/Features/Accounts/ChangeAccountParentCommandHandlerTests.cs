using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.ChangeAccountParent;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.Accounts;

public sealed class ChangeAccountParentCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_WhenValidParentIsSelected_AssignsParentAndSaves()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var parent = CreateAccount(book.Id, "1000");
        var child = CreateAccount(book.Id, "1100");
        var accounts = new FakeAccountRepository(child, [parent, child]);
        var unitOfWork = new FakeUnitOfWork();
        var handler = CreateHandler(ownerId, book, accounts, unitOfWork);

        var result = await handler.Handle(
            new ChangeAccountParentCommand(book.Id, child.Id, parent.Id, "Correct hierarchy"),
            CancellationToken.None);

        Assert.True(result);
        Assert.Equal(parent.Id, child.ParentAccountId);
        Assert.Equal(1, unitOfWork.TransactionCalls);
        Assert.Equal(1, unitOfWork.HierarchyLockCalls);
        Assert.Equal(1, unitOfWork.SaveChangesCalls);
        Assert.Single(accounts.HierarchyChanges);
        Assert.Equal("Correct hierarchy", accounts.HierarchyChanges[0].Reason);
    }

    [Theory]
    [InlineData(FinancialBookRole.Accountant, true)]
    [InlineData(FinancialBookRole.Auditor, false)]
    [InlineData(FinancialBookRole.Viewer, false)]
    public async Task Handle_WhenCallerIsBookMember_EnforcesHierarchyRole(
        FinancialBookRole role, bool allowed)
    {
        var ownerId = Guid.NewGuid();
        var memberUserId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var parent = CreateAccount(book.Id, "1000");
        var child = CreateAccount(book.Id, "1100");
        var member = FinancialBookMember.Grant(
            Guid.NewGuid(), book.Id, memberUserId, role, Now);
        var accounts = new FakeAccountRepository(child, [parent, child]);
        var unitOfWork = new FakeUnitOfWork();
        var handler = CreateHandler(memberUserId, book, accounts, unitOfWork, member);

        if (allowed)
        {
            var result = await handler.Handle(
                new ChangeAccountParentCommand(book.Id, child.Id, parent.Id, "Update hierarchy"),
                CancellationToken.None);
            Assert.True(result);
            Assert.Equal(parent.Id, child.ParentAccountId);
            Assert.Single(accounts.HierarchyChanges);
        }
        else
        {
            await Assert.ThrowsAsync<FinancialBookAccessDeniedException>(() => handler.Handle(
                new ChangeAccountParentCommand(book.Id, child.Id, parent.Id, "Update hierarchy"),
                CancellationToken.None));
            Assert.Null(child.ParentAccountId);
            Assert.Empty(accounts.HierarchyChanges);
            Assert.Equal(0, unitOfWork.TransactionCalls);
        }
    }

    [Fact]
    public async Task Handle_WhenParentIsNull_RemovesExistingParent()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var parent = CreateAccount(book.Id, "1000");
        var child = CreateAccount(book.Id, "1100");
        child.ChangeParent(parent, [parent.Id]);
        var accounts = new FakeAccountRepository(child, [parent, child]);
        var unitOfWork = new FakeUnitOfWork();
        var handler = CreateHandler(ownerId, book, accounts, unitOfWork);

        var result = await handler.Handle(
            new ChangeAccountParentCommand(book.Id, child.Id, null, "Detach account"),
            CancellationToken.None);

        Assert.True(result);
        Assert.Null(child.ParentAccountId);
        Assert.Equal(1, unitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_WhenAccountHasPostedJournalEntries_RejectsParentChange()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var parent = CreateAccount(book.Id, "1000");
        var child = CreateAccount(book.Id, "1100");
        var accounts = new FakeAccountRepository(child, [parent, child], hasPostedEntries: true);
        var unitOfWork = new FakeUnitOfWork();
        var handler = CreateHandler(ownerId, book, accounts, unitOfWork);

        await Assert.ThrowsAsync<AccountHierarchyChangeNotAllowedException>(() => handler.Handle(
            new ChangeAccountParentCommand(book.Id, child.Id, parent.Id, "Reclassify account"),
            CancellationToken.None));

        Assert.Null(child.ParentAccountId);
        Assert.Empty(accounts.HierarchyChanges);
        Assert.Equal(0, unitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_WhenSelectedParentIsDescendant_RejectsCycle()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var child = CreateAccount(book.Id, "1000");
        var descendant = CreateAccount(book.Id, "1100");
        descendant.ChangeParent(child, [child.Id]);
        var accounts = new FakeAccountRepository(child, [child, descendant]);
        var unitOfWork = new FakeUnitOfWork();
        var handler = CreateHandler(ownerId, book, accounts, unitOfWork);

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new ChangeAccountParentCommand(book.Id, child.Id, descendant.Id, "Invalid cycle"),
            CancellationToken.None));

        Assert.Null(child.ParentAccountId);
        Assert.Equal(0, unitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_WhenParentIsNotInFinancialBook_RejectsRequest()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var child = CreateAccount(book.Id, "1000");
        var foreignParent = CreateAccount(Guid.NewGuid(), "2000");
        var accounts = new FakeAccountRepository(child, [child]);
        var unitOfWork = new FakeUnitOfWork();
        var handler = CreateHandler(ownerId, book, accounts, unitOfWork);

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new ChangeAccountParentCommand(book.Id, child.Id, foreignParent.Id, "Invalid foreign parent"),
            CancellationToken.None));

        Assert.Null(child.ParentAccountId);
        Assert.Equal(0, unitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_WhenAccountDoesNotExist_ReturnsFalseWithoutSaving()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var accounts = new FakeAccountRepository(null, []);
        var unitOfWork = new FakeUnitOfWork();
        var handler = CreateHandler(ownerId, book, accounts, unitOfWork);

        var result = await handler.Handle(
            new ChangeAccountParentCommand(book.Id, Guid.NewGuid(), null, "Missing account"),
            CancellationToken.None);

        Assert.False(result);
        Assert.Equal(0, unitOfWork.SaveChangesCalls);
    }

    private static FinancialBook CreateBook(Guid ownerId) =>
        FinancialBook.Create(Guid.NewGuid(), ownerId, "Test book", "IRR", Now);

    private static Account CreateAccount(Guid bookId, string code) =>
        Account.Create(Guid.NewGuid(), bookId, code, $"Account {code}", AccountType.Asset, Now);

    private static ChangeAccountParentCommandHandler CreateHandler(
        Guid userId,
        FinancialBook book,
        FakeAccountRepository accounts,
        FakeUnitOfWork unitOfWork,
        FinancialBookMember? member = null) =>
        new(new FakeCurrentUser(userId), new FakeFinancialBookRepository(book, member),
            accounts, unitOfWork, new FixedTimeProvider(Now));

    private sealed class FakeCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId { get; } = userId;
    }

    private sealed class FakeFinancialBookRepository(FinancialBook book, FinancialBookMember? member = null) : IFinancialBookRepository
    {
        public Task<FinancialBook?> GetByIdAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<FinancialBook?>(book.Id == id ? book : null);

        public Task<FinancialBookMember?> GetMemberAsync(Guid bookId, Guid userId, CancellationToken ct) =>
            Task.FromResult<FinancialBookMember?>(member is not null && member.FinancialBookId == bookId && member.UserId == userId ? member : null);

        public Task<FinancialBookMember?> GetMemberByIdAsync(Guid bookId, Guid membershipId, CancellationToken ct) =>
            Task.FromResult<FinancialBookMember?>(null);

        public Task<IReadOnlyList<FinancialBookMemberSummary>> GetActiveMembersAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FinancialBookMemberSummary>>(Array.Empty<FinancialBookMemberSummary>());

        public Task AddMemberAsync(FinancialBookMember member, CancellationToken ct) =>
            throw new NotImplementedException();
    }

    private sealed class FakeAccountRepository(
        Account? child,
        IReadOnlyList<Account> hierarchy,
        bool hasPostedEntries = false) : IAccountRepository
    {
        public List<AccountHierarchyChange> HierarchyChanges { get; } = [];
        public Task<bool> HasPostedJournalEntriesAsync(Guid bookId, Guid accountId, CancellationToken ct) =>
            Task.FromResult(hasPostedEntries);
        public Task AddHierarchyChangeAsync(AccountHierarchyChange change, CancellationToken ct)
        {
            HierarchyChanges.Add(change);
            return Task.CompletedTask;
        }
        public Task<Account?> GetByIdAsync(Guid bookId, Guid accountId, CancellationToken ct) =>
            Task.FromResult<Account?>(child is not null && child.FinancialBookId == bookId && child.Id == accountId ? child : null);

        public Task<AccountReadSnapshot?> GetReadSnapshotByIdAsync(Guid bookId, Guid accountId, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<AccountReadSnapshot?> GetForUpdateAsync(Guid bookId, Guid accountId, byte[]? expected, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<bool> ExistsByCodeAsync(Guid bookId, string code, CancellationToken ct) =>
            Task.FromResult(false);

        public Task<IReadOnlyList<Account>> GetForHierarchyAsync(Guid bookId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Account>>(hierarchy.Where(account => account.FinancialBookId == bookId).ToArray());

        public Task<bool> DeleteIfUnusedAsync(Account account, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task AddAsync(Account account, CancellationToken ct) =>
            throw new NotImplementedException();
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int TransactionCalls { get; private set; }
        public int HierarchyLockCalls { get; private set; }
        public int SaveChangesCalls { get; private set; }

        public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct)
        {
            TransactionCalls++;
            await operation(ct);
        }

        public Task AcquireAccountHierarchyLockAsync(Guid bookId, CancellationToken ct)
        {
            HierarchyLockCalls++;
            return Task.CompletedTask;
        }

        public Task<int> SaveChangesAsync(CancellationToken ct)
        {
            SaveChangesCalls++;
            return Task.FromResult(1);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
