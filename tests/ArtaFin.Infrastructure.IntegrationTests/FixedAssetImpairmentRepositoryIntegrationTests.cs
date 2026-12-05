using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Domain.Finance;
using ArtaFin.Infrastructure;
using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ArtaFin.Infrastructure.IntegrationTests;

public sealed class FixedAssetImpairmentRepositoryIntegrationTests : IAsyncLifetime
{
    private readonly string _connectionString;
    private readonly DbContextOptions<ArtaFinDbContext> _options;

    public FixedAssetImpairmentRepositoryIntegrationTests()
    {
        _connectionString = IntegrationTestDatabase.GetConnectionString();
        _options = new DbContextOptionsBuilder<ArtaFinDbContext>()
            .UseSqlServer(_connectionString)
            .Options;
    }

    public async Task InitializeAsync()
    {
        await using var context = new ArtaFinDbContext(_options);
        await context.Database.MigrateAsync();
    }

    [Fact]
    public async Task ImpairmentEventQueries_AreScopedByBookAssetTypeAndAccountingDate()
    {
        var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var costAccountId = Guid.NewGuid();
        var accumulatedAccountId = Guid.NewGuid();
        var expenseAccountId = Guid.NewGuid();
        var impairmentExpenseAccountId = Guid.NewGuid();
        var accumulatedImpairmentAccountId = Guid.NewGuid();
        var cashAccountId = Guid.NewGuid();
        var capitalizationEntryId = Guid.NewGuid();
        var firstImpairmentEntryId = Guid.NewGuid();
        var secondImpairmentEntryId = Guid.NewGuid();
        var reversalEntryId = Guid.NewGuid();
        var depreciationEntryId = Guid.NewGuid();
        var firstImpairmentDate = new DateOnly(2026, 10, 15);
        var secondImpairmentDate = new DateOnly(2026, 11, 15);
        var reversalDate = new DateOnly(2026, 11, 25);

        var book = FinancialBook.Create(bookId, ownerId, "Impairment repository test", "USD", now);
        var costAccount = Account.Create(costAccountId, bookId, "1500", "Equipment",
            AccountType.Asset, now);
        var accumulatedAccount = Account.Create(accumulatedAccountId, bookId, "1590",
            "Accumulated depreciation and impairment", AccountType.Asset, now,
            normalBalance: AccountNormalBalance.Credit);
        var expenseAccount = Account.Create(expenseAccountId, bookId, "6100",
            "Depreciation and impairment expense", AccountType.Expense, now);
        var impairmentExpenseAccount = Account.Create(impairmentExpenseAccountId, bookId, "6190",
            "Impairment expense", AccountType.Expense, now);
        var accumulatedImpairmentAccount = Account.Create(accumulatedImpairmentAccountId, bookId, "1595",
            "Accumulated impairment", AccountType.Asset, now,
            normalBalance: AccountNormalBalance.Credit);
        var cashAccount = Account.Create(cashAccountId, bookId, "1000", "Cash",
            AccountType.Asset, now);

        var capitalizationEntry = JournalEntry.Post(capitalizationEntryId, bookId, now,
            "Capitalize test asset",
            [
                new JournalLine(costAccountId, PostingSide.Debit, new Money(100m, "USD")),
                new JournalLine(cashAccountId, PostingSide.Credit, new Money(100m, "USD"))
            ],
            accountingDate: new DateOnly(2026, 1, 1));
        var firstImpairmentEntry = JournalEntry.Post(firstImpairmentEntryId, bookId, now,
            "First impairment",
            [
                new JournalLine(impairmentExpenseAccountId, PostingSide.Debit, new Money(15m, "USD")),
                new JournalLine(accumulatedImpairmentAccountId, PostingSide.Credit, new Money(15m, "USD"))
            ],
            accountingDate: firstImpairmentDate);
        var secondImpairmentEntry = JournalEntry.Post(secondImpairmentEntryId, bookId, now,
            "Second impairment",
            [
                new JournalLine(impairmentExpenseAccountId, PostingSide.Debit, new Money(25m, "USD")),
                new JournalLine(accumulatedImpairmentAccountId, PostingSide.Credit, new Money(25m, "USD"))
            ],
            accountingDate: secondImpairmentDate);
        var reversalEntry = JournalEntry.Post(reversalEntryId, bookId, now,
            "Partial impairment reversal",
            [
                new JournalLine(accumulatedImpairmentAccountId, PostingSide.Debit, new Money(10m, "USD")),
                new JournalLine(impairmentExpenseAccountId, PostingSide.Credit, new Money(10m, "USD"))
            ],
            accountingDate: reversalDate);
        var depreciationEntry = JournalEntry.Post(depreciationEntryId, bookId, now,
            "Depreciation",
            [
                new JournalLine(expenseAccountId, PostingSide.Debit, new Money(5m, "USD")),
                new JournalLine(accumulatedAccountId, PostingSide.Credit, new Money(5m, "USD"))
            ],
            accountingDate: new DateOnly(2026, 11, 20));

        var asset = FixedAsset.Create(assetId, bookId, "FA-IMPAIR-01", "Test equipment",
            "Equipment", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
            100m, 10m, 36, "USD", costAccountId, accumulatedAccountId,
            expenseAccountId, now,
            accumulatedImpairmentAccountId: accumulatedImpairmentAccountId,
            impairmentExpenseAccountId: impairmentExpenseAccountId);
        asset.Capitalize(capitalizationEntryId, now);

        var firstImpairment = FixedAssetEvent.Create(Guid.NewGuid(), asset,
            FixedAssetEventType.ImpairmentPosted, firstImpairmentDate, 15m,
            firstImpairmentEntryId, ownerId, now);
        var secondImpairment = FixedAssetEvent.Create(Guid.NewGuid(), asset,
            FixedAssetEventType.ImpairmentPosted, secondImpairmentDate, 25m,
            secondImpairmentEntryId, ownerId, now);
        var reversal = FixedAssetEvent.Create(Guid.NewGuid(), asset,
            FixedAssetEventType.ImpairmentReversed, reversalDate, 10m,
            reversalEntryId, ownerId, now);
        var depreciation = FixedAssetEvent.Create(Guid.NewGuid(), asset,
            FixedAssetEventType.DepreciationPosted, new DateOnly(2026, 11, 20), 5m,
            depreciationEntryId, ownerId, now);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(book);
            setup.Accounts.AddRange(costAccount, accumulatedAccount, expenseAccount,
                impairmentExpenseAccount, accumulatedImpairmentAccount, cashAccount);
            setup.JournalEntries.AddRange(capitalizationEntry, firstImpairmentEntry,
                secondImpairmentEntry, reversalEntry, depreciationEntry);
            setup.FixedAssets.Add(asset);
            setup.FixedAssetEvents.AddRange(firstImpairment, secondImpairment, reversal, depreciation);
            await setup.SaveChangesAsync();
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ArtaFin"] = _connectionString
            })
            .Build();
        var services = new ServiceCollection();
        services.AddInfrastructure(configuration);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IFixedAssetRepository>();

        var firstEvent = await repository.GetEventByTypeAndDateAsync(
            bookId, assetId, FixedAssetEventType.ImpairmentPosted,
            firstImpairmentDate, CancellationToken.None);
        var absentEvent = await repository.GetEventByTypeAndDateAsync(
            bookId, assetId, FixedAssetEventType.ImpairmentPosted,
            new DateOnly(2026, 10, 31), CancellationToken.None);
        var totalImpairment = await repository.GetTotalEventAmountAsync(
            bookId, assetId, FixedAssetEventType.ImpairmentPosted, CancellationToken.None);
        var impairmentThroughOctober = await repository.GetTotalEventAmountThroughDateAsync(
            bookId, assetId, FixedAssetEventType.ImpairmentPosted,
            new DateOnly(2026, 10, 31), CancellationToken.None);
        var allEventsThroughNovember = await repository.GetTotalEventAmountThroughDateAsync(
            bookId, assetId, FixedAssetEventType.ImpairmentPosted,
            new DateOnly(2026, 11, 30), CancellationToken.None);
        var totalReversals = await repository.GetTotalEventAmountAsync(
            bookId, assetId, FixedAssetEventType.ImpairmentReversed, CancellationToken.None);
        var reversalsThroughNovember = await repository.GetTotalEventAmountThroughDateAsync(
            bookId, assetId, FixedAssetEventType.ImpairmentReversed,
            new DateOnly(2026, 11, 30), CancellationToken.None);

        Assert.NotNull(firstEvent);
        Assert.Equal(15m, firstEvent.Amount);
        Assert.Null(absentEvent);
        Assert.Equal(40m, totalImpairment);
        Assert.Equal(15m, impairmentThroughOctober);
        Assert.Equal(40m, allEventsThroughNovember);
        Assert.Equal(10m, totalReversals);
        Assert.Equal(10m, reversalsThroughNovember);

        var persistedAsset = await repository.GetByIdAsync(bookId, assetId, CancellationToken.None);
        Assert.NotNull(persistedAsset);
        Assert.Equal(accumulatedImpairmentAccountId, persistedAsset.AccumulatedImpairmentAccountId);
        Assert.Equal(impairmentExpenseAccountId, persistedAsset.ImpairmentExpenseAccountId);
    }

    public Task DisposeAsync() => Task.CompletedTask;
}
