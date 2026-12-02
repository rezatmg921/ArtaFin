using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.CreateDepreciationPolicy;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.FixedAssets;

public sealed class CreateFixedAssetDepreciationPolicyCommandHandlerTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Handle_CreatesFirstImmutablePolicyVersionInsideBookLock()
    {
        var fixture = new Fixture();
        var policy = await fixture.CreateHandler().Handle(
            new CreateFixedAssetDepreciationPolicyCommand(
                BookId, new DateOnly(2026, 1, 1),
                DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven),
            CancellationToken.None);

        Assert.Equal(BookId, policy.FinancialBookId);
        Assert.Equal(1, policy.Version);
        Assert.Equal(new DateOnly(2026, 1, 1), policy.EffectiveFrom);
        Assert.Same(policy, fixture.Policies.Added);
        Assert.Equal(1, fixture.UnitOfWork.TransactionCalls);
        Assert.Equal(1, fixture.UnitOfWork.PeriodLockCalls);
        Assert.Equal(1, fixture.UnitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task Handle_CreatesNextVersionOnlyWithLaterEffectiveDate()
    {
        var fixture = new Fixture();
        fixture.Policies.LatestVersion = 1;
        fixture.Policies.Policies[1] = FixedAssetDepreciationPolicy.Create(
            Guid.NewGuid(), BookId, 1, new DateOnly(2026, 1, 1),
            DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven);

        var policy = await fixture.CreateHandler().Handle(
            new CreateFixedAssetDepreciationPolicyCommand(
                BookId, new DateOnly(2026, 2, 1),
                DepreciationStartConvention.FollowingMonth, MidpointRounding.AwayFromZero),
            CancellationToken.None);

        Assert.Equal(2, policy.Version);
        Assert.Equal(1, fixture.Policies.Added!.Version);
        Assert.Equal(2, fixture.Policies.LatestVersion);
    }

    [Fact]
    public async Task Handle_WhenEffectiveDateDoesNotAdvance_RejectsWithoutSaving()
    {
        var fixture = new Fixture();
        fixture.Policies.LatestVersion = 1;
        fixture.Policies.Policies[1] = FixedAssetDepreciationPolicy.Create(
            Guid.NewGuid(), BookId, 1, new DateOnly(2026, 1, 1),
            DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven);

        await Assert.ThrowsAsync<ArgumentException>(() => fixture.CreateHandler().Handle(
            new CreateFixedAssetDepreciationPolicyCommand(
                BookId, new DateOnly(2026, 1, 1),
                DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven),
            CancellationToken.None));

        Assert.Null(fixture.Policies.Added);
        Assert.Equal(0, fixture.UnitOfWork.SaveChangesCalls);
    }

    private sealed class Fixture
    {
        private readonly FinancialBook _book = FinancialBook.Create(
            BookId, OwnerId, "Depreciation policy test", "USD", Now);
        public PolicyRepository Policies { get; } = new();
        public UnitOfWork UnitOfWork { get; } = new();

        public CreateFixedAssetDepreciationPolicyCommandHandler CreateHandler() => new(
            new CurrentUser(), new BookRepository(_book), Policies, UnitOfWork);
    }

    private sealed class CurrentUser : ICurrentUser { public Guid UserId => OwnerId; }
    private sealed class BookRepository(FinancialBook book) : IFinancialBookRepository
    {
        public Task<FinancialBook?> GetByIdAsync(Guid id, CancellationToken ct) => Task.FromResult<FinancialBook?>(id == book.Id ? book : null);
        public Task<FinancialBookMember?> GetMemberAsync(Guid id, Guid userId, CancellationToken ct) => Task.FromResult<FinancialBookMember?>(null);
        public Task<FinancialBookMember?> GetMemberByIdAsync(Guid id, Guid memberId, CancellationToken ct) => Task.FromResult<FinancialBookMember?>(null);
        public Task<IReadOnlyList<FinancialBookMemberSummary>> GetActiveMembersAsync(Guid id, CancellationToken ct) => Task.FromResult<IReadOnlyList<FinancialBookMemberSummary>>([]);
        public Task AddMemberAsync(FinancialBookMember member, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class PolicyRepository : IFixedAssetDepreciationPolicyRepository
    {
        public int LatestVersion { get; set; }
        public Dictionary<int, FixedAssetDepreciationPolicy> Policies { get; } = [];
        public FixedAssetDepreciationPolicy? Added { get; private set; }
        public Task AddAsync(FixedAssetDepreciationPolicy policy, CancellationToken ct)
        {
            Added = policy;
            Policies[policy.Version] = policy;
            LatestVersion = policy.Version;
            return Task.CompletedTask;
        }
        public Task<int> GetLatestVersionAsync(Guid bookId, CancellationToken ct) => Task.FromResult(LatestVersion);
        public Task<FixedAssetDepreciationPolicy?> GetEffectiveAsync(Guid bookId, DateOnly date, CancellationToken ct) =>
            Task.FromResult<FixedAssetDepreciationPolicy?>(Policies.Values
                .Where(p => p.FinancialBookId == bookId && p.EffectiveFrom <= date)
                .OrderByDescending(p => p.EffectiveFrom).FirstOrDefault());
        public Task<FixedAssetDepreciationPolicy?> GetByVersionAsync(Guid bookId, int version, CancellationToken ct) =>
            Task.FromResult<FixedAssetDepreciationPolicy?>(Policies.TryGetValue(version, out var value) && value.FinancialBookId == bookId ? value : null);
    }

    private sealed class UnitOfWork : IUnitOfWork
    {
        public int TransactionCalls { get; private set; }
        public int PeriodLockCalls { get; private set; }
        public int SaveChangesCalls { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken ct) { SaveChangesCalls++; return Task.FromResult(1); }
        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct) { TransactionCalls++; return operation(ct); }
        public Task AcquireFinancialBookPeriodLockAsync(Guid bookId, CancellationToken ct) { PeriodLockCalls++; return Task.CompletedTask; }
    }
}
