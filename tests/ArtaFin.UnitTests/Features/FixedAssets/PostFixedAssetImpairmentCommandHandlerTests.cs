using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.PostImpairment;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.FixedAssets;

public sealed class PostFixedAssetImpairmentCommandHandlerTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly Guid AssetId = Guid.NewGuid();
    private static readonly Guid ExpenseAccountId = Guid.NewGuid();
    private static readonly Guid AccumulatedAccountId = Guid.NewGuid();
    private static readonly Guid ImpairmentExpenseAccountId = Guid.NewGuid();
    private static readonly Guid AccumulatedImpairmentAccountId = Guid.NewGuid();
    private static readonly DateTimeOffset Now =
        new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly AccountingDate = new(2026, 11, 30);

    [Fact]
    public async Task Handle_PostsImpairmentLossAndImmutableEventInOneTransaction()
    {
        var fixture = new Fixture();
        var handler = fixture.CreateHandler();

        var journalEntryId = await handler.Handle(
            new PostFixedAssetImpairmentCommand(BookId, AssetId, 60m, AccountingDate),
            CancellationToken.None);

        var entry = Assert.IsType<JournalEntry>(fixture.JournalRepository.AddedEntry);
        Assert.Equal(entry.Id, journalEntryId);
        Assert.Equal(AccountingDate, entry.AccountingDate);
        Assert.Equal(2, entry.Lines.Count);
        Assert.Equal(ImpairmentExpenseAccountId, entry.Lines[0].AccountId);
        Assert.Equal(PostingSide.Debit, entry.Lines[0].Side);
        Assert.Equal(20m, entry.Lines[0].Amount.Amount);
        Assert.Equal(AccumulatedImpairmentAccountId, entry.Lines[1].AccountId);
        Assert.Equal(PostingSide.Credit, entry.Lines[1].Side);
        Assert.Equal(20m, entry.Lines[1].Amount.Amount);

        var assetEvent = Assert.IsType<FixedAssetEvent>(fixture.AssetRepository.AddedEvent);
        Assert.Equal(FixedAssetEventType.ImpairmentPosted, assetEvent.EventType);
        Assert.Equal(20m, assetEvent.Amount);
        Assert.Equal(entry.Id, assetEvent.JournalEntryId);
        Assert.Equal(1, fixture.UnitOfWork.TransactionCalls);
        Assert.Equal(1, fixture.UnitOfWork.PeriodLockCalls);
        Assert.Equal(1, fixture.UnitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_WhenSameAssetAndDateWasAlreadyImpaired_ReturnsOriginalJournalEntry()
    {
        var fixture = new Fixture();
        var originalJournalEntryId = Guid.NewGuid();
        fixture.AssetRepository.ExistingEvent = FixedAssetEvent.Create(
            Guid.NewGuid(), fixture.Asset, FixedAssetEventType.ImpairmentPosted,
            AccountingDate, 20m, originalJournalEntryId, OwnerId, Now);
        var handler = fixture.CreateHandler();

        var result = await handler.Handle(
            new PostFixedAssetImpairmentCommand(BookId, AssetId, 60m, AccountingDate),
            CancellationToken.None);

        Assert.Equal(originalJournalEntryId, result);
        Assert.Null(fixture.JournalRepository.AddedEntry);
        Assert.Null(fixture.AssetRepository.AddedEvent);
        Assert.Equal(0, fixture.UnitOfWork.TransactionCalls);
        Assert.Equal(0, fixture.UnitOfWork.PeriodLockCalls);
    }

    [Fact]
    public async Task Handle_WhenRecoverableAmountIsBelowResidualValue_PostsIas36Impairment()
    {
        var fixture = new Fixture();
        var result = await fixture.CreateHandler().Handle(
            new PostFixedAssetImpairmentCommand(BookId, AssetId, 9m, AccountingDate),
            CancellationToken.None);

        var entry = Assert.IsType<JournalEntry>(fixture.JournalRepository.AddedEntry);
        Assert.Equal(entry.Id, result);
        Assert.Equal(71m, entry.Lines[0].Amount.Amount);
        Assert.Equal(71m, entry.Lines[1].Amount.Amount);
        Assert.Equal(71m, fixture.AssetRepository.AddedEvent!.Amount);
        Assert.Equal(1, fixture.UnitOfWork.TransactionCalls);
        Assert.Equal(1, fixture.UnitOfWork.PeriodLockCalls);
        Assert.Equal(1, fixture.UnitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_BackdatedAssessmentAfterLaterDepreciation_RejectsWithoutPosting()
    {
        var fixture = new Fixture();
        fixture.DepreciationRepository.TotalAmounts.Enqueue(50m);
        fixture.DepreciationRepository.ThroughDateAmounts.Enqueue(20m);

        await Assert.ThrowsAsync<DomainException>(() => fixture.CreateHandler().Handle(
            new PostFixedAssetImpairmentCommand(BookId, AssetId, 60m, new DateOnly(2026, 10, 31)),
            CancellationToken.None));

        Assert.Null(fixture.JournalRepository.AddedEntry);
        Assert.Null(fixture.AssetRepository.AddedEvent);
        Assert.Equal(0, fixture.UnitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_WhenPriorImpairmentWasPartiallyReversed_AllowsNewImpairmentUsingNetBalance()
    {
        var fixture = new Fixture();
        fixture.AssetRepository.TotalImpairmentAmount = 30m;
        fixture.AssetRepository.ImpairmentAmountThroughDate = 30m;
        fixture.AssetRepository.TotalReversalAmount = 10m;
        fixture.AssetRepository.ReversalAmountThroughDate = 10m;

        var result = await fixture.CreateHandler().Handle(
            new PostFixedAssetImpairmentCommand(BookId, AssetId, 50m, AccountingDate),
            CancellationToken.None);

        var entry = Assert.IsType<JournalEntry>(fixture.JournalRepository.AddedEntry);
        Assert.Equal(entry.Id, result);
        Assert.Equal(10m, entry.Lines[0].Amount.Amount);
        Assert.Equal(10m, entry.Lines[1].Amount.Amount);
        Assert.Equal(10m, fixture.AssetRepository.AddedEvent!.Amount);
        Assert.Equal(1, fixture.UnitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_BackdatedAssessmentAfterLaterImpairmentReversal_RejectsWithoutPosting()
    {
        var fixture = new Fixture();
        fixture.AssetRepository.TotalImpairmentAmount = 30m;
        fixture.AssetRepository.ImpairmentAmountThroughDate = 30m;
        fixture.AssetRepository.TotalReversalAmount = 10m;
        fixture.AssetRepository.ReversalAmountThroughDate = 0m;

        await Assert.ThrowsAsync<DomainException>(() => fixture.CreateHandler().Handle(
            new PostFixedAssetImpairmentCommand(BookId, AssetId, 60m, AccountingDate),
            CancellationToken.None));

        Assert.Null(fixture.JournalRepository.AddedEntry);
        Assert.Null(fixture.AssetRepository.AddedEvent);
        Assert.Equal(0, fixture.UnitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_WhenCarryingAmountChangesBeforeCommit_RejectsStaleAssessment()
    {
        var fixture = new Fixture();
        fixture.DepreciationRepository.ThroughDateAmounts.Enqueue(20m);
        fixture.DepreciationRepository.ThroughDateAmounts.Enqueue(25m);
        var handler = fixture.CreateHandler();

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new PostFixedAssetImpairmentCommand(BookId, AssetId, 60m, AccountingDate),
            CancellationToken.None));

        Assert.Null(fixture.JournalRepository.AddedEntry);
        Assert.Null(fixture.AssetRepository.AddedEvent);
        Assert.Equal(1, fixture.UnitOfWork.TransactionCalls);
        Assert.Equal(1, fixture.UnitOfWork.PeriodLockCalls);
        Assert.Equal(0, fixture.UnitOfWork.SaveChangesCalls);
    }

    private sealed class Fixture
    {
        public FixedAsset Asset { get; }
        public FakeFixedAssetRepository AssetRepository { get; } = new();
        public FakeDepreciationRunRepository DepreciationRepository { get; } = new();
        public FakeJournalEntryRepository JournalRepository { get; } = new();
        public FakeUnitOfWork UnitOfWork { get; } = new();
        private readonly FinancialBook _book;
        private readonly FakeAccountRepository _accountRepository;

        public Fixture()
        {
            _book = FinancialBook.Create(BookId, OwnerId, "Impairment test", "USD", Now);
            var costAccount = Account.Create(Guid.NewGuid(), BookId, "1500", "Equipment",
                AccountType.Asset, Now);
            var accumulatedAccount = Account.Create(AccumulatedAccountId, BookId, "1590",
                "Accumulated depreciation", AccountType.Asset, Now,
                normalBalance: AccountNormalBalance.Credit);
            var expenseAccount = Account.Create(ExpenseAccountId, BookId, "6100",
                "Depreciation expense", AccountType.Expense, Now);
            var impairmentReserveAccount = Account.Create(AccumulatedImpairmentAccountId, BookId, "1595",
                "Accumulated impairment", AccountType.Asset, Now,
                normalBalance: AccountNormalBalance.Credit);
            var impairmentExpenseAccount = Account.Create(ImpairmentExpenseAccountId, BookId, "6190",
                "Impairment expense", AccountType.Expense, Now);
            _accountRepository = new FakeAccountRepository(
                [accumulatedAccount, expenseAccount, impairmentReserveAccount, impairmentExpenseAccount]);
            Asset = FixedAsset.Create(AssetId, BookId, "FA-001", "Equipment",
                "Equipment", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
                100m, 10m, 36, "USD", costAccount.Id, AccumulatedAccountId,
                ExpenseAccountId, Now, accumulatedImpairmentAccountId: AccumulatedImpairmentAccountId,
                impairmentExpenseAccountId: ImpairmentExpenseAccountId);
            Asset.Capitalize(Guid.NewGuid(), Now);
            AssetRepository.Asset = Asset;
        }

        public PostFixedAssetImpairmentCommandHandler CreateHandler() =>
            new(new TestCurrentUser(OwnerId),
                new FakeFinancialBookRepository(_book),
                _accountRepository,
                AssetRepository,
                DepreciationRepository,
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

    private sealed class FakeFinancialBookRepository(FinancialBook book)
        : IFinancialBookRepository
    {
        public Task<FinancialBook?> GetByIdAsync(Guid financialBookId, CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBook?>(financialBookId == book.Id ? book : null);

        public Task<FinancialBookMember?> GetMemberAsync(Guid financialBookId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBookMember?>(null);

        public Task<FinancialBookMember?> GetMemberByIdAsync(Guid financialBookId, Guid membershipId, CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBookMember?>(null);

        public Task<IReadOnlyList<FinancialBookMemberSummary>> GetActiveMembersAsync(Guid financialBookId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FinancialBookMemberSummary>>([]);

        public Task AddMemberAsync(FinancialBookMember member, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class FakeAccountRepository(IReadOnlyCollection<Account> accounts)
        : IAccountRepository
    {
        public Task<Account?> GetByIdAsync(Guid financialBookId, Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult(accounts.SingleOrDefault(account =>
                account.FinancialBookId == financialBookId && account.Id == accountId));

        public Task<AccountReadSnapshot?> GetReadSnapshotByIdAsync(Guid financialBookId, Guid accountId, CancellationToken cancellationToken) =>
            Task.FromResult<AccountReadSnapshot?>(null);

        public Task<AccountReadSnapshot?> GetForUpdateAsync(Guid financialBookId, Guid accountId, byte[]? expectedRowVersion, CancellationToken cancellationToken) =>
            Task.FromResult<AccountReadSnapshot?>(null);

        public Task<bool> ExistsByCodeAsync(Guid financialBookId, string normalizedCode, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<bool> DeleteIfUnusedAsync(Account account, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task AddAsync(Account account, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class FakeFixedAssetRepository : IFixedAssetRepository
    {
        public FixedAsset? Asset { get; set; }
        public FixedAssetEvent? ExistingEvent { get; set; }
        public FixedAssetEvent? AddedEvent { get; private set; }
        public decimal TotalImpairmentAmount { get; set; }
        public decimal ImpairmentAmountThroughDate { get; set; }
        public decimal TotalReversalAmount { get; set; }
        public decimal ReversalAmountThroughDate { get; set; }

        public Task<bool> ExistsByAssetNumberAsync(Guid financialBookId, string assetNumber, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task AddAsync(FixedAsset asset, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task AddEventAsync(FixedAssetEvent assetEvent, CancellationToken cancellationToken)
        {
            AddedEvent = assetEvent;
            return Task.CompletedTask;
        }

        public Task<FixedAssetEvent?> GetEventByTypeAndDateAsync(Guid financialBookId, Guid fixedAssetId, FixedAssetEventType eventType, DateOnly accountingDate, CancellationToken cancellationToken) =>
            Task.FromResult(ExistingEvent is not null &&
                ExistingEvent.FinancialBookId == financialBookId &&
                ExistingEvent.FixedAssetId == fixedAssetId &&
                ExistingEvent.EventType == eventType &&
                ExistingEvent.AccountingDate == accountingDate ? ExistingEvent : null);

        public Task<decimal> GetTotalEventAmountAsync(Guid financialBookId, Guid fixedAssetId, FixedAssetEventType eventType, CancellationToken cancellationToken) =>
            Task.FromResult(eventType switch
            {
                FixedAssetEventType.ImpairmentPosted => TotalImpairmentAmount,
                FixedAssetEventType.ImpairmentReversed => TotalReversalAmount,
                _ => 0m
            });

        public Task<decimal> GetTotalEventAmountThroughDateAsync(Guid financialBookId, Guid fixedAssetId, FixedAssetEventType eventType, DateOnly throughDate, CancellationToken cancellationToken) =>
            Task.FromResult(eventType switch
            {
                FixedAssetEventType.ImpairmentPosted => ImpairmentAmountThroughDate,
                FixedAssetEventType.ImpairmentReversed => ReversalAmountThroughDate,
                _ => 0m
            });

        public Task<FixedAsset?> GetByIdAsync(Guid financialBookId, Guid assetId, CancellationToken cancellationToken) =>
            Task.FromResult<FixedAsset?>(Asset);

        public Task<FixedAsset?> GetForUpdateAsync(Guid financialBookId, Guid assetId, CancellationToken cancellationToken) =>
            Task.FromResult<FixedAsset?>(Asset);

        public Task<IReadOnlyList<FixedAsset>> ListAsync(Guid financialBookId, FixedAssetStatus? status, int skip, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FixedAsset>>([]);
    }

    private sealed class FakeDepreciationRunRepository : IFixedAssetDepreciationRunRepository
    {
        public Queue<decimal> TotalAmounts { get; } = new();
        public Queue<decimal> ThroughDateAmounts { get; } = new();

        public Task<FixedAssetDepreciationRun?> GetByPeriodAsync(Guid financialBookId, Guid fixedAssetId, DateOnly periodStart, CancellationToken cancellationToken) =>
            Task.FromResult<FixedAssetDepreciationRun?>(null);

        public Task<decimal> GetTotalPostedAmountAsync(Guid financialBookId, Guid fixedAssetId, CancellationToken cancellationToken) =>
            Task.FromResult(TotalAmounts.Count > 0 ? TotalAmounts.Dequeue() : 20m);

        public Task<decimal> GetTotalPostedAmountThroughDateAsync(Guid financialBookId, Guid fixedAssetId, DateOnly throughDate, CancellationToken cancellationToken) =>
            Task.FromResult(ThroughDateAmounts.Count > 0 ? ThroughDateAmounts.Dequeue() : 20m);

        public Task AddAsync(FixedAssetDepreciationRun run, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class FakeJournalEntryRepository : IJournalEntryRepository
    {
        public JournalEntry? AddedEntry { get; private set; }

        public Task<JournalEntry?> GetByIdAsync(Guid financialBookId, Guid journalEntryId, CancellationToken cancellationToken) =>
            Task.FromResult<JournalEntry?>(null);

        public Task<bool> HasReversalAsync(Guid financialBookId, Guid originalJournalEntryId, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<bool> IsLinkedToObligationPaymentAsync(Guid financialBookId, Guid journalEntryId, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<bool> IsLinkedToFixedAssetEventAsync(Guid financialBookId, Guid journalEntryId, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task AddAsync(JournalEntry entry, CancellationToken cancellationToken)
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

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveChangesCalls++;
            return Task.FromResult(1);
        }

        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken)
        {
            TransactionCalls++;
            return operation(cancellationToken);
        }

        public Task AcquireFinancialBookPeriodLockAsync(Guid financialBookId, CancellationToken cancellationToken)
        {
            PeriodLockCalls++;
            return Task.CompletedTask;
        }
    }
}
