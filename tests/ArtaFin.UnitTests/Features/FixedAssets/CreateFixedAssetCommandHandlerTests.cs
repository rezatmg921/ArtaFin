using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.CreateFixedAsset;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.FixedAssets;

public sealed class CreateFixedAssetCommandHandlerTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly Guid CostId = Guid.NewGuid();
    private static readonly Guid AccumulatedId = Guid.NewGuid();
    private static readonly Guid ExpenseId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_CreatesDraftWithNormalizedAssetNumber()
    {
        var fixture = new Fixture();
        var id = await fixture.CreateHandler().HandleAsync(fixture.ValidCommand(), CancellationToken.None);

        Assert.NotEqual(Guid.Empty, id);
        Assert.Equal(id, fixture.Assets.AddedAsset!.Id);
        Assert.Equal("FA-100", fixture.Assets.AddedAsset.AssetNumber);
        Assert.Equal(FixedAssetStatus.Draft, fixture.Assets.AddedAsset.Status);
        Assert.Equal(100m, fixture.Assets.AddedAsset.AcquisitionCost);
        Assert.Equal(1, fixture.UnitOfWork.SaveCalls);
    }

    [Fact]
    public async Task Handle_WhenImpairmentAccountsAreOnlyPartiallyConfigured_RejectsCreation()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<FixedAssetAccountInvalidException>(() =>
            fixture.CreateHandler().HandleAsync(
                fixture.ValidCommand() with { AccumulatedImpairmentAccountId = Guid.NewGuid() },
                CancellationToken.None));

        Assert.Null(fixture.Assets.AddedAsset);
        Assert.Equal(0, fixture.UnitOfWork.SaveCalls);
    }

    [Fact]
    public async Task Handle_WhenAssetNumberAlreadyExists_RejectsDuplicate()
    {
        var fixture = new Fixture();
        fixture.Assets.NumberExists = true;

        await Assert.ThrowsAsync<FixedAssetNumberAlreadyExistsException>(() =>
            fixture.CreateHandler().HandleAsync(fixture.ValidCommand(), CancellationToken.None));

        Assert.Null(fixture.Assets.AddedAsset);
        Assert.Equal(0, fixture.UnitOfWork.SaveCalls);
    }

    private sealed class Fixture
    {
        private readonly FinancialBook _book = FinancialBook.Create(
            BookId, OwnerId, "Fixed asset creation tests", "USD", Now);
        private readonly FakeAccountRepository _accounts;
        public AssetsRepository Assets { get; } = new();
        public UnitOfWork UnitOfWork { get; } = new();

        public Fixture()
        {
            var cost = Account.Create(CostId, BookId, "1500", "Equipment", AccountType.Asset, Now);
            var accumulated = Account.Create(AccumulatedId, BookId, "1590", "Accumulated depreciation",
                AccountType.Asset, Now, normalBalance: AccountNormalBalance.Credit);
            var expense = Account.Create(ExpenseId, BookId, "6100", "Depreciation expense", AccountType.Expense, Now);
            _accounts = new FakeAccountRepository(cost, accumulated, expense);
        }

        public CreateFixedAssetCommand ValidCommand() => new(
            BookId, " FA-100 ", "Equipment", "Machinery",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
            100m, 10m, 36, "USD", CostId, AccumulatedId, ExpenseId);

        public CreateFixedAssetCommandHandler CreateHandler() => new(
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
        public Task<Account?> GetByIdAsync(Guid bookId, Guid accountId, CancellationToken ct) =>
            Task.FromResult(accounts.SingleOrDefault(a => a.FinancialBookId == bookId && a.Id == accountId));
        public Task<AccountReadSnapshot?> GetReadSnapshotByIdAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<AccountReadSnapshot?>(null);
        public Task<AccountReadSnapshot?> GetForUpdateAsync(Guid bookId, Guid id, byte[]? version, CancellationToken ct) => Task.FromResult<AccountReadSnapshot?>(null);
        public Task<bool> ExistsByCodeAsync(Guid bookId, string code, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> DeleteIfUnusedAsync(Account account, CancellationToken ct) => Task.FromResult(false);
        public Task AddAsync(Account account, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class AssetsRepository : IFixedAssetRepository
    {
        public bool NumberExists { get; set; }
        public FixedAsset? AddedAsset { get; private set; }
        public Task<bool> ExistsByAssetNumberAsync(Guid bookId, string number, CancellationToken ct) => Task.FromResult(NumberExists);
        public Task AddAsync(FixedAsset asset, CancellationToken ct) { AddedAsset = asset; return Task.CompletedTask; }
        public Task AddEventAsync(FixedAssetEvent value, CancellationToken ct) => Task.CompletedTask;
        public Task<FixedAsset?> GetByIdAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<FixedAsset?>(null);
        public Task<FixedAsset?> GetForUpdateAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<FixedAsset?>(null);
        public Task<IReadOnlyList<FixedAsset>> ListAsync(Guid bookId, FixedAssetStatus? status, int skip, int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<FixedAsset>>([]);
    }

    private sealed class UnitOfWork : IUnitOfWork
    {
        public int SaveCalls { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken ct) { SaveCalls++; return Task.FromResult(1); }
    }
}
