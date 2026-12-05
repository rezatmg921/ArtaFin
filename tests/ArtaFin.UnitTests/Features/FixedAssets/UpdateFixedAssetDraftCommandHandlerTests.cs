using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.UpdateFixedAsset;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.FixedAssets;

public sealed class UpdateFixedAssetDraftCommandHandlerTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly Guid AssetId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_UpdatesDraftMetadataAndSaves()
    {
        var fixture = new Fixture();
        var result = await fixture.CreateHandler().Handle(
            new UpdateFixedAssetDraftCommand(
                BookId, AssetId, "Updated machine", "Machinery", "New description", "Factory 2", "Alex"),
            CancellationToken.None);

        Assert.True(result);
        Assert.Equal("Updated machine", fixture.Asset.Name);
        Assert.Equal("Machinery", fixture.Asset.AssetClass);
        Assert.Equal("New description", fixture.Asset.Description);
        Assert.Equal("Factory 2", fixture.Asset.Location);
        Assert.Equal("Alex", fixture.Asset.Custodian);
        Assert.Equal(1, fixture.UnitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_WhenAssetIsCapitalized_RejectsMetadataChanges()
    {
        var fixture = new Fixture();
        fixture.Asset.Capitalize(Guid.NewGuid(), Now);

        await Assert.ThrowsAsync<ArtaFin.Domain.Common.DomainException>(() =>
            fixture.CreateHandler().Handle(
                new UpdateFixedAssetDraftCommand(
                    BookId, AssetId, "Updated machine", "Machinery", null, null, null),
                CancellationToken.None));

        Assert.Equal("Equipment", fixture.Asset.Name);
        Assert.Equal(0, fixture.UnitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_WhenAssetDoesNotExist_ReturnsFalse()
    {
        var fixture = new Fixture();
        fixture.Assets.Asset = null;

        var result = await fixture.CreateHandler().Handle(
            new UpdateFixedAssetDraftCommand(
                BookId, AssetId, "Updated machine", "Machinery", null, null, null),
            CancellationToken.None);

        Assert.False(result);
        Assert.Equal(0, fixture.UnitOfWork.SaveChangesCalls);
    }

    private sealed class Fixture
    {
        private readonly FinancialBook _book;
        public FixedAsset Asset { get; }
        public FakeAssetRepository Assets { get; } = new();
        public FakeUnitOfWork UnitOfWork { get; } = new();

        public Fixture()
        {
            _book = FinancialBook.Create(BookId, OwnerId, "Draft update test", "USD", Now);
            Asset = FixedAsset.Create(AssetId, BookId, "FA-UPD-001", "Equipment", "Machinery",
                new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
                100m, 10m, 36, "USD", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now);
            Assets.Asset = Asset;
        }

        public UpdateFixedAssetDraftCommandHandler CreateHandler() => new(
            new CurrentUser(), new BookRepository(_book), Assets, UnitOfWork, new Clock());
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

    private sealed class FakeAssetRepository : IFixedAssetRepository
    {
        public FixedAsset? Asset { get; set; }
        public Task<bool> ExistsByAssetNumberAsync(Guid bookId, string number, CancellationToken ct) => Task.FromResult(false);
        public Task AddAsync(FixedAsset asset, CancellationToken ct) => Task.CompletedTask;
        public Task AddEventAsync(FixedAssetEvent assetEvent, CancellationToken ct) => Task.CompletedTask;
        public Task<FixedAssetEvent?> GetEventByTypeAsync(Guid bookId, Guid assetId, FixedAssetEventType type, CancellationToken ct) => Task.FromResult<FixedAssetEvent?>(null);
        public Task<FixedAssetEvent?> GetEventByTypeAndDateAsync(Guid bookId, Guid assetId, FixedAssetEventType type, DateOnly date, CancellationToken ct) => Task.FromResult<FixedAssetEvent?>(null);
        public Task<decimal> GetTotalEventAmountAsync(Guid bookId, Guid assetId, FixedAssetEventType type, CancellationToken ct) => Task.FromResult(0m);
        public Task<decimal> GetTotalEventAmountThroughDateAsync(Guid bookId, Guid assetId, FixedAssetEventType type, DateOnly date, CancellationToken ct) => Task.FromResult(0m);
        public Task<FixedAsset?> GetByIdAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<FixedAsset?>(Asset);
        public Task<FixedAsset?> GetForUpdateAsync(Guid bookId, Guid id, CancellationToken ct) => Task.FromResult<FixedAsset?>(Asset);
        public Task<IReadOnlyList<FixedAsset>> ListAsync(Guid bookId, FixedAssetStatus? status, int skip, int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<FixedAsset>>([]);
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCalls { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken ct) { SaveChangesCalls++; return Task.FromResult(1); }
    }
}
