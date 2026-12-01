using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Application.Features.Accounts.GetAccountHierarchyChanges;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.Accounts;

public sealed class GetAccountHierarchyChangesQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_WhenOwnerRequestsHistory_ReturnsMappedAuditRecords()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var account = CreateAccount(book.Id);
        var oldParentId = Guid.NewGuid();
        var newParentId = Guid.NewGuid();
        var changes = new[]
        {
            AccountHierarchyChange.Record(Guid.NewGuid(), book.Id, account.Id, oldParentId, newParentId,
                ownerId, Now, "  Reclassify account  "),
            AccountHierarchyChange.Record(Guid.NewGuid(), book.Id, account.Id, newParentId, null,
                ownerId, Now.AddMinutes(1), "Detach account")
        };
        var accounts = new FakeAccountRepository(account, changes);
        var handler = CreateHandler(ownerId, book, accounts);

        var result = await handler.Handle(
            new GetAccountHierarchyChangesQuery(book.Id, account.Id),
            CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(2, result.Count);
        Assert.Equal(changes[0].Id, result[0].Id);
        Assert.Equal(oldParentId, result[0].PreviousParentAccountId);
        Assert.Equal(newParentId, result[0].NewParentAccountId);
        Assert.Equal(ownerId, result[0].PerformedByUserId);
        Assert.Equal("Reclassify account", result[0].Reason);
        Assert.Equal(changes[1].Id, result[1].Id);
        Assert.Null(result[1].NewParentAccountId);
        Assert.Equal(1, accounts.HistoryReadCalls);
    }

    [Fact]
    public async Task Handle_WhenActiveMemberRequestsHistory_ReturnsRecords()
    {
        var ownerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var member = FinancialBookMember.Grant(
            Guid.NewGuid(), book.Id, memberId, FinancialBookRole.Viewer, Now.AddDays(-1));
        var account = CreateAccount(book.Id);
        var handler = CreateHandler(memberId, book,
            new FakeAccountRepository(account, []), member);

        var result = await handler.Handle(
            new GetAccountHierarchyChangesQuery(book.Id, account.Id),
            CancellationToken.None);

        Assert.NotNull(result);
        Assert.Empty(result);
    }

    [Fact]
    public async Task Handle_WhenMembershipIsRevoked_RejectsAccessBeforeReadingHistory()
    {
        var ownerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var member = FinancialBookMember.Grant(
            Guid.NewGuid(), book.Id, memberId, FinancialBookRole.Viewer, Now.AddDays(-2));
        member.Revoke(Now.AddDays(-1));
        var account = CreateAccount(book.Id);
        var accounts = new FakeAccountRepository(account, []);
        var handler = CreateHandler(memberId, book, accounts, member);

        await Assert.ThrowsAsync<FinancialBookAccessDeniedException>(() =>
            handler.Handle(new GetAccountHierarchyChangesQuery(book.Id, account.Id), CancellationToken.None));

        Assert.Equal(0, accounts.HistoryReadCalls);
    }

    [Fact]
    public async Task Handle_WhenBookDoesNotExist_RejectsAccess()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var accounts = new FakeAccountRepository(null, []);
        var handler = CreateHandler(ownerId, book, accounts);

        await Assert.ThrowsAsync<FinancialBookAccessDeniedException>(() =>
            handler.Handle(new GetAccountHierarchyChangesQuery(Guid.NewGuid(), Guid.NewGuid()), CancellationToken.None));

        Assert.Equal(0, accounts.HistoryReadCalls);
    }

    [Fact]
    public async Task Handle_WhenAccountDoesNotExist_ReturnsNull()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var accounts = new FakeAccountRepository(null, []);
        var handler = CreateHandler(ownerId, book, accounts);

        var result = await handler.Handle(
            new GetAccountHierarchyChangesQuery(book.Id, Guid.NewGuid()),
            CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(0, accounts.HistoryReadCalls);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Handle_WhenEitherIdentifierIsEmpty_ThrowsArgumentException(
        bool emptyBookId, bool emptyAccountId)
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var account = CreateAccount(book.Id);
        var handler = CreateHandler(ownerId, book, new FakeAccountRepository(account, []));

        await Assert.ThrowsAsync<ArgumentException>(() => handler.Handle(
            new GetAccountHierarchyChangesQuery(
                emptyBookId ? Guid.Empty : book.Id,
                emptyAccountId ? Guid.Empty : account.Id),
            CancellationToken.None));
    }

    private static FinancialBook CreateBook(Guid ownerId) =>
        FinancialBook.Create(Guid.NewGuid(), ownerId, "Test book", "IRR", Now);

    private static Account CreateAccount(Guid bookId) =>
        Account.Create(Guid.NewGuid(), bookId, "1000", "Cash", AccountType.Asset, Now);

    private static GetAccountHierarchyChangesQueryHandler CreateHandler(
        Guid userId,
        FinancialBook book,
        FakeAccountRepository accounts,
        FinancialBookMember? member = null) =>
        new(new FakeCurrentUser(userId), new FakeFinancialBookRepository(book, member),
            accounts, new FixedTimeProvider(Now));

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

        public Task AddMemberAsync(FinancialBookMember value, CancellationToken ct) =>
            throw new NotImplementedException();
    }

    private sealed class FakeAccountRepository(
        Account? account,
        IReadOnlyList<AccountHierarchyChange> changes) : IAccountRepository
    {
        public int HistoryReadCalls { get; private set; }

        public Task<Account?> GetByIdAsync(Guid bookId, Guid accountId, CancellationToken ct) =>
            Task.FromResult<Account?>(
                account is not null && account.FinancialBookId == bookId && account.Id == accountId
                    ? account
                    : null);

        public Task<IReadOnlyList<AccountHierarchyChange>> GetHierarchyChangesAsync(
            Guid bookId, Guid accountId, CancellationToken ct)
        {
            HistoryReadCalls++;
            return Task.FromResult<IReadOnlyList<AccountHierarchyChange>>(
                changes.Where(change => change.FinancialBookId == bookId && change.AccountId == accountId).ToArray());
        }

        public Task<AccountReadSnapshot?> GetReadSnapshotByIdAsync(Guid bookId, Guid accountId, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<AccountReadSnapshot?> GetForUpdateAsync(Guid bookId, Guid accountId, byte[]? expected, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<bool> ExistsByCodeAsync(Guid bookId, string code, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<Account>> GetForHierarchyAsync(Guid bookId, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<bool> DeleteIfUnusedAsync(Account value, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task AddAsync(Account value, CancellationToken ct) =>
            throw new NotImplementedException();
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
