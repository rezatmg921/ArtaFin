using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Reports.GetGeneralLedgerReconciliation;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests;

public sealed class GetGeneralLedgerReconciliationQueryHandlerTests
{
    [Fact]
    public async Task Handle_ReconcilesEquityAndUnclosedNetIncome()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var from = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var book = FinancialBook.Create(bookId, ownerId, "General ledger reconciliation", "IRR", from.AddDays(-1));

        var capitalId = Guid.NewGuid();
        var drawingsId = Guid.NewGuid();
        var changesRepository = new FakeChangesInEquityReadRepository(
            new ChangesInEquitySnapshot(
            [
                EquityAccount(capitalId, "3000", "Capital", 100m, 1_000m),
                // Contra-equity accounts retain the Equity credit normal balance;
                // their debit balance is therefore presented as a negative amount.
                EquityAccount(drawingsId, "3002", "Owner drawings", 200m, 0m),
                new ChangesInEquityAccountSnapshot(
                    Guid.NewGuid(), "4000", "Sales", AccountType.Income,
                    0m, 0m, 0m, 500m, 0m, 500m,
                    0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m),
                new ChangesInEquityAccountSnapshot(
                    Guid.NewGuid(), "6000", "Rent", AccountType.Expense,
                    0m, 0m, 150m, 0m, 150m, 0m,
                    0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m)
            ],
            0m,
            350m));

        var trialBalanceRepository = new FakeTrialBalanceReadRepository(
        [
            TrialBalance(capitalId, "3000", "Capital", AccountType.Equity,
                AccountNormalBalance.Credit, 100m, 1_000m),
            TrialBalance(drawingsId, "3002", "Owner drawings", AccountType.Equity,
                AccountNormalBalance.Credit, 200m, 0m),
            TrialBalance(Guid.NewGuid(), "4000", "Sales", AccountType.Income,
                AccountNormalBalance.Credit, 0m, 500m),
            TrialBalance(Guid.NewGuid(), "6000", "Rent", AccountType.Expense,
                AccountNormalBalance.Debit, 150m, 0m)
        ]);

        var handler = CreateHandler(ownerId, book, changesRepository, trialBalanceRepository);

        var result = await handler.Handle(
            new GetGeneralLedgerReconciliationQuery(bookId, from, to),
            CancellationToken.None);

        var capital = Assert.Single(result.EquityAccounts, x => x.AccountId == capitalId);
        var drawings = Assert.Single(result.EquityAccounts, x => x.AccountId == drawingsId);

        Assert.Equal(900m, capital.ExpectedBalance);
        Assert.Equal(900m, capital.LedgerBalance);
        Assert.Equal(0m, capital.Difference);
        Assert.True(capital.IsReconciled);

        Assert.Equal(-200m, drawings.ExpectedBalance);
        Assert.Equal(-200m, drawings.LedgerBalance);
        Assert.Equal(0m, drawings.Difference);
        Assert.True(drawings.IsReconciled);

        Assert.Equal(700m, result.ExpectedEquity);
        Assert.Equal(700m, result.LedgerEquity);
        Assert.Equal(0m, result.EquityDifference);
        Assert.Equal(350m, result.ExpectedUnclosedNetIncome);
        Assert.Equal(350m, result.LedgerUnclosedNetIncome);
        Assert.Equal(0m, result.UnclosedNetIncomeDifference);
        Assert.Equal(1_050m, result.ExpectedTotalEquity);
        Assert.Equal(1_050m, result.LedgerTotalEquity);
        Assert.Equal(0m, result.TotalEquityDifference);
        Assert.True(result.IsReconciled);

        Assert.Equal(from, changesRepository.LastFrom);
        Assert.Equal(to, changesRepository.LastTo);
        Assert.Equal(to, trialBalanceRepository.LastExclusiveEnd);
    }

    [Fact]
    public async Task Handle_ReturnsDifferences_WhenEquityAndNetIncomeDoNotMatch()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var from = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var to = from.AddMonths(1);
        var book = FinancialBook.Create(bookId, ownerId, "Reconciliation differences", "IRR", from.AddDays(-1));
        var equityId = Guid.NewGuid();

        var changesRepository = new FakeChangesInEquityReadRepository(
            new ChangesInEquitySnapshot(
                [EquityAccount(equityId, "3000", "Capital", 0m, 100m)],
                0m,
                50m));
        var trialBalanceRepository = new FakeTrialBalanceReadRepository(
        [
            TrialBalance(equityId, "3000", "Capital", AccountType.Equity,
                AccountNormalBalance.Credit, 0m, 90m),
            TrialBalance(Guid.NewGuid(), "4000", "Sales", AccountType.Income,
                AccountNormalBalance.Credit, 0m, 40m)
        ]);

        var handler = CreateHandler(ownerId, book, changesRepository, trialBalanceRepository);

        var result = await handler.Handle(
            new GetGeneralLedgerReconciliationQuery(bookId, from, to),
            CancellationToken.None);

        var account = Assert.Single(result.EquityAccounts);
        Assert.Equal(10m, account.Difference);
        Assert.False(account.IsReconciled);
        Assert.Equal(10m, result.EquityDifference);
        Assert.Equal(10m, result.UnclosedNetIncomeDifference);
        Assert.Equal(20m, result.TotalEquityDifference);
        Assert.False(result.IsReconciled);
    }

    [Fact]
    public async Task Handle_RejectsInvalidPeriod_BeforeReadingRepositories()
    {
        var ownerId = Guid.NewGuid();
        var from = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var book = FinancialBook.Create(Guid.NewGuid(), ownerId, "Invalid period", "IRR", from);
        var changesRepository = new FakeChangesInEquityReadRepository(
            new ChangesInEquitySnapshot([], 0m, 0m));
        var trialBalanceRepository = new FakeTrialBalanceReadRepository([]);
        var handler = CreateHandler(ownerId, book, changesRepository, trialBalanceRepository);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            handler.Handle(
                new GetGeneralLedgerReconciliationQuery(book.Id, from, from),
                CancellationToken.None));

        Assert.Equal(0, changesRepository.CallCount);
        Assert.Equal(0, trialBalanceRepository.CallCount);
    }

    private static ChangesInEquityAccountSnapshot EquityAccount(
        Guid id,
        string code,
        string name,
        decimal closingDebits,
        decimal closingCredits) =>
        new(
            id, code, name, AccountType.Equity,
            0m, 0m, 0m, 0m, closingDebits, closingCredits,
            0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m);

    private static TrialBalanceAccountSnapshot TrialBalance(
        Guid id,
        string code,
        string name,
        AccountType type,
        AccountNormalBalance normalBalance,
        decimal debits,
        decimal credits) =>
        new(id, code, name, type, normalBalance, debits, credits);

    private static GetGeneralLedgerReconciliationQueryHandler CreateHandler(
        Guid ownerId,
        FinancialBook book,
        FakeChangesInEquityReadRepository changesRepository,
        FakeTrialBalanceReadRepository trialBalanceRepository) =>
        new(
            new TestCurrentUser(ownerId),
            new FakeFinancialBookRepository(book),
            changesRepository,
            trialBalanceRepository,
            new FakeUnitOfWork(),
            TimeProvider.System);

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken) =>
            Task.FromResult(0);

        public Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> operation,
            CancellationToken cancellationToken) =>
            operation(cancellationToken);
    }

    private sealed class TestCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId { get; } = userId;
    }

    private sealed class FakeFinancialBookRepository(FinancialBook book) : IFinancialBookRepository
    {
        public Task<FinancialBook?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBook?>(id == book.Id ? book : null);

        public Task<FinancialBookMember?> GetMemberAsync(
            Guid financialBookId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBookMember?>(null);

        public Task<FinancialBookMember?> GetMemberByIdAsync(
            Guid financialBookId, Guid membershipId, CancellationToken cancellationToken) =>
            Task.FromResult<FinancialBookMember?>(null);

        public Task<IReadOnlyList<FinancialBookMemberSummary>> GetActiveMembersAsync(
            Guid financialBookId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FinancialBookMemberSummary>>([]);

        public Task AddMemberAsync(FinancialBookMember member, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class FakeChangesInEquityReadRepository(ChangesInEquitySnapshot snapshot)
        : IChangesInEquityReadRepository
    {
        public DateTimeOffset? LastFrom { get; private set; }
        public DateTimeOffset? LastTo { get; private set; }
        public int CallCount { get; private set; }

        public Task<ChangesInEquitySnapshot> GetPeriodAsync(
            Guid financialBookId,
            DateTimeOffset from,
            DateTimeOffset to,
            CancellationToken cancellationToken)
        {
            CallCount++;
            LastFrom = from;
            LastTo = to;
            return Task.FromResult(snapshot);
        }
    }

    private sealed class FakeTrialBalanceReadRepository(
        IReadOnlyList<TrialBalanceAccountSnapshot> accounts)
        : ITrialBalanceReadRepository
    {
        public DateTimeOffset? LastExclusiveEnd { get; private set; }
        public int CallCount { get; private set; }

        public Task<IReadOnlyList<TrialBalanceAccountSnapshot>> GetAsOfAsync(
            Guid financialBookId,
            DateTimeOffset asOf,
            CancellationToken cancellationToken) =>
            Task.FromResult(accounts);

        public Task<IReadOnlyList<TrialBalanceAccountSnapshot>> GetBeforeAsync(
            Guid financialBookId,
            DateTimeOffset exclusiveEnd,
            CancellationToken cancellationToken)
        {
            CallCount++;
            LastExclusiveEnd = exclusiveEnd;
            return Task.FromResult(accounts);
        }
    }
}
