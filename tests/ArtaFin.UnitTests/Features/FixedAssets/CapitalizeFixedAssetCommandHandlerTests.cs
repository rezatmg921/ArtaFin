using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.CapitalizeFixedAsset;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.FixedAssets;

public sealed class CapitalizeFixedAssetCommandHandlerTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly Guid AssetId = Guid.NewGuid();
    private static readonly Guid CostAccountId = Guid.NewGuid();
    private static readonly Guid CreditAccountId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly AccountingDate = new(2026, 11, 30);

    [Fact]
    public async Task Handle_CapitalizesAssetAndPostsBalancedJournalAndEventAtomically()
    {
        var fixture = new Fixture();

        var result = await fixture.CreateHandler().Handle(
            new CapitalizeFixedAssetCommand(BookId, AssetId, CreditAccountId, AccountingDate),
            CancellationToken.None);

        var entry = Assert.IsType<JournalEntry>(fixture.JournalRepository.AddedEntry);
        Assert.Equal(entry.Id, result);
        Assert.Equal(AccountingDate, entry.AccountingDate);
        Assert.Equal(2, entry.Lines.Count);
        Assert.Equal(CostAccountId, entry.Lines[0].AccountId);
        Assert.Equal(PostingSide.Debit, entry.Lines[0].Side);
        Assert.Equal(100m, entry.Lines[0].Amount.Amount);
        Assert.Equal(CreditAccountId, entry.Lines[1].AccountId);
        Assert.Equal(PostingSide.Credit, entry.Lines[1].Side);
        Assert.Equal(100m, entry.Lines[1].Amount.Amount);

        Assert.Equal(FixedAssetStatus.Active, fixture.Asset.Status);
        Assert.Equal(entry.Id, fixture.Asset.CapitalizationJournalEntryId);
        Assert.Equal(FixedAssetEventType.Capitalized, fixture.AssetRepository.AddedEvent!.EventType);
        Assert.Equal(entry.Id, fixture.AssetRepository.AddedEvent.JournalEntryId);
        Assert.Equal(1, fixture.UnitOfWork.TransactionCalls);
        Assert.Equal(1, fixture.UnitOfWork.PeriodLockCalls);
        Assert.Equal(1, fixture.UnitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_WhenAlreadyCapitalized_ReturnsOriginalJournalEntry()
    {
        var fixture = new Fixture();
        var originalEntryId = Guid.NewGuid();
        fixture.Asset.Capitalize(originalEntryId, Now);
        fixture.AssetRepository.ExistingCapitalization = FixedAssetEvent.Create(
            Guid.NewGuid(), fixture.Asset, FixedAssetEventType.Capitalized,
            AccountingDate, 100m, originalEntryId, OwnerId, Now);

        var result = await fixture.CreateHandler().Handle(
            new CapitalizeFixedAssetCommand(BookId, AssetId, CreditAccountId, AccountingDate),
            CancellationToken.None);

        Assert.Equal(originalEntryId, result);
        Assert.Null(fixture.JournalRepository.AddedEntry);
        Assert.Null(fixture.AssetRepository.AddedEvent);
        Assert.Equal(0, fixture.UnitOfWork.TransactionCalls);
    }

    [Fact]
    public async Task Handle_WhenAssetDoesNotExist_ReturnsNull()
    {
        var fixture = new Fixture();
        fixture.AssetRepository.Asset = null;

        var result = await fixture.CreateHandler().Handle(
            new CapitalizeFixedAssetCommand(BookId, AssetId, CreditAccountId, AccountingDate),
            CancellationToken.None);

        Assert.Null(result);
        Assert.Null(fixture.JournalRepository.AddedEntry);
        Assert.Equal(0, fixture.UnitOfWork.TransactionCalls);
    }

    private sealed class Fixture
    {
        private readonly FinancialBook _book;
        private readonly FakeAccountRepository _accounts;
        public FixedAsset Asset { get; }
        public FakeFixedAssetRepository AssetRepository { get; } = new();
        public FakeJournalEntryRepository JournalRepository { get; } = new();
        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Fixture()
        {
            _book = FinancialBook.Create(BookId, OwnerId, "Capitalization test", "USD", Now);
            var cost = Account.Create(CostAccountId, BookId, "1500", "Equipment", AccountType.Asset, Now);
            var credit = Account.Create(CreditAccountId, BookId, "2000", "Accounts payable",
                AccountType.Liability, Now, normalBalance: AccountNormalBalance.Credit);
            _accounts = new FakeAccountRepository([cost, credit]);

            Asset = FixedAsset.Create(AssetId, BookId, "FA-CAP-001", "Equipment", "Equipment",
                new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
                100m, 10m, 36, "USD", CostAccountId, Guid.NewGuid(),
                Guid.NewGuid(), Now);
            AssetRepository.Asset = Asset;
        }

        public CapitalizeFixedAssetCommandHandler CreateHandler() => new(
            new TestCurrentUser(OwnerId),
            new FakeFinancialBookRepository(_book),
            _accounts,
            AssetRepository,
            JournalRepository,
            UnitOfWork,
            new FixedTimeProvider(Now));
    }

    private sealed class TestCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId { get; } = userId;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeFinancialBookRepository(FinancialBook book) : IFinancialBookRepository
    {
        public Task<FinancialBook?> GetByIdAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<FinancialBook?>(id == book.Id ? book : null);
        public Task<FinancialBookMember?> GetMemberAsync(Guid id, Guid userId, CancellationToken ct) =>
            Task.FromResult<FinancialBookMember?>(null);
        public Task<FinancialBookMember?> GetMemberByIdAsync(Guid id, Guid memberId, CancellationToken ct) =>
            Task.FromResult<FinancialBookMember?>(null);
        public Task<IReadOnlyList<FinancialBookMemberSummary>> GetActiveMembersAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FinancialBookMemberSummary>>([]);
        public Task AddMemberAsync(FinancialBookMember member, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeAccountRepository(IReadOnlyCollection<Account> accounts) : IAccountRepository
    {
        public Task<Account?> GetByIdAsync(Guid bookId, Guid id, CancellationToken ct) =>
            Task.FromResult(accounts.SingleOrDefault(a => a.FinancialBookId == bookId && a.Id == id));
        public Task<AccountReadSnapshot?> GetReadSnapshotByIdAsync(Guid bookId, Guid id, CancellationToken ct) =>
            Task.FromResult<AccountReadSnapshot?>(null);
        public Task<AccountReadSnapshot?> GetForUpdateAsync(Guid bookId, Guid id, byte[]? version, CancellationToken ct) =>
            Task.FromResult<AccountReadSnapshot?>(null);
        public Task<bool> ExistsByCodeAsync(Guid bookId, string code, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> DeleteIfUnusedAsync(Account account, CancellationToken ct) => Task.FromResult(false);
        public Task AddAsync(Account account, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeFixedAssetRepository : IFixedAssetRepository
    {
        public FixedAsset? Asset { get; set; }
        public FixedAssetEvent? ExistingCapitalization { get; set; }
        public FixedAssetEvent? AddedEvent { get; private set; }
        public Task<bool> ExistsByAssetNumberAsync(Guid bookId, string number, CancellationToken ct) => Task.FromResult(false);
        public Task AddAsync(FixedAsset asset, CancellationToken ct) => Task.CompletedTask;
        public Task AddEventAsync(FixedAssetEvent assetEvent, CancellationToken ct)
        {
            AddedEvent = assetEvent;
            return Task.CompletedTask;
        }
        public Task<FixedAssetEvent?> GetEventByTypeAsync(Guid bookId, Guid assetId, FixedAssetEventType type, CancellationToken ct) =>
            Task.FromResult<FixedAssetEvent?>(type == FixedAssetEventType.Capitalized ? ExistingCapitalization : null);
        public Task<FixedAssetEvent?> GetEventByTypeAndDateAsync(Guid bookId, Guid assetId, FixedAssetEventType type, DateOnly date, CancellationToken ct) =>
            Task.FromResult<FixedAssetEvent?>(null);
        public Task<decimal> GetTotalEventAmountAsync(Guid bookId, Guid assetId, FixedAssetEventType type, CancellationToken ct) => Task.FromResult(0m);
        public Task<decimal> GetTotalEventAmountThroughDateAsync(Guid bookId, Guid assetId, FixedAssetEventType type, DateOnly date, CancellationToken ct) => Task.FromResult(0m);
        public Task<FixedAsset?> GetByIdAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<FixedAsset?>(Asset);
        public Task<FixedAsset?> GetForUpdateAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<FixedAsset?>(Asset);
        public Task<IReadOnlyList<FixedAsset>> ListAsync(Guid bookId, FixedAssetStatus? status, int skip, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FixedAsset>>([]);
    }

    private sealed class FakeJournalEntryRepository : IJournalEntryRepository
    {
        public JournalEntry? AddedEntry { get; private set; }
        public Task<JournalEntry?> GetByIdAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<JournalEntry?>(null);
        public Task<bool> HasReversalAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> IsLinkedToObligationPaymentAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> IsLinkedToFixedAssetEventAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult(false);
        public Task AddAsync(JournalEntry entry, CancellationToken ct)
        {
            AddedEntry = entry;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int TransactionCalls { get; private set; }
        public int PeriodLockCalls { get; private set; }
        public int SaveChangesCalls { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken ct)
        {
            SaveChangesCalls++;
            return Task.FromResult(1);
        }
        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct)
        {
            TransactionCalls++;
            return operation(ct);
        }
        public Task AcquireFinancialBookPeriodLockAsync(Guid bookId, CancellationToken ct)
        {
            PeriodLockCalls++;
            return Task.CompletedTask;
        }
    }
}
