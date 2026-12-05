using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.BankLoans;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Finance;

public sealed class BankLoanPaymentScheduleServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task CreateAsync_WhenOwnerCreatesSchedule_PersistsFirstDraftVersion()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var contract = CreateContract(book.Id);
        var schedules = new FakeScheduleRepository();
        var unitOfWork = new FakeUnitOfWork();
        var service = CreateService(ownerId, book, contract, schedules, unitOfWork);

        var result = await service.CreateAsync(book.Id, contract.Id, DueDates(), CancellationToken.None);

        Assert.Equal(1, result.Version);
        Assert.Equal("Draft", result.Status);
        Assert.Equal(contract.Id, result.BankLoanContractId);
        Assert.Equal(2, result.Installments.Count);
        Assert.Equal(1, result.Installments[0].InstallmentNumber);
        Assert.Single(schedules.Schedules);
        Assert.Equal(1, schedules.SaveChangesCalls);
        Assert.Equal(1, unitOfWork.TransactionCalls);
    }

    [Fact]
    public async Task CreateAsync_WhenDraftAlreadyExists_RejectsWithoutAddingAnotherVersion()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var contract = CreateContract(book.Id);
        var existing = BankLoanPaymentSchedule.Create(
            Guid.NewGuid(), contract, 1, null, ownerId, Now, DueDates());
        var schedules = new FakeScheduleRepository(existing);
        var unitOfWork = new FakeUnitOfWork();
        var service = CreateService(ownerId, book, contract, schedules, unitOfWork);

        await Assert.ThrowsAsync<BankLoanPaymentScheduleDraftAlreadyExistsException>(() =>
            service.CreateAsync(book.Id, contract.Id, DueDates(), CancellationToken.None));

        Assert.Single(schedules.Schedules);
        Assert.Equal(0, schedules.SaveChangesCalls);
        Assert.Equal(1, unitOfWork.TransactionCalls);
    }

    [Fact]
    public async Task FinalizeAsync_WhenNewDraftFollowsFinalizedSchedule_SupersedesPreviousVersion()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var contract = CreateContract(book.Id);
        var previous = BankLoanPaymentSchedule.Create(
            Guid.NewGuid(), contract, 1, null, ownerId, Now.AddDays(-2), DueDates());
        previous.Finalize(ownerId, Now.AddDays(-1));
        var schedules = new FakeScheduleRepository(previous);
        var unitOfWork = new FakeUnitOfWork();
        var service = CreateService(ownerId, book, contract, schedules, unitOfWork);

        var draft = await service.CreateAsync(book.Id, contract.Id, DueDates(), CancellationToken.None);
        var finalized = await service.FinalizeAsync(
            book.Id, contract.Id, draft.Id, CancellationToken.None);

        Assert.Equal(2, finalized.Version);
        Assert.Equal(previous.Id, finalized.SupersedesScheduleId);
        Assert.Equal("Finalized", finalized.Status);
        Assert.Equal(ownerId, finalized.FinalizedBy);
        Assert.Equal("Superseded", previous.Status.ToString());
        Assert.Equal(2, schedules.Schedules.Count);
        Assert.Equal(2, schedules.SaveChangesCalls);
    }

    [Fact]
    public async Task GetByContractAsync_WhenContractExists_ReturnsScheduleHistoryInVersionOrder()
    {
        var ownerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var contract = CreateContract(book.Id);
        var first = BankLoanPaymentSchedule.Create(
            Guid.NewGuid(), contract, 1, null, ownerId, Now.AddDays(-2), DueDates());
        first.Finalize(ownerId, Now.AddDays(-1));
        var second = BankLoanPaymentSchedule.Create(
            Guid.NewGuid(), contract, 2, first.Id, ownerId, Now, DueDates());
        var schedules = new FakeScheduleRepository(second, first);
        var service = CreateService(ownerId, book, contract, schedules, new FakeUnitOfWork());

        var result = await service.GetByContractAsync(book.Id, contract.Id, CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal(new[] { 1, 2 }, result.Select(x => x.Version));
    }

    [Fact]
    public async Task GetByContractAsync_WhenActiveViewerReadsSchedule_ReturnsScheduleHistory()
    {
        var ownerId = Guid.NewGuid();
        var viewerId = Guid.NewGuid();
        var book = CreateBook(ownerId);
        var contract = CreateContract(book.Id);
        var schedule = BankLoanPaymentSchedule.Create(
            Guid.NewGuid(), contract, 1, null, ownerId, Now, DueDates());
        var schedules = new FakeScheduleRepository(schedule);
        var member = FinancialBookMember.Grant(
            Guid.NewGuid(), book.Id, viewerId, FinancialBookRole.Viewer, Now.AddDays(-1));
        var service = CreateService(
            viewerId, book, contract, schedules, new FakeUnitOfWork(), member);

        var result = await service.GetByContractAsync(
            book.Id, contract.Id, CancellationToken.None);

        Assert.Single(result);
        Assert.Equal(schedule.Id, result[0].Id);
    }

    [Fact]
    public async Task CreateAsync_WhenCallerCannotManageBook_RejectsBeforeOpeningTransaction()
    {
        var book = CreateBook(Guid.NewGuid());
        var contract = CreateContract(book.Id);
        var schedules = new FakeScheduleRepository();
        var unitOfWork = new FakeUnitOfWork();
        var service = CreateService(Guid.NewGuid(), book, contract, schedules, unitOfWork);

        await Assert.ThrowsAsync<JournalEntryAccessDeniedException>(() =>
            service.CreateAsync(book.Id, contract.Id, DueDates(), CancellationToken.None));

        Assert.Empty(schedules.Schedules);
        Assert.Equal(0, unitOfWork.TransactionCalls);
    }

    private static BankLoanPaymentScheduleService CreateService(
        Guid userId,
        FinancialBook book,
        BankLoanContract contract,
        FakeScheduleRepository schedules,
        FakeUnitOfWork unitOfWork,
        FinancialBookMember? member = null) =>
        new(new FakeCurrentUser(userId), new FakeFinancialBookRepository(book, member),
            new FakeContractRepository(contract), schedules, unitOfWork, new FixedTimeProvider(Now));

    private static FinancialBook CreateBook(Guid ownerId) =>
        FinancialBook.Create(Guid.NewGuid(), ownerId, "Test book", "IRR", Now);

    private static BankLoanContract CreateContract(Guid bookId) =>
        BankLoanContract.Create(
            Guid.NewGuid(), bookId, Guid.NewGuid(), "LOAN-001",
            new DateOnly(2026, 1, 1), new Money(120_000m, "IRR"),
            0.24m, new DateOnly(2026, 2, 1), 2, Now);

    private static DateOnly[] DueDates() =>
        [new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 1)];

    private sealed class FakeCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId { get; } = userId;
    }

    private sealed class FakeFinancialBookRepository(
        FinancialBook book,
        FinancialBookMember? member = null) : IFinancialBookRepository
    {
        public Task<FinancialBook?> GetByIdAsync(Guid financialBookId, CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBook?>(book.Id == financialBookId ? book : null);

        public Task<FinancialBookMember?> GetMemberAsync(Guid financialBookId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBookMember?>(
                member is not null && member.FinancialBookId == financialBookId && member.UserId == userId
                    ? member
                    : null);

        public Task<FinancialBookMember?> GetMemberByIdAsync(Guid financialBookId, Guid membershipId, CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBookMember?>(null);

        public Task<IReadOnlyList<FinancialBookMemberSummary>> GetActiveMembersAsync(Guid financialBookId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FinancialBookMemberSummary>>(Array.Empty<FinancialBookMemberSummary>());

        public Task AddMemberAsync(FinancialBookMember member, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeContractRepository(BankLoanContract contract) : IBankLoanContractRepository
    {
        public Task<BankLoanContract?> GetByIdAsync(Guid financialBookId, Guid contractId, CancellationToken cancellationToken) =>
            Task.FromResult<BankLoanContract?>(
                contract.FinancialBookId == financialBookId && contract.Id == contractId ? contract : null);
    }

    private sealed class FakeScheduleRepository(params BankLoanPaymentSchedule[] initial) : IBankLoanPaymentScheduleRepository
    {
        public List<BankLoanPaymentSchedule> Schedules { get; } = [.. initial];
        public int SaveChangesCalls { get; private set; }

        public Task<BankLoanPaymentSchedule?> GetByIdAsync(
            Guid financialBookId, Guid contractId, Guid scheduleId, CancellationToken cancellationToken) =>
            Task.FromResult(Schedules.SingleOrDefault(x =>
                x.FinancialBookId == financialBookId &&
                x.BankLoanContractId == contractId &&
                x.Id == scheduleId));

        public Task<IReadOnlyList<BankLoanPaymentSchedule>> GetByContractAsync(
            Guid financialBookId, Guid contractId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<BankLoanPaymentSchedule>>(Schedules
                .Where(x => x.FinancialBookId == financialBookId && x.BankLoanContractId == contractId)
                .OrderBy(x => x.Version)
                .ToArray());

        public Task<BankLoanPaymentSchedule?> GetLatestAsync(
            Guid financialBookId, Guid contractId, CancellationToken cancellationToken) =>
            Task.FromResult(Schedules
                .Where(x => x.FinancialBookId == financialBookId && x.BankLoanContractId == contractId)
                .OrderByDescending(x => x.Version)
                .FirstOrDefault());

        public Task<BankLoanPaymentSchedule?> GetLatestFinalizedAsync(
            Guid financialBookId, Guid contractId, CancellationToken cancellationToken) =>
            Task.FromResult(Schedules
                .Where(x => x.FinancialBookId == financialBookId &&
                    x.BankLoanContractId == contractId &&
                    x.Status == BankLoanPaymentScheduleStatus.Finalized)
                .OrderByDescending(x => x.Version)
                .FirstOrDefault());

        public Task AddAsync(BankLoanPaymentSchedule schedule, CancellationToken cancellationToken)
        {
            Schedules.Add(schedule);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveChangesCalls++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public int TransactionCalls { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(0);

        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken)
        {
            TransactionCalls++;
            return operation(cancellationToken);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
