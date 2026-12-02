using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Application.Features.FixedAssets.ReconcileFixedAssets;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests;

public sealed class FixedAssetReconciliationQueryHandlerTests
{
    [Fact]
    public async Task Handle_ReconcilesCostAndAccumulatedDepreciationUsingTheirNormalBalances()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var costAccountId = Guid.NewGuid();
        var accumulatedAccountId = Guid.NewGuid();
        var asOf = new DateOnly(2026, 12, 1);
        var book = FinancialBook.Create(bookId, ownerId, "Fixed assets", "USD",
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var data = new FixedAssetReconciliationData(
            [
                Asset(Guid.NewGuid(), "FA-001", costAccountId, accumulatedAccountId,
                    100_000m, 10_000m, null, asOf.AddMonths(-1))
            ],
            [
                Ledger(costAccountId, "1500", "Equipment", AccountNormalBalance.Debit, 100_000m, 0m),
                Ledger(accumulatedAccountId, "1590", "Accumulated depreciation",
                    AccountNormalBalance.Credit, 0m, 10_000m)
            ]);
        var handler = Handler(book, ownerId, data);

        var result = await handler.Handle(
            new FixedAssetReconciliationQuery(bookId, asOf), CancellationToken.None);

        Assert.Equal(100_000m, result.TotalCost);
        Assert.Equal(10_000m, result.TotalAccumulatedDepreciation);
        Assert.Equal(90_000m, result.NetBookValue);
        Assert.Equal(2, result.Accounts.Count);
        Assert.All(result.Accounts, row =>
        {
            Assert.Equal(0m, row.Difference);
            Assert.True(row.IsReconciled);
        });
        Assert.Equal("USD", result.Currency);
    }

    [Fact]
    public async Task Handle_ReportsDifferencesWhenSubledgerDoesNotMatchGeneralLedger()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var costAccountId = Guid.NewGuid();
        var accumulatedAccountId = Guid.NewGuid();
        var book = FinancialBook.Create(bookId, ownerId, "Fixed assets", "USD",
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var data = new FixedAssetReconciliationData(
            [Asset(Guid.NewGuid(), "FA-002", costAccountId, accumulatedAccountId,
                100_000m, 10_000m, null, null)],
            [
                Ledger(costAccountId, "1500", "Equipment", AccountNormalBalance.Debit, 98_000m, 0m),
                Ledger(accumulatedAccountId, "1590", "Accumulated depreciation",
                    AccountNormalBalance.Credit, 0m, 8_000m)
            ]);

        var result = await Handler(book, ownerId, data).Handle(
            new FixedAssetReconciliationQuery(bookId, new DateOnly(2026, 12, 1)),
            CancellationToken.None);

        Assert.Equal(2_000m, Assert.Single(result.Accounts, row => row.AccountId == costAccountId).Difference);
        Assert.Equal(2_000m, Assert.Single(result.Accounts, row => row.AccountId == accumulatedAccountId).Difference);
        Assert.All(result.Accounts, row => Assert.False(row.IsReconciled));
    }

    [Fact]
    public async Task Handle_ExcludesDisposedAssetsFromCurrentSubledgerBalances()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var costAccountId = Guid.NewGuid();
        var accumulatedAccountId = Guid.NewGuid();
        var book = FinancialBook.Create(bookId, ownerId, "Fixed assets", "USD",
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var disposalDate = new DateOnly(2026, 11, 15);
        var data = new FixedAssetReconciliationData(
            [Asset(Guid.NewGuid(), "FA-003", costAccountId, accumulatedAccountId,
                50_000m, 50_000m, disposalDate, disposalDate)],
            [
                Ledger(costAccountId, "1500", "Equipment", AccountNormalBalance.Debit, 0m, 0m),
                Ledger(accumulatedAccountId, "1590", "Accumulated depreciation",
                    AccountNormalBalance.Credit, 0m, 0m)
            ]);

        var result = await Handler(book, ownerId, data).Handle(
            new FixedAssetReconciliationQuery(bookId, new DateOnly(2026, 12, 1)),
            CancellationToken.None);

        var asset = Assert.Single(result.Assets);
        Assert.Equal(FixedAssetStatus.Disposed.ToString(), asset.Status);
        Assert.Equal(disposalDate, asset.DisposalDate);
        Assert.Equal(0m, asset.AcquisitionCost);
        Assert.Equal(0m, asset.AccumulatedDepreciation);
        Assert.Equal(0m, result.TotalCost);
        Assert.All(result.Accounts, row => Assert.True(row.IsReconciled));
    }

    [Fact]
    public async Task Handle_UsesResidualValueAsDepreciationLimit()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var costAccountId = Guid.NewGuid();
        var accumulatedAccountId = Guid.NewGuid();
        var book = FinancialBook.Create(bookId, ownerId, "Fixed assets", "USD",
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var data = new FixedAssetReconciliationData(
            [Asset(Guid.NewGuid(), "FA-004", costAccountId, accumulatedAccountId,
                100_000m, 20_000m, null, null, postedDepreciation: 95_000m)],
            [
                Ledger(costAccountId, "1500", "Equipment", AccountNormalBalance.Debit, 100_000m, 0m),
                Ledger(accumulatedAccountId, "1590", "Accumulated depreciation",
                    AccountNormalBalance.Credit, 0m, 80_000m)
            ]);

        var result = await Handler(book, ownerId, data).Handle(
            new FixedAssetReconciliationQuery(bookId, new DateOnly(2026, 12, 1)),
            CancellationToken.None);

        var asset = Assert.Single(result.Assets);
        Assert.Equal(80_000m, asset.AccumulatedDepreciation);
        Assert.Equal(20_000m, asset.NetBookValue);
        Assert.Equal(FixedAssetStatus.FullyDepreciated.ToString(), asset.Status);
    }


    [Fact]
    public async Task Handle_ReconcilesDepreciationAndImpairmentInSeparateContraAccounts()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var costAccountId = Guid.NewGuid();
        var accumulatedAccountId = Guid.NewGuid();
        var impairmentAccountId = Guid.NewGuid();
        var book = FinancialBook.Create(bookId, ownerId, "Fixed assets", "USD",
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var data = new FixedAssetReconciliationData(
            [Asset(Guid.NewGuid(), "FA-IMP-01", costAccountId, accumulatedAccountId,
                100_000m, 10_000m, null, null, postedDepreciation: 20_000m,
                accumulatedImpairmentAccountId: impairmentAccountId, postedImpairment: 15_000m)],
            [
                Ledger(costAccountId, "1500", "Equipment", AccountNormalBalance.Debit, 100_000m, 0m),
                Ledger(accumulatedAccountId, "1590", "Accumulated depreciation",
                    AccountNormalBalance.Credit, 0m, 20_000m),
                Ledger(impairmentAccountId, "1595", "Accumulated impairment",
                    AccountNormalBalance.Credit, 0m, 15_000m)
            ]);

        var result = await Handler(book, ownerId, data).Handle(
            new FixedAssetReconciliationQuery(bookId, new DateOnly(2026, 12, 1)),
            CancellationToken.None);

        var asset = Assert.Single(result.Assets);
        Assert.Equal(20_000m, asset.AccumulatedDepreciation);
        Assert.Equal(15_000m, asset.AccumulatedImpairment);
        Assert.Equal(65_000m, asset.NetBookValue);
        Assert.Equal(20_000m, result.TotalAccumulatedDepreciation);
        Assert.Equal(15_000m, result.TotalAccumulatedImpairment);
        Assert.Equal(3, result.Accounts.Count);
        Assert.All(result.Accounts, row =>
        {
            Assert.Equal(0m, row.Difference);
            Assert.True(row.IsReconciled);
        });
        Assert.Equal("AccumulatedDepreciation",
            Assert.Single(result.Accounts, row => row.AccountId == accumulatedAccountId).AccountRole);
        Assert.Equal("AccumulatedImpairment",
            Assert.Single(result.Accounts, row => row.AccountId == impairmentAccountId).AccountRole);
    }

    [Fact]
    public async Task Handle_MarksAssetFullyDepreciatedWhenDepreciationAndImpairmentExhaustBasis()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var costAccountId = Guid.NewGuid();
        var accumulatedAccountId = Guid.NewGuid();
        var impairmentAccountId = Guid.NewGuid();
        var book = FinancialBook.Create(bookId, ownerId, "Fixed assets", "USD",
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var data = new FixedAssetReconciliationData(
            [Asset(Guid.NewGuid(), "FA-IMP-02", costAccountId, accumulatedAccountId,
                100_000m, 10_000m, null, null, postedDepreciation: 75_000m,
                accumulatedImpairmentAccountId: impairmentAccountId, postedImpairment: 15_000m)],
            []);

        var result = await Handler(book, ownerId, data).Handle(
            new FixedAssetReconciliationQuery(bookId, new DateOnly(2026, 12, 1)),
            CancellationToken.None);

        Assert.Equal(FixedAssetStatus.FullyDepreciated.ToString(), Assert.Single(result.Assets).Status);
        Assert.Equal(10_000m, result.NetBookValue);
    }

    [Fact]
    public async Task Handle_RejectsAccessToAnotherOwnersBook()
    {
        var book = FinancialBook.Create(Guid.NewGuid(), Guid.NewGuid(), "Private book", "USD",
            DateTimeOffset.UtcNow);
        var handler = Handler(book, Guid.NewGuid(),
            new FixedAssetReconciliationData([], []));

        await Assert.ThrowsAsync<FinancialBookAccessDeniedException>(() =>
            handler.Handle(new FixedAssetReconciliationQuery(book.Id, new DateOnly(2026, 12, 1)),
                CancellationToken.None));
    }

    private static FixedAssetReconciliationQueryHandler Handler(
        FinancialBook book, Guid userId, FixedAssetReconciliationData data) =>
        new(new TestCurrentUser(userId), new TestFinancialBookRepository(book),
            new TestReadRepository(data), TimeProvider.System);

    private static FixedAssetReconciliationAssetData Asset(
        Guid id, string number, Guid costAccountId, Guid accumulatedAccountId,
        decimal cost, decimal residual, DateOnly? disposalDate, DateOnly? lastDepreciationDate,
        decimal? postedDepreciation = null, Guid? accumulatedImpairmentAccountId = null,
        decimal postedImpairment = 0m) =>
        new(id, number, $"Asset {number}", "USD", FixedAssetStatus.Active,
            new DateOnly(2026, 1, 1), disposalDate, cost, residual,
            costAccountId, accumulatedAccountId, postedDepreciation ?? 10_000m,
            lastDepreciationDate, accumulatedImpairmentAccountId, postedImpairment);

    private static FixedAssetReconciliationLedgerData Ledger(
        Guid accountId, string code, string name, AccountNormalBalance normalBalance,
        decimal debits, decimal credits) =>
        new(accountId, code, name, normalBalance, debits, credits);

    private sealed class TestCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId { get; } = userId;
    }

    private sealed class TestReadRepository(FixedAssetReconciliationData data)
        : IFixedAssetReconciliationReadRepository
    {
        public Task<FixedAssetReconciliationData> GetAsync(
            Guid financialBookId, DateOnly asOfDate, CancellationToken cancellationToken) =>
            Task.FromResult(data);
    }

    private sealed class TestFinancialBookRepository(FinancialBook book) : IFinancialBookRepository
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
}
