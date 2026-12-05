using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.ConfigureImpairmentAccounts;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.FixedAssets;

public sealed class ConfigureFixedAssetImpairmentAccountsCommandHandlerTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly Guid AssetId = Guid.NewGuid();
    private static readonly Guid ReserveId = Guid.NewGuid();
    private static readonly Guid ExpenseId = Guid.NewGuid();
    private static readonly Guid OtherExpenseId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_ConfiguresDedicatedAccountsAndCommits()
    {
        var fixture = new Fixture();

        var updated = await fixture.CreateHandler().HandleAsync(
            new ConfigureFixedAssetImpairmentAccountsCommand(BookId, AssetId, ReserveId, ExpenseId),
            CancellationToken.None);

        Assert.True(updated);
        Assert.Equal(ReserveId, fixture.Asset.AccumulatedImpairmentAccountId);
        Assert.Equal(ExpenseId, fixture.Asset.ImpairmentExpenseAccountId);
        Assert.Equal(1, fixture.UnitOfWork.TransactionCalls);
        Assert.Equal(1, fixture.UnitOfWork.PeriodLockCalls);
        Assert.Equal(1, fixture.UnitOfWork.SaveCalls);
    }

    [Fact]
    public async Task Handle_WhenImpairmentAlreadyExists_RejectsChangingAccountMapping()
    {
        var fixture = new Fixture();
        fixture.Assets.ImpairmentTotal = 25m;

        await Assert.ThrowsAsync<DomainException>(() => fixture.CreateHandler().HandleAsync(
            new ConfigureFixedAssetImpairmentAccountsCommand(BookId, AssetId, ReserveId, OtherExpenseId),
            CancellationToken.None));

        Assert.Null(fixture.Asset.AccumulatedImpairmentAccountId);
        Assert.Null(fixture.Asset.ImpairmentExpenseAccountId);
        Assert.Equal(0, fixture.UnitOfWork.SaveCalls);
    }

    [Fact]
    public async Task Handle_WhenAccumulatedImpairmentAccountIsNotCreditNormalAsset_RejectsWithoutSaving()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<DomainException>(() => fixture.CreateHandler().HandleAsync(
            new ConfigureFixedAssetImpairmentAccountsCommand(BookId, AssetId, OtherExpenseId, ExpenseId),
            CancellationToken.None));

        Assert.Null(fixture.Asset.AccumulatedImpairmentAccountId);
        Assert.Equal(0, fixture.UnitOfWork.SaveCalls);
        Assert.Equal(0, fixture.UnitOfWork.TransactionCalls);
    }

    [Fact]
    public async Task Handle_WhenImpairmentExpenseAccountIsNotDebitNormalExpense_RejectsWithoutSaving()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<DomainException>(() => fixture.CreateHandler().HandleAsync(
            new ConfigureFixedAssetImpairmentAccountsCommand(BookId, AssetId, ReserveId, ReserveId),
            CancellationToken.None));

        Assert.Null(fixture.Asset.ImpairmentExpenseAccountId);
        Assert.Equal(0, fixture.UnitOfWork.SaveCalls);
        Assert.Equal(0, fixture.UnitOfWork.TransactionCalls);
    }

    private sealed class Fixture
    {
        private readonly FinancialBook _book = FinancialBook.Create(
            BookId, OwnerId, "Impairment mapping tests", "USD", Now);
        private readonly Account _reserve = Account.Create(
            ReserveId, BookId, "1595", "Accumulated impairment", AccountType.Asset, Now,
            normalBalance: AccountNormalBalance.Credit);
        private readonly Account _expense = Account.Create(
            ExpenseId, BookId, "6190", "Impairment expense", AccountType.Expense, Now);
        private readonly FakeAccountRepository _accounts;
        public FixedAsset Asset { get; }
        public AssetsRepository Assets { get; } = new();
        public UnitOfWork UnitOfWork { get; } = new();

        public Fixture()
        {
            var cost = Account.Create(Guid.NewGuid(), BookId, "1500", "Equipment", AccountType.Asset, Now);
            var accumulated = Account.Create(Guid.NewGuid(), BookId, "1590", "Accumulated depreciation",
                AccountType.Asset, Now, normalBalance: AccountNormalBalance.Credit);
            var depreciationExpense = Account.Create(Guid.NewGuid(), BookId, "6100", "Depreciation expense",
                AccountType.Expense, Now);
            var otherExpense = Account.Create(OtherExpenseId, BookId, "6191", "Other impairment expense", AccountType.Expense, Now);
            _accounts = new FakeAccountRepository(_reserve, _expense, otherExpense);
            Asset = FixedAsset.Create(AssetId, BookId, "FA-MAP-001", "Equipment", "Machinery",
                new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
                100m, 10m, 36, "USD", cost.Id, accumulated.Id, depreciationExpense.Id, Now);
            Asset.Capitalize(Guid.NewGuid(), Now);
            Assets.Asset = Asset;
        }

        public ConfigureFixedAssetImpairmentAccountsCommandHandler CreateHandler() => new(
            new CurrentUser(), new BookRepository(_book), _accounts, Assets, UnitOfWork, new Clock());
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

    private sealed class AssetsRepository : IFixedAssetRepository
    {
        public FixedAsset? Asset { get; set; }
        public decimal ImpairmentTotal { get; set; }
        public Task<bool> ExistsByAssetNumberAsync(Guid bookId, string number, CancellationToken ct) => Task.FromResult(false);
        public Task AddAsync(FixedAsset asset, CancellationToken ct) => Task.CompletedTask;
        public Task AddEventAsync(FixedAssetEvent value, CancellationToken ct) => Task.CompletedTask;
        public Task<decimal> GetTotalEventAmountAsync(Guid bookId, Guid assetId, FixedAssetEventType type, CancellationToken ct) =>
            Task.FromResult(type == FixedAssetEventType.ImpairmentPosted ? ImpairmentTotal : 0m);
        public Task<FixedAsset?> GetByIdAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<FixedAsset?>(Asset);
        public Task<FixedAsset?> GetForUpdateAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<FixedAsset?>(Asset);
        public Task<IReadOnlyList<FixedAsset>> ListAsync(Guid bookId, FixedAssetStatus? status, int skip, int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<FixedAsset>>([]);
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
