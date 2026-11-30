using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FinancialBooks.InviteMember;
using ArtaFin.Application.Features.FinancialPeriods;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Features.FinancialPeriods;

public sealed class FinancialPeriodServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CreateAsync_WhenOwnerCreatesPeriod_PersistsIt()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var periods = new FakePeriodRepository();
        var unitOfWork = new FakeUnitOfWork();
        var service = CreateService(ownerId, book, periods, unitOfWork);

        var result = await service.CreateAsync(book.Id, "November 2026",
            new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), CancellationToken.None);

        Assert.Equal(book.Id, result.FinancialBookId);
        Assert.Equal("November 2026", result.Name);
        Assert.Equal("Open", result.Status);
        Assert.Single(periods.Periods);
        Assert.Equal(1, unitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task CreateAsync_WhenDateRangeOverlaps_RejectsWithoutSaving()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var periods = new FakePeriodRepository();
        periods.Periods.Add(FinancialPeriod.Create(Guid.NewGuid(), book.Id, "Existing",
            new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), Now));
        var unitOfWork = new FakeUnitOfWork();
        var service = CreateService(ownerId, book, periods, unitOfWork);

        await Assert.ThrowsAsync<FinancialPeriodOverlapException>(() => service.CreateAsync(
            book.Id, "Overlap", new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 31), CancellationToken.None));

        Assert.Single(periods.Periods);
        Assert.Equal(0, unitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task CreateAsync_WhenCallerIsNotOwner_Rejects()
    {
        var book = CreateBook(Guid.NewGuid());
        var periods = new FakePeriodRepository();
        var unitOfWork = new FakeUnitOfWork();
        var service = CreateService(Guid.NewGuid(), book, periods, unitOfWork);

        await Assert.ThrowsAsync<FinancialBookManagementDeniedException>(() => service.CreateAsync(
            book.Id, "November", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), CancellationToken.None));

        Assert.Empty(periods.Periods);
        Assert.Equal(0, unitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task CloseAsync_WhenOwnerClosesPeriod_AppendsAuditEvent()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var period = CreatePeriod(book.Id);
        var periods = new FakePeriodRepository(period);
        var unitOfWork = new FakeUnitOfWork();
        var service = CreateService(ownerId, book, periods, unitOfWork);

        var result = await service.CloseAsync(book.Id, period.Id, CancellationToken.None);

        Assert.Equal("Closed", result.Status);
        var audit = Assert.Single(periods.Events);
        Assert.Equal(FinancialPeriodEventType.Closed.ToString(), audit.EventType.ToString());
        Assert.Equal(ownerId, audit.PerformedByUserId);
        Assert.Equal(1, unitOfWork.SaveChangesCalls);
    }

    [Fact]
    public async Task ReopenAsync_WhenReasonProvided_ReopensAndAppendsReasonToAudit()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var period = CreatePeriod(book.Id);
        period.Close(ownerId, Now.AddMinutes(-10));
        var periods = new FakePeriodRepository(period);
        var unitOfWork = new FakeUnitOfWork();
        var service = CreateService(ownerId, book, periods, unitOfWork);

        var result = await service.ReopenAsync(book.Id, period.Id, "Correcting a late entry", CancellationToken.None);

        Assert.Equal("Open", result.Status);
        Assert.Equal("Correcting a late entry", result.ReopenReason);
        var audit = Assert.Single(periods.Events);
        Assert.Equal(FinancialPeriodEventType.Reopened, audit.EventType);
        Assert.Equal("Correcting a late entry", audit.Reason);
        Assert.Equal(1, unitOfWork.SaveChangesCalls);
    }

    private static FinancialPeriodService CreateService(Guid userId, FinancialBook book,
        FakePeriodRepository periods, FakeUnitOfWork unitOfWork) =>
        new(new FakeCurrentUser(userId), new FakeFinancialBookRepository(book), periods,
            unitOfWork, new FixedTimeProvider(Now));

    private static FinancialBook CreateBook(Guid ownerId) =>
        FinancialBook.Create(Guid.NewGuid(), ownerId, "Test book", "USD", Now);

    private static FinancialPeriod CreatePeriod(Guid bookId) =>
        FinancialPeriod.Create(Guid.NewGuid(), bookId, "November 2026",
            new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), Now);

    private sealed class FakeCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId { get; } = userId;
    }

    private sealed class FakeFinancialBookRepository(FinancialBook book) : IFinancialBookRepository
    {
        public Task<FinancialBook?> GetByIdAsync(Guid financialBookId, CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBook?>(book.Id == financialBookId ? book : null);
        public Task<FinancialBookMember?> GetMemberAsync(Guid financialBookId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBookMember?>(null);
        public Task<FinancialBookMember?> GetMemberByIdAsync(Guid financialBookId, Guid membershipId, CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBookMember?>(null);
        public Task<IReadOnlyList<FinancialBookMemberSummary>> GetActiveMembersAsync(Guid financialBookId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FinancialBookMemberSummary>>(Array.Empty<FinancialBookMemberSummary>());
        public Task AddMemberAsync(FinancialBookMember member, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakePeriodRepository(params FinancialPeriod[] initial) : IFinancialPeriodRepository
    {
        public List<FinancialPeriod> Periods { get; } = [.. initial];
        public List<FinancialPeriodEvent> Events { get; } = [];
        public Task<IReadOnlyList<FinancialPeriod>> GetAllAsync(Guid financialBookId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FinancialPeriod>>(Periods.Where(x => x.FinancialBookId == financialBookId).ToArray());
        public Task<FinancialPeriod?> GetByIdAsync(Guid financialBookId, Guid financialPeriodId, CancellationToken cancellationToken) =>
            Task.FromResult(Periods.SingleOrDefault(x => x.FinancialBookId == financialBookId && x.Id == financialPeriodId));
        public Task<FinancialPeriod?> GetByIdForUpdateAsync(Guid financialBookId, Guid financialPeriodId, CancellationToken cancellationToken) =>
            GetByIdAsync(financialBookId, financialPeriodId, cancellationToken);
        public Task<bool> HasOverlapAsync(Guid financialBookId, DateOnly startDate, DateOnly endDate, CancellationToken cancellationToken) =>
            Task.FromResult(Periods.Any(x => x.FinancialBookId == financialBookId && x.Overlaps(startDate, endDate)));
        public Task<IReadOnlyList<FinancialPeriodEvent>> GetEventsAsync(Guid financialBookId, Guid financialPeriodId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FinancialPeriodEvent>>(Events.Where(x => x.FinancialBookId == financialBookId && x.FinancialPeriodId == financialPeriodId).ToArray());
        public Task AddAsync(FinancialPeriod period, CancellationToken cancellationToken) { Periods.Add(period); return Task.CompletedTask; }
        public Task AddEventAsync(FinancialPeriodEvent periodEvent, CancellationToken cancellationToken) { Events.Add(periodEvent); return Task.CompletedTask; }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCalls { get; private set; }
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken) { SaveChangesCalls++; return Task.FromResult(1); }
        public Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken) => operation(cancellationToken);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
