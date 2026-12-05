using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.PostDepreciation;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.FixedAssets;

public sealed class PostFixedAssetDepreciationCommandHandlerTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly Guid AssetId = Guid.NewGuid();
    private static readonly Guid ExpenseId = Guid.NewGuid();
    private static readonly Guid AccumulatedId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_PostsFirstScheduledPeriodAndPersistsRunAndEventAtomically()
    {
        var fixture = new Fixture();
        var result = await fixture.CreateHandler().Handle(
            new PostFixedAssetDepreciationCommand(BookId, AssetId, new DateOnly(2026, 1, 1),
                new DateOnly(2026, 1, 31)),
            CancellationToken.None);

        var entry = Assert.IsType<JournalEntry>(fixture.Journal.Added);
        Assert.Equal(entry.Id, result);
        Assert.Equal(2.5m, entry.Lines[0].Amount.Amount);
        Assert.Equal(ExpenseId, entry.Lines[0].AccountId);
        Assert.Equal(PostingSide.Debit, entry.Lines[0].Side);
        Assert.Equal(AccumulatedId, entry.Lines[1].AccountId);
        Assert.Equal(PostingSide.Credit, entry.Lines[1].Side);
        Assert.Equal(2.5m, fixture.Runs.AddedRun!.Amount);
        Assert.Equal(FixedAssetEventType.DepreciationPosted, fixture.Assets.AddedEvent!.EventType);
        Assert.Equal(2.5m, fixture.Assets.AddedEvent.Amount);
        Assert.Equal(1, fixture.UnitOfWork.TransactionCalls);
        Assert.Equal(1, fixture.UnitOfWork.PeriodLockCalls);
        Assert.Equal(1, fixture.UnitOfWork.SaveCalls);
    }

    [Fact]
    public async Task Handle_WhenAnEarlierPeriodIsMissing_RejectsOutOfOrderPosting()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<DomainException>(() => fixture.CreateHandler().Handle(
            new PostFixedAssetDepreciationCommand(BookId, AssetId, new DateOnly(2026, 2, 1),
                new DateOnly(2026, 2, 28)),
            CancellationToken.None));

        Assert.Null(fixture.Journal.Added);
        Assert.Null(fixture.Runs.AddedRun);
        Assert.Null(fixture.Assets.AddedEvent);
        Assert.Equal(0, fixture.UnitOfWork.SaveCalls);
    }

    [Fact]
    public async Task Handle_AllowsMissingEarlierPeriodsWithZeroDepreciationAfterImpairmentAndResumesAfterReversal()
    {
        var fixture = new Fixture();
        fixture.Assets.FutureImpairmentAmount = 90m;
        fixture.Assets.ImpairmentThroughDate = 90m;
        fixture.Assets.ImpairmentEffectiveDate = new DateOnly(2026, 1, 1);
        fixture.Assets.ReversalTotal = 80m;
        fixture.Assets.ReversalThroughDate = 80m;
        fixture.Assets.ReversalEffectiveDate = new DateOnly(2026, 3, 15);
        fixture.MarkJanuaryDepreciationPosted();

        var result = await fixture.CreateHandler().Handle(
            new PostFixedAssetDepreciationCommand(BookId, AssetId, new DateOnly(2026, 4, 1),
                new DateOnly(2026, 4, 30)),
            CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(2.35m, fixture.Journal.Added!.Lines[0].Amount.Amount);
        Assert.Equal(2.35m, fixture.Runs.AddedRun!.Amount);
        Assert.Equal(1, fixture.UnitOfWork.SaveCalls);
    }

    [Fact]
    public async Task Handle_WhenCurrentPeriodHasNoDepreciableAmount_ReturnsWithoutPostingJournal()
    {
        var fixture = new Fixture();
        fixture.Assets.FutureImpairmentAmount = 90m;
        fixture.Assets.ImpairmentThroughDate = 90m;
        fixture.Assets.ImpairmentEffectiveDate = new DateOnly(2026, 1, 1);
        fixture.MarkJanuaryDepreciationPosted();

        var result = await fixture.CreateHandler().Handle(
            new PostFixedAssetDepreciationCommand(BookId, AssetId, new DateOnly(2026, 2, 1),
                new DateOnly(2026, 2, 28)),
            CancellationToken.None);

        Assert.Null(result);
        Assert.Null(fixture.Journal.Added);
        Assert.Null(fixture.Runs.AddedRun);
        Assert.Null(fixture.Assets.AddedEvent);
        Assert.Equal(0, fixture.UnitOfWork.SaveCalls);
        Assert.Equal(1, fixture.UnitOfWork.TransactionCalls);
        Assert.Equal(1, fixture.UnitOfWork.PeriodLockCalls);
    }

    [Fact]
    public async Task Handle_WhenLaterImpairmentExists_RejectsEarlierDepreciationPosting()
    {
        var fixture = new Fixture();
        fixture.Assets.FutureImpairmentAmount = 10m;

        await Assert.ThrowsAsync<DomainException>(() => fixture.CreateHandler().Handle(
            new PostFixedAssetDepreciationCommand(BookId, AssetId, new DateOnly(2026, 1, 1),
                new DateOnly(2026, 1, 15)),
            CancellationToken.None));

        Assert.Null(fixture.Journal.Added);
        Assert.Null(fixture.Runs.AddedRun);
        Assert.Equal(0, fixture.UnitOfWork.SaveCalls);
    }

    [Fact]
    public async Task Handle_WhenPeriodWasAlreadyPosted_ReturnsOriginalJournalEntry()
    {
        var fixture = new Fixture();
        var originalEntryId = Guid.NewGuid();
        var policy = fixture.Policy;
        var period = new FixedAssetDepreciationPeriod(1, new DateOnly(2026, 1, 1),
            new Money(2.5m, "USD"), policy.Id, policy.Version);
        fixture.Runs.ExistingRun = FixedAssetDepreciationRun.Create(
            Guid.NewGuid(), fixture.Asset, period, new DateOnly(2026, 1, 31),
            originalEntryId, OwnerId, Now);

        var result = await fixture.CreateHandler().Handle(
            new PostFixedAssetDepreciationCommand(BookId, AssetId, new DateOnly(2026, 1, 1),
                new DateOnly(2026, 1, 31)),
            CancellationToken.None);

        Assert.Equal(originalEntryId, result);
        Assert.Null(fixture.Journal.Added);
        Assert.Null(fixture.Runs.AddedRun);
        Assert.Equal(0, fixture.UnitOfWork.TransactionCalls);
    }

    private sealed class Fixture
    {
        private readonly FinancialBook _book;
        private readonly FakeAccountRepository _accounts;
        public FixedAsset Asset { get; }
        public FixedAssetDepreciationPolicy Policy { get; }
        public AssetsRepository Assets { get; } = new();
        public RunsRepository Runs { get; } = new();
        public JournalRepository Journal { get; } = new();
        public UnitOfWork UnitOfWork { get; } = new();

        public Fixture()
        {
            _book = FinancialBook.Create(BookId, OwnerId, "Depreciation tests", "USD", Now);
            var cost = Account.Create(Guid.NewGuid(), BookId, "1500", "Equipment", AccountType.Asset, Now);
            var accumulated = Account.Create(AccumulatedId, BookId, "1590", "Accumulated depreciation",
                AccountType.Asset, Now, normalBalance: AccountNormalBalance.Credit);
            var expense = Account.Create(ExpenseId, BookId, "6100", "Depreciation expense",
                AccountType.Expense, Now);
            _accounts = new FakeAccountRepository(accumulated, expense);
            Asset = FixedAsset.Create(AssetId, BookId, "FA-DEP-001", "Equipment", "Equipment",
                new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), 100m, 10m, 36, "USD",
                cost.Id, AccumulatedId, ExpenseId, Now);
            Asset.Capitalize(Guid.NewGuid(), Now);
            Assets.Asset = Asset;
            Policy = FixedAssetDepreciationPolicy.Create(Guid.NewGuid(), BookId, 1,
                new DateOnly(2026, 1, 1), DepreciationStartConvention.InServiceMonth,
                MidpointRounding.ToEven);
        }

        public void MarkJanuaryDepreciationPosted()
        {
            var period = new FixedAssetDepreciationPeriod(1, new DateOnly(2026, 1, 1),
                new Money(2.5m, "USD"), Policy.Id, Policy.Version);
            Runs.ExistingRun = FixedAssetDepreciationRun.Create(
                Guid.NewGuid(), Asset, period, new DateOnly(2026, 1, 31),
                Guid.NewGuid(), OwnerId, Now);
            Runs.TotalPostedAmount = 2.5m;
            Runs.DepreciationEffectiveDate = new DateOnly(2026, 1, 1);
        }

        public PostFixedAssetDepreciationCommandHandler CreateHandler() => new(
            new CurrentUser(), new BookRepository(_book), _accounts, Assets,
            new PolicyRepository(Policy), Runs, Journal, UnitOfWork, new Clock());
    }

    private sealed class CurrentUser : ICurrentUser { public Guid UserId => OwnerId; }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }

    private sealed class BookRepository(FinancialBook book) : IFinancialBookRepository
    {
        public Task<FinancialBook?> GetByIdAsync(Guid id, CancellationToken ct) => Task.FromResult<FinancialBook?>(id == book.Id ? book : null);
        public Task<FinancialBookMember?> GetMemberAsync(Guid id, Guid userId, CancellationToken ct) => Task.FromResult<FinancialBookMember?>(null);
        public Task<FinancialBookMember?> GetMemberByIdAsync(Guid id, Guid memberId, CancellationToken ct) => Task.FromResult<FinancialBookMember?>(null);
        public Task<IReadOnlyList<FinancialBookMemberSummary>> GetActiveMembersAsync(Guid id, CancellationToken ct) => Task.FromResult<IReadOnlyList<FinancialBookMemberSummary>>([]);
        public Task AddMemberAsync(FinancialBookMember member, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeAccountRepository(params Account[] accounts) : IAccountRepository
    {
        public Task<Account?> GetByIdAsync(Guid bookId, Guid id, CancellationToken ct) =>
            Task.FromResult(accounts.SingleOrDefault(a => a.FinancialBookId == bookId && a.Id == id));
        public Task<AccountReadSnapshot?> GetReadSnapshotByIdAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<AccountReadSnapshot?>(null);
        public Task<AccountReadSnapshot?> GetForUpdateAsync(Guid bookId, Guid id, byte[]? version, CancellationToken ct) => Task.FromResult<AccountReadSnapshot?>(null);
        public Task<bool> ExistsByCodeAsync(Guid bookId, string code, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> DeleteIfUnusedAsync(Account account, CancellationToken ct) => Task.FromResult(false);
        public Task AddAsync(Account account, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class PolicyRepository(FixedAssetDepreciationPolicy policy) : IFixedAssetDepreciationPolicyRepository
    {
        public Task AddAsync(FixedAssetDepreciationPolicy value, CancellationToken ct) => Task.CompletedTask;
        public Task<int> GetLatestVersionAsync(Guid bookId, CancellationToken ct) => Task.FromResult(1);
        public Task<FixedAssetDepreciationPolicy?> GetEffectiveAsync(Guid bookId, DateOnly date, CancellationToken ct) =>
            Task.FromResult<FixedAssetDepreciationPolicy?>(bookId == policy.FinancialBookId && date >= policy.EffectiveFrom ? policy : null);
        public Task<FixedAssetDepreciationPolicy?> GetByVersionAsync(Guid bookId, int version, CancellationToken ct) =>
            Task.FromResult<FixedAssetDepreciationPolicy?>(version == policy.Version ? policy : null);
    }

    private sealed class AssetsRepository : IFixedAssetRepository
    {
        public FixedAsset? Asset { get; set; }
        public FixedAssetEvent? AddedEvent { get; private set; }
        public decimal FutureImpairmentAmount { get; set; }
        public decimal ImpairmentThroughDate { get; set; }
        public decimal ReversalTotal { get; set; }
        public decimal ReversalThroughDate { get; set; }
        public DateOnly ReversalEffectiveDate { get; set; } = DateOnly.MaxValue;
        public DateOnly ImpairmentEffectiveDate { get; set; } = DateOnly.MinValue;
        public Task<bool> ExistsByAssetNumberAsync(Guid bookId, string number, CancellationToken ct) => Task.FromResult(false);
        public Task AddAsync(FixedAsset asset, CancellationToken ct) => Task.CompletedTask;
        public Task AddEventAsync(FixedAssetEvent value, CancellationToken ct) { AddedEvent = value; return Task.CompletedTask; }
        public Task<FixedAssetEvent?> GetEventByTypeAsync(Guid bookId, Guid assetId, FixedAssetEventType type, CancellationToken ct) => Task.FromResult<FixedAssetEvent?>(null);
        public Task<FixedAssetEvent?> GetEventByTypeAndDateAsync(Guid bookId, Guid assetId, FixedAssetEventType type, DateOnly date, CancellationToken ct) => Task.FromResult<FixedAssetEvent?>(null);
        public Task<decimal> GetTotalEventAmountAsync(Guid bookId, Guid assetId, FixedAssetEventType type, CancellationToken ct) =>
            Task.FromResult(type == FixedAssetEventType.ImpairmentPosted ? FutureImpairmentAmount :
                type == FixedAssetEventType.ImpairmentReversed ? ReversalTotal : 0m);
        public Task<decimal> GetTotalEventAmountThroughDateAsync(Guid bookId, Guid assetId, FixedAssetEventType type, DateOnly date, CancellationToken ct) =>
            Task.FromResult(type == FixedAssetEventType.ImpairmentPosted && date >= ImpairmentEffectiveDate ? ImpairmentThroughDate :
                type == FixedAssetEventType.ImpairmentReversed && date >= ReversalEffectiveDate ? ReversalThroughDate : 0m);
        public Task<FixedAsset?> GetByIdAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<FixedAsset?>(Asset);
        public Task<FixedAsset?> GetForUpdateAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<FixedAsset?>(Asset);
        public Task<IReadOnlyList<FixedAsset>> ListAsync(Guid bookId, FixedAssetStatus? status, int skip, int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<FixedAsset>>([]);
    }

    private sealed class RunsRepository : IFixedAssetDepreciationRunRepository
    {
        public FixedAssetDepreciationRun? ExistingRun { get; set; }
        public FixedAssetDepreciationRun? AddedRun { get; private set; }
        public decimal TotalPostedAmount { get; set; }
        public DateOnly DepreciationEffectiveDate { get; set; } = DateOnly.MinValue;
        public Task<FixedAssetDepreciationRun?> GetByPeriodAsync(Guid bookId, Guid assetId, DateOnly period, CancellationToken ct) =>
            Task.FromResult(ExistingRun is not null && ExistingRun.PeriodStart == period ? ExistingRun : null);
        public Task<decimal> GetTotalPostedAmountAsync(Guid bookId, Guid assetId, CancellationToken ct) => Task.FromResult(TotalPostedAmount);
        public Task<decimal> GetTotalPostedAmountThroughDateAsync(Guid bookId, Guid assetId, DateOnly date, CancellationToken ct) =>
            Task.FromResult(date >= DepreciationEffectiveDate ? TotalPostedAmount : 0m);
        public Task AddAsync(FixedAssetDepreciationRun run, CancellationToken ct) { AddedRun = run; return Task.CompletedTask; }
    }

    private sealed class JournalRepository : IJournalEntryRepository
    {
        public JournalEntry? Added { get; private set; }
        public Task<JournalEntry?> GetByIdAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<JournalEntry?>(null);
        public Task<bool> HasReversalAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> IsLinkedToObligationPaymentAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> IsLinkedToFixedAssetEventAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult(false);
        public Task AddAsync(JournalEntry entry, CancellationToken ct) { Added = entry; return Task.CompletedTask; }
    }

    private sealed class UnitOfWork : IUnitOfWork
    {
        public int TransactionCalls { get; private set; }
        public int PeriodLockCalls { get; private set; }
        public int SaveCalls { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken ct) { SaveCalls++; return Task.FromResult(1); }
        public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct) { TransactionCalls++; await operation(ct); }
        public Task AcquireFinancialBookPeriodLockAsync(Guid bookId, CancellationToken ct) { PeriodLockCalls++; return Task.CompletedTask; }
    }
}
