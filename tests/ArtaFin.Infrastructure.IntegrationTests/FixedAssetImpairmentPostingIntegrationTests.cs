using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.PostImpairment;
using ArtaFin.Application.Features.FixedAssets.PostDepreciation;
using ArtaFin.Application.Features.FixedAssets.ReverseImpairment;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using ArtaFin.Infrastructure;
using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ArtaFin.Infrastructure.IntegrationTests;

public sealed class FixedAssetImpairmentPostingIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now =
        new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly ImpairmentDate = new(2026, 11, 30);
    private static readonly DateOnly ReversalDate = new(2026, 12, 2);

    private readonly string _connectionString;
    private readonly DbContextOptions<ArtaFinDbContext> _options;

    public FixedAssetImpairmentPostingIntegrationTests()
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
    public async Task ConcurrentImpairmentAndReversal_OnlyOnePostingCanUseTheSameCarryingAmount()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var costAccountId = Guid.NewGuid();
        var cashAccountId = Guid.NewGuid();
        var accumulatedDepreciationAccountId = Guid.NewGuid();
        var depreciationExpenseAccountId = Guid.NewGuid();
        var impairmentExpenseAccountId = Guid.NewGuid();
        var accumulatedImpairmentAccountId = Guid.NewGuid();
        var capitalizationEntryId = Guid.NewGuid();

        var book = FinancialBook.Create(bookId, ownerId,
            "Concurrent impairment and reversal integration test", "USD", Now);
        var costAccount = Account.Create(costAccountId, bookId, "1500",
            "Equipment", AccountType.Asset, Now);
        var cashAccount = Account.Create(cashAccountId, bookId, "1000",
            "Cash", AccountType.Asset, Now);
        var accumulatedDepreciationAccount = Account.Create(
            accumulatedDepreciationAccountId, bookId, "1590",
            "Accumulated depreciation", AccountType.Asset, Now,
            normalBalance: AccountNormalBalance.Credit);
        var depreciationExpenseAccount = Account.Create(
            depreciationExpenseAccountId, bookId, "6100",
            "Depreciation expense", AccountType.Expense, Now);
        var impairmentExpenseAccount = Account.Create(
            impairmentExpenseAccountId, bookId, "6190",
            "Impairment expense", AccountType.Expense, Now);
        var accumulatedImpairmentAccount = Account.Create(
            accumulatedImpairmentAccountId, bookId, "1595",
            "Accumulated impairment", AccountType.Asset, Now,
            normalBalance: AccountNormalBalance.Credit);

        var capitalizationEntry = JournalEntry.Post(
            capitalizationEntryId, bookId, Now, "Capitalize concurrent-impairment test asset",
            [
                new JournalLine(costAccountId, PostingSide.Debit, new Money(100m, "USD")),
                new JournalLine(cashAccountId, PostingSide.Credit, new Money(100m, "USD"))
            ],
            accountingDate: new DateOnly(2026, 1, 1));

        var asset = FixedAsset.Create(
            assetId, bookId, "FA-IMPAIR-CONCURRENT-001", "Concurrent-impairment equipment",
            "Equipment", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
            100m, 10m, 36, "USD", costAccountId,
            accumulatedDepreciationAccountId, depreciationExpenseAccountId, Now,
            accumulatedImpairmentAccountId: accumulatedImpairmentAccountId,
            impairmentExpenseAccountId: impairmentExpenseAccountId);
        asset.Capitalize(capitalizationEntryId, Now);

        var policy = FixedAssetDepreciationPolicy.Create(
            Guid.NewGuid(), bookId, 1, new DateOnly(2026, 1, 1),
            DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(book);
            setup.Accounts.AddRange(
                costAccount, cashAccount, accumulatedDepreciationAccount,
                depreciationExpenseAccount, impairmentExpenseAccount,
                accumulatedImpairmentAccount);
            setup.JournalEntries.Add(capitalizationEntry);
            setup.FixedAssets.Add(asset);
            setup.FixedAssetDepreciationPolicies.Add(policy);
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

        var initialImpairmentDate = new DateOnly(2026, 11, 29);
        var concurrentPostingDate = new DateOnly(2026, 12, 1);
        await using (var scope = provider.CreateAsyncScope())
        {
            var initialEntryId = Assert.IsType<Guid>(await CreatePostHandler(
                scope.ServiceProvider, ownerId).Handle(
                new PostFixedAssetImpairmentCommand(
                    bookId, assetId, 40m, initialImpairmentDate),
                CancellationToken.None));
            Assert.NotEqual(Guid.Empty, initialEntryId);
        }

        await using var lockContext = new ArtaFinDbContext(_options);
        await using var owningTransaction = await lockContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable);
        await lockContext.AcquireFinancialBookPeriodLockAsync(bookId, CancellationToken.None);

        async Task<(Guid? EntryId, Exception? Error)> RunImpairmentAsync()
        {
            await using var scope = provider.CreateAsyncScope();
            try
            {
                var id = await CreatePostHandler(scope.ServiceProvider, ownerId).Handle(
                    new PostFixedAssetImpairmentCommand(
                        bookId, assetId, 30m, concurrentPostingDate),
                    CancellationToken.None);
                return (id, null);
            }
            catch (Exception exception)
            {
                return (null, exception);
            }
        }

        async Task<(Guid? EntryId, Exception? Error)> RunReversalAsync()
        {
            await using var scope = provider.CreateAsyncScope();
            try
            {
                var id = await CreateReverseHandler(scope.ServiceProvider, ownerId).Handle(
                    new ReverseFixedAssetImpairmentCommand(
                        bookId, assetId, 60m, concurrentPostingDate),
                    CancellationToken.None);
                return (id, null);
            }
            catch (Exception exception)
            {
                return (null, exception);
            }
        }

        var impairmentTask = RunImpairmentAsync();
        var reversalTask = RunReversalAsync();

        // Both handlers calculate their proposed amounts before attempting to
        // acquire the period lock. Holding it here makes them contend on the
        // same pre-operation carrying amount.
        await Task.Delay(TimeSpan.FromMilliseconds(750));
        await owningTransaction.CommitAsync();

        var results = await Task.WhenAll(impairmentTask, reversalTask)
            .WaitAsync(TimeSpan.FromSeconds(15));

        Assert.Single(results, result => result.EntryId.HasValue);
        Assert.Single(results, result => result.Error is DomainException);
        Assert.All(results, result =>
        {
            if (result.Error is not null)
                Assert.IsType<DomainException>(result.Error);
        });

        await using var verification = new ArtaFinDbContext(_options);
        var concurrentEvents = await verification.FixedAssetEvents
            .AsNoTracking()
            .Where(item => item.FinancialBookId == bookId &&
                           item.FixedAssetId == assetId &&
                           item.AccountingDate == concurrentPostingDate)
            .ToListAsync();

        Assert.Single(concurrentEvents);
        Assert.Contains(concurrentEvents[0].EventType,
            new[] { FixedAssetEventType.ImpairmentPosted, FixedAssetEventType.ImpairmentReversed });

        var concurrentEntryId = Assert.Single(results, result => result.EntryId.HasValue).EntryId;
        var concurrentEntry = await verification.JournalEntries
            .AsNoTracking()
            .Include(entry => entry.Lines)
            .SingleAsync(entry => entry.Id == concurrentEntryId);
        Assert.Equal(2, concurrentEntry.Lines.Count);
        Assert.Equal(
            concurrentEntry.Lines.Where(line => line.Side == PostingSide.Debit).Sum(line => line.Amount.Amount),
            concurrentEntry.Lines.Where(line => line.Side == PostingSide.Credit).Sum(line => line.Amount.Amount));

        Assert.Equal(3, await verification.JournalEntries.CountAsync(
            entry => entry.FinancialBookId == bookId));
        Assert.Equal(2, await verification.FixedAssetEvents.CountAsync(
            item => item.FinancialBookId == bookId && item.FixedAssetId == assetId));
    }

    [Fact]
    public async Task Depreciation_ResumesProspectivelyAfterImpairmentReversalRestoresDepreciableAmount()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var costAccountId = Guid.NewGuid();
        var cashAccountId = Guid.NewGuid();
        var accumulatedDepreciationAccountId = Guid.NewGuid();
        var depreciationExpenseAccountId = Guid.NewGuid();
        var impairmentExpenseAccountId = Guid.NewGuid();
        var accumulatedImpairmentAccountId = Guid.NewGuid();
        var capitalizationEntryId = Guid.NewGuid();

        var book = FinancialBook.Create(bookId, ownerId,
            "Depreciation after impairment reversal integration test", "USD", Now);
        var costAccount = Account.Create(costAccountId, bookId, "1500",
            "Equipment", AccountType.Asset, Now);
        var cashAccount = Account.Create(cashAccountId, bookId, "1000",
            "Cash", AccountType.Asset, Now);
        var accumulatedDepreciationAccount = Account.Create(
            accumulatedDepreciationAccountId, bookId, "1590",
            "Accumulated depreciation", AccountType.Asset, Now,
            normalBalance: AccountNormalBalance.Credit);
        var depreciationExpenseAccount = Account.Create(
            depreciationExpenseAccountId, bookId, "6100",
            "Depreciation expense", AccountType.Expense, Now);
        var impairmentExpenseAccount = Account.Create(
            impairmentExpenseAccountId, bookId, "6190",
            "Impairment expense", AccountType.Expense, Now);
        var accumulatedImpairmentAccount = Account.Create(
            accumulatedImpairmentAccountId, bookId, "1595",
            "Accumulated impairment", AccountType.Asset, Now,
            normalBalance: AccountNormalBalance.Credit);

        var capitalizationEntry = JournalEntry.Post(
            capitalizationEntryId, bookId, Now, "Capitalize post-reversal depreciation test asset",
            [
                new JournalLine(costAccountId, PostingSide.Debit, new Money(100m, "USD")),
                new JournalLine(cashAccountId, PostingSide.Credit, new Money(100m, "USD"))
            ],
            accountingDate: new DateOnly(2026, 1, 1));

        var asset = FixedAsset.Create(
            assetId, bookId, "FA-IMPAIR-RESUME-001", "Post-reversal depreciation equipment",
            "Equipment", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
            100m, 10m, 36, "USD", costAccountId,
            accumulatedDepreciationAccountId, depreciationExpenseAccountId, Now,
            accumulatedImpairmentAccountId: accumulatedImpairmentAccountId,
            impairmentExpenseAccountId: impairmentExpenseAccountId);
        asset.Capitalize(capitalizationEntryId, Now);

        var policy = FixedAssetDepreciationPolicy.Create(
            Guid.NewGuid(), bookId, 1, new DateOnly(2026, 1, 1),
            DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(book);
            setup.Accounts.AddRange(
                costAccount, cashAccount, accumulatedDepreciationAccount,
                depreciationExpenseAccount, impairmentExpenseAccount,
                accumulatedImpairmentAccount);
            setup.JournalEntries.Add(capitalizationEntry);
            setup.FixedAssets.Add(asset);
            setup.FixedAssetDepreciationPolicies.Add(policy);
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

        Guid januaryDepreciationEntryId;
        await using (var scope = provider.CreateAsyncScope())
        {
            januaryDepreciationEntryId = Assert.IsType<Guid>(await CreateDepreciationHandler(
                scope.ServiceProvider, ownerId).Handle(
                new PostFixedAssetDepreciationCommand(
                    bookId, assetId, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)),
                CancellationToken.None));
        }

        Guid impairmentEntryId;
        await using (var scope = provider.CreateAsyncScope())
        {
            impairmentEntryId = Assert.IsType<Guid>(await CreatePostHandler(
                scope.ServiceProvider, ownerId).Handle(
                new PostFixedAssetImpairmentCommand(
                    bookId, assetId, 7.5m, new DateOnly(2026, 1, 31)),
                CancellationToken.None));
        }

        Guid reversalEntryId;
        await using (var scope = provider.CreateAsyncScope())
        {
            reversalEntryId = Assert.IsType<Guid>(await CreateReverseHandler(
                scope.ServiceProvider, ownerId).Handle(
                new ReverseFixedAssetImpairmentCommand(
                    bookId, assetId, 80m, new DateOnly(2026, 3, 15)),
                CancellationToken.None));
        }

        // February and March have no depreciation while the impaired carrying
        // amount is below residual value. The March reversal restores headroom.
        Guid aprilDepreciationEntryId;
        await using (var scope = provider.CreateAsyncScope())
        {
            aprilDepreciationEntryId = Assert.IsType<Guid>(await CreateDepreciationHandler(
                scope.ServiceProvider, ownerId).Handle(
                new PostFixedAssetDepreciationCommand(
                    bookId, assetId, new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30)),
                CancellationToken.None));
        }

        await using var verification = new ArtaFinDbContext(_options);
        var entries = await verification.JournalEntries
            .AsNoTracking()
            .Include(entry => entry.Lines)
            .Where(entry => entry.Id == januaryDepreciationEntryId ||
                            entry.Id == impairmentEntryId ||
                            entry.Id == reversalEntryId ||
                            entry.Id == aprilDepreciationEntryId)
            .ToDictionaryAsync(entry => entry.Id);

        Assert.Equal(4, entries.Count);
        Assert.Equal(2.5m, entries[januaryDepreciationEntryId].Lines.Single(
            line => line.Side == PostingSide.Debit).Amount.Amount);
        Assert.Equal(90m, entries[impairmentEntryId].Lines.Single(
            line => line.Side == PostingSide.Debit).Amount.Amount);
        Assert.Equal(72.5m, entries[reversalEntryId].Lines.Single(
            line => line.Side == PostingSide.Debit).Amount.Amount);

        var aprilDepreciation = entries[aprilDepreciationEntryId];
        Assert.Equal(new DateOnly(2026, 4, 30), aprilDepreciation.AccountingDate);
        Assert.Equal(2, aprilDepreciation.Lines.Count);
        var aprilExpense = Assert.Single(aprilDepreciation.Lines,
            line => line.Side == PostingSide.Debit);
        var aprilAccumulated = Assert.Single(aprilDepreciation.Lines,
            line => line.Side == PostingSide.Credit);
        Assert.Equal(depreciationExpenseAccountId, aprilExpense.AccountId);
        Assert.Equal(accumulatedDepreciationAccountId, aprilAccumulated.AccountId);
        Assert.Equal(2.12m, aprilExpense.Amount.Amount);
        Assert.Equal(aprilExpense.Amount.Amount, aprilAccumulated.Amount.Amount);

        var events = await verification.FixedAssetEvents
            .AsNoTracking()
            .Where(item => item.FinancialBookId == bookId && item.FixedAssetId == assetId)
            .OrderBy(item => item.AccountingDate)
            .ToListAsync();

        Assert.Equal(4, events.Count);
        Assert.Contains(events, item =>
            item.EventType == FixedAssetEventType.DepreciationPosted &&
            item.AccountingDate == new DateOnly(2026, 1, 31) &&
            item.Amount == 2.5m &&
            item.JournalEntryId == januaryDepreciationEntryId);
        Assert.Contains(events, item =>
            item.EventType == FixedAssetEventType.ImpairmentPosted &&
            item.Amount == 90m &&
            item.JournalEntryId == impairmentEntryId);
        Assert.Contains(events, item =>
            item.EventType == FixedAssetEventType.ImpairmentReversed &&
            item.Amount == 72.5m &&
            item.JournalEntryId == reversalEntryId);
        Assert.Contains(events, item =>
            item.EventType == FixedAssetEventType.DepreciationPosted &&
            item.AccountingDate == new DateOnly(2026, 4, 30) &&
            item.Amount == 2.12m &&
            item.JournalEntryId == aprilDepreciationEntryId);

        Assert.Equal(5, await verification.JournalEntries.CountAsync(
            entry => entry.FinancialBookId == bookId));
    }

    [Fact]
    public async Task StagedImpairmentReversals_PostSeparateBalancedEntriesWithinIas36Limit()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var costAccountId = Guid.NewGuid();
        var cashAccountId = Guid.NewGuid();
        var accumulatedDepreciationAccountId = Guid.NewGuid();
        var depreciationExpenseAccountId = Guid.NewGuid();
        var impairmentExpenseAccountId = Guid.NewGuid();
        var accumulatedImpairmentAccountId = Guid.NewGuid();
        var capitalizationEntryId = Guid.NewGuid();

        var book = FinancialBook.Create(bookId, ownerId,
            "Staged impairment reversal integration test", "USD", Now);
        var costAccount = Account.Create(costAccountId, bookId, "1500",
            "Equipment", AccountType.Asset, Now);
        var cashAccount = Account.Create(cashAccountId, bookId, "1000",
            "Cash", AccountType.Asset, Now);
        var accumulatedDepreciationAccount = Account.Create(
            accumulatedDepreciationAccountId, bookId, "1590",
            "Accumulated depreciation", AccountType.Asset, Now,
            normalBalance: AccountNormalBalance.Credit);
        var depreciationExpenseAccount = Account.Create(
            depreciationExpenseAccountId, bookId, "6100",
            "Depreciation expense", AccountType.Expense, Now);
        var impairmentExpenseAccount = Account.Create(
            impairmentExpenseAccountId, bookId, "6190",
            "Impairment expense", AccountType.Expense, Now);
        var accumulatedImpairmentAccount = Account.Create(
            accumulatedImpairmentAccountId, bookId, "1595",
            "Accumulated impairment", AccountType.Asset, Now,
            normalBalance: AccountNormalBalance.Credit);

        var capitalizationEntry = JournalEntry.Post(
            capitalizationEntryId, bookId, Now, "Capitalize staged-reversal test asset",
            [
                new JournalLine(costAccountId, PostingSide.Debit, new Money(100m, "USD")),
                new JournalLine(cashAccountId, PostingSide.Credit, new Money(100m, "USD"))
            ],
            accountingDate: new DateOnly(2026, 1, 1));

        var asset = FixedAsset.Create(
            assetId, bookId, "FA-IMPAIR-REV-001", "Staged-reversal equipment",
            "Equipment", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
            100m, 10m, 36, "USD", costAccountId,
            accumulatedDepreciationAccountId, depreciationExpenseAccountId, Now,
            accumulatedImpairmentAccountId: accumulatedImpairmentAccountId,
            impairmentExpenseAccountId: impairmentExpenseAccountId);
        asset.Capitalize(capitalizationEntryId, Now);

        var policy = FixedAssetDepreciationPolicy.Create(
            Guid.NewGuid(), bookId, 1, new DateOnly(2026, 1, 1),
            DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(book);
            setup.Accounts.AddRange(
                costAccount, cashAccount, accumulatedDepreciationAccount,
                depreciationExpenseAccount, impairmentExpenseAccount,
                accumulatedImpairmentAccount);
            setup.JournalEntries.Add(capitalizationEntry);
            setup.FixedAssets.Add(asset);
            setup.FixedAssetDepreciationPolicies.Add(policy);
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

        var impairmentDate = new DateOnly(2026, 11, 29);
        var firstReversalDate = new DateOnly(2026, 12, 1);
        var secondReversalDate = new DateOnly(2026, 12, 2);

        Guid impairmentEntryId;
        await using (var scope = provider.CreateAsyncScope())
        {
            impairmentEntryId = Assert.IsType<Guid>(await CreatePostHandler(
                scope.ServiceProvider, ownerId).Handle(
                new PostFixedAssetImpairmentCommand(bookId, assetId, 50m, impairmentDate),
                CancellationToken.None));
        }

        Guid firstReversalEntryId;
        await using (var scope = provider.CreateAsyncScope())
        {
            firstReversalEntryId = Assert.IsType<Guid>(await CreateReverseHandler(
                scope.ServiceProvider, ownerId).Handle(
                new ReverseFixedAssetImpairmentCommand(bookId, assetId, 60m, firstReversalDate),
                CancellationToken.None));
        }

        Guid secondReversalEntryId;
        await using (var scope = provider.CreateAsyncScope())
        {
            secondReversalEntryId = Assert.IsType<Guid>(await CreateReverseHandler(
                scope.ServiceProvider, ownerId).Handle(
                new ReverseFixedAssetImpairmentCommand(bookId, assetId, 80m, secondReversalDate),
                CancellationToken.None));
        }

        await using var verification = new ArtaFinDbContext(_options);
        var entries = await verification.JournalEntries
            .AsNoTracking()
            .Include(entry => entry.Lines)
            .Where(entry => entry.Id == impairmentEntryId ||
                            entry.Id == firstReversalEntryId ||
                            entry.Id == secondReversalEntryId)
            .ToDictionaryAsync(entry => entry.Id);

        Assert.Equal(3, entries.Count);
        Assert.Equal(50m, entries[impairmentEntryId].Lines.Single(
            line => line.Side == PostingSide.Debit).Amount.Amount);

        var firstReversal = entries[firstReversalEntryId];
        var secondReversal = entries[secondReversalEntryId];
        Assert.Equal(firstReversalDate, firstReversal.AccountingDate);
        Assert.Equal(secondReversalDate, secondReversal.AccountingDate);

        foreach (var reversal in new[] { firstReversal, secondReversal })
        {
            Assert.Equal(2, reversal.Lines.Count);
            var debit = Assert.Single(reversal.Lines, line => line.Side == PostingSide.Debit);
            var credit = Assert.Single(reversal.Lines, line => line.Side == PostingSide.Credit);
            Assert.Equal(accumulatedImpairmentAccountId, debit.AccountId);
            Assert.Equal(impairmentExpenseAccountId, credit.AccountId);
            Assert.Equal(debit.Amount.Amount, credit.Amount.Amount);
            Assert.True(debit.Amount.Amount > 0m);
        }

        var reversalEvents = await verification.FixedAssetEvents
            .AsNoTracking()
            .Where(item => item.FinancialBookId == bookId &&
                           item.FixedAssetId == assetId &&
                           item.EventType == FixedAssetEventType.ImpairmentReversed)
            .OrderBy(item => item.AccountingDate)
            .ToListAsync();

        Assert.Equal(2, reversalEvents.Count);
        Assert.Equal(firstReversalDate, reversalEvents[0].AccountingDate);
        Assert.Equal(firstReversal.Lines.Single(
            line => line.Side == PostingSide.Debit).Amount.Amount, reversalEvents[0].Amount);
        Assert.Equal(firstReversalEntryId, reversalEvents[0].JournalEntryId);
        Assert.Equal(secondReversalDate, reversalEvents[1].AccountingDate);
        Assert.Equal(secondReversal.Lines.Single(
            line => line.Side == PostingSide.Debit).Amount.Amount, reversalEvents[1].Amount);
        Assert.Equal(secondReversalEntryId, reversalEvents[1].JournalEntryId);

        var totalReversed = reversalEvents.Sum(item => item.Amount);
        Assert.True(totalReversed <= 50m,
            "Cumulative reversals must not exceed the originally recognized impairment.");
        Assert.True(totalReversed > reversalEvents[0].Amount,
            "The later assessment should recognize an additional eligible reversal.");

        var netImpairment = await verification.FixedAssetEvents
            .Where(item => item.FinancialBookId == bookId &&
                           item.FixedAssetId == assetId &&
                           item.EventType == FixedAssetEventType.ImpairmentPosted)
            .SumAsync(item => item.Amount) - totalReversed;
        Assert.Equal(50m - totalReversed, netImpairment);

        await using (var scope = provider.CreateAsyncScope())
        {
            var duplicate = await CreateReverseHandler(scope.ServiceProvider, ownerId).Handle(
                new ReverseFixedAssetImpairmentCommand(
                    bookId, assetId, 60m, firstReversalDate),
                CancellationToken.None);
            Assert.Equal(firstReversalEntryId, duplicate);
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var duplicate = await CreateReverseHandler(scope.ServiceProvider, ownerId).Handle(
                new ReverseFixedAssetImpairmentCommand(
                    bookId, assetId, 80m, secondReversalDate),
                CancellationToken.None);
            Assert.Equal(secondReversalEntryId, duplicate);
        }

        Assert.Equal(4, await verification.JournalEntries.CountAsync(
            entry => entry.FinancialBookId == bookId));
        Assert.Equal(3, await verification.FixedAssetEvents.CountAsync(
            item => item.FinancialBookId == bookId && item.FixedAssetId == assetId));
    }

    [Fact]
    public async Task SequentialPartialImpairments_PostOnlyIncrementalLossAndPersistSeparateEvents()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var costAccountId = Guid.NewGuid();
        var cashAccountId = Guid.NewGuid();
        var accumulatedDepreciationAccountId = Guid.NewGuid();
        var depreciationExpenseAccountId = Guid.NewGuid();
        var impairmentExpenseAccountId = Guid.NewGuid();
        var accumulatedImpairmentAccountId = Guid.NewGuid();
        var capitalizationEntryId = Guid.NewGuid();

        var book = FinancialBook.Create(bookId, ownerId,
            "Sequential impairment integration test", "USD", Now);
        var costAccount = Account.Create(costAccountId, bookId, "1500",
            "Equipment", AccountType.Asset, Now);
        var cashAccount = Account.Create(cashAccountId, bookId, "1000",
            "Cash", AccountType.Asset, Now);
        var accumulatedDepreciationAccount = Account.Create(
            accumulatedDepreciationAccountId, bookId, "1590",
            "Accumulated depreciation", AccountType.Asset, Now,
            normalBalance: AccountNormalBalance.Credit);
        var depreciationExpenseAccount = Account.Create(
            depreciationExpenseAccountId, bookId, "6100",
            "Depreciation expense", AccountType.Expense, Now);
        var impairmentExpenseAccount = Account.Create(
            impairmentExpenseAccountId, bookId, "6190",
            "Impairment expense", AccountType.Expense, Now);
        var accumulatedImpairmentAccount = Account.Create(
            accumulatedImpairmentAccountId, bookId, "1595",
            "Accumulated impairment", AccountType.Asset, Now,
            normalBalance: AccountNormalBalance.Credit);

        var capitalizationEntry = JournalEntry.Post(
            capitalizationEntryId, bookId, Now, "Capitalize sequential-impairment test asset",
            [
                new JournalLine(costAccountId, PostingSide.Debit, new Money(100m, "USD")),
                new JournalLine(cashAccountId, PostingSide.Credit, new Money(100m, "USD"))
            ],
            accountingDate: new DateOnly(2026, 1, 1));

        var asset = FixedAsset.Create(
            assetId, bookId, "FA-IMPAIR-SEQ-001", "Sequential-impairment equipment",
            "Equipment", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
            100m, 10m, 36, "USD", costAccountId,
            accumulatedDepreciationAccountId, depreciationExpenseAccountId, Now,
            accumulatedImpairmentAccountId: accumulatedImpairmentAccountId,
            impairmentExpenseAccountId: impairmentExpenseAccountId);
        asset.Capitalize(capitalizationEntryId, Now);

        var policy = FixedAssetDepreciationPolicy.Create(
            Guid.NewGuid(), bookId, 1, new DateOnly(2026, 1, 1),
            DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(book);
            setup.Accounts.AddRange(
                costAccount, cashAccount, accumulatedDepreciationAccount,
                depreciationExpenseAccount, impairmentExpenseAccount,
                accumulatedImpairmentAccount);
            setup.JournalEntries.Add(capitalizationEntry);
            setup.FixedAssets.Add(asset);
            setup.FixedAssetDepreciationPolicies.Add(policy);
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

        var firstDate = new DateOnly(2026, 11, 29);
        var secondDate = new DateOnly(2026, 11, 30);
        Guid firstEntryId;
        await using (var scope = provider.CreateAsyncScope())
        {
            firstEntryId = Assert.IsType<Guid>(await CreatePostHandler(
                scope.ServiceProvider, ownerId).Handle(
                new PostFixedAssetImpairmentCommand(bookId, assetId, 50m, firstDate),
                CancellationToken.None));
        }

        Guid secondEntryId;
        await using (var scope = provider.CreateAsyncScope())
        {
            secondEntryId = Assert.IsType<Guid>(await CreatePostHandler(
                scope.ServiceProvider, ownerId).Handle(
                new PostFixedAssetImpairmentCommand(bookId, assetId, 40m, secondDate),
                CancellationToken.None));
        }

        await using var verification = new ArtaFinDbContext(_options);
        var entries = await verification.JournalEntries
            .AsNoTracking()
            .Include(entry => entry.Lines)
            .Where(entry => entry.Id == firstEntryId || entry.Id == secondEntryId)
            .ToDictionaryAsync(entry => entry.Id);

        Assert.Equal(2, entries.Count);
        Assert.Equal(50m, entries[firstEntryId].Lines.Single(
            line => line.Side == PostingSide.Debit).Amount.Amount);
        Assert.Equal(10m, entries[secondEntryId].Lines.Single(
            line => line.Side == PostingSide.Debit).Amount.Amount);

        foreach (var entry in entries.Values)
        {
            Assert.Equal(2, entry.Lines.Count);
            Assert.Equal(
                entry.Lines.Where(line => line.Side == PostingSide.Debit).Sum(line => line.Amount.Amount),
                entry.Lines.Where(line => line.Side == PostingSide.Credit).Sum(line => line.Amount.Amount));
            Assert.Equal(impairmentExpenseAccountId, entry.Lines.Single(
                line => line.Side == PostingSide.Debit).AccountId);
            Assert.Equal(accumulatedImpairmentAccountId, entry.Lines.Single(
                line => line.Side == PostingSide.Credit).AccountId);
        }

        var events = await verification.FixedAssetEvents
            .AsNoTracking()
            .Where(item => item.FinancialBookId == bookId &&
                           item.FixedAssetId == assetId &&
                           item.EventType == FixedAssetEventType.ImpairmentPosted)
            .OrderBy(item => item.AccountingDate)
            .ToListAsync();

        Assert.Equal(2, events.Count);
        Assert.Equal(firstDate, events[0].AccountingDate);
        Assert.Equal(50m, events[0].Amount);
        Assert.Equal(firstEntryId, events[0].JournalEntryId);
        Assert.Equal(secondDate, events[1].AccountingDate);
        Assert.Equal(10m, events[1].Amount);
        Assert.Equal(secondEntryId, events[1].JournalEntryId);
        Assert.Equal(60m, events.Sum(item => item.Amount));
    }

    [Fact]
    public async Task ImpairmentAndReversal_PostBalancedEntriesAndPersistImmutableEventsAtomically()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var costAccountId = Guid.NewGuid();
        var cashAccountId = Guid.NewGuid();
        var accumulatedDepreciationAccountId = Guid.NewGuid();
        var depreciationExpenseAccountId = Guid.NewGuid();
        var impairmentExpenseAccountId = Guid.NewGuid();
        var accumulatedImpairmentAccountId = Guid.NewGuid();
        var capitalizationEntryId = Guid.NewGuid();

        var book = FinancialBook.Create(bookId, ownerId,
            "Impairment posting integration test", "USD", Now);
        var costAccount = Account.Create(costAccountId, bookId, "1500",
            "Equipment", AccountType.Asset, Now);
        var cashAccount = Account.Create(cashAccountId, bookId, "1000",
            "Cash", AccountType.Asset, Now);
        var accumulatedDepreciationAccount = Account.Create(
            accumulatedDepreciationAccountId, bookId, "1590",
            "Accumulated depreciation", AccountType.Asset, Now,
            normalBalance: AccountNormalBalance.Credit);
        var depreciationExpenseAccount = Account.Create(
            depreciationExpenseAccountId, bookId, "6100",
            "Depreciation expense", AccountType.Expense, Now);
        var impairmentExpenseAccount = Account.Create(
            impairmentExpenseAccountId, bookId, "6190",
            "Impairment expense", AccountType.Expense, Now);
        var accumulatedImpairmentAccount = Account.Create(
            accumulatedImpairmentAccountId, bookId, "1595",
            "Accumulated impairment", AccountType.Asset, Now,
            normalBalance: AccountNormalBalance.Credit);

        var capitalizationEntry = JournalEntry.Post(
            capitalizationEntryId, bookId, Now, "Capitalize integration-test asset",
            [
                new JournalLine(costAccountId, PostingSide.Debit, new Money(100m, "USD")),
                new JournalLine(cashAccountId, PostingSide.Credit, new Money(100m, "USD"))
            ],
            accountingDate: new DateOnly(2026, 1, 1));

        var asset = FixedAsset.Create(
            assetId, bookId, "FA-IMPAIR-INT-001", "Integration-test equipment",
            "Equipment", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
            100m, 10m, 36, "USD", costAccountId,
            accumulatedDepreciationAccountId, depreciationExpenseAccountId, Now,
            accumulatedImpairmentAccountId: accumulatedImpairmentAccountId,
            impairmentExpenseAccountId: impairmentExpenseAccountId);
        asset.Capitalize(capitalizationEntryId, Now);

        var policy = FixedAssetDepreciationPolicy.Create(
            Guid.NewGuid(), bookId, 1, new DateOnly(2026, 1, 1),
            DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(book);
            setup.Accounts.AddRange(
                costAccount, cashAccount, accumulatedDepreciationAccount,
                depreciationExpenseAccount, impairmentExpenseAccount,
                accumulatedImpairmentAccount);
            setup.JournalEntries.Add(capitalizationEntry);
            setup.FixedAssets.Add(asset);
            setup.FixedAssetDepreciationPolicies.Add(policy);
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

        Guid impairmentEntryId;
        await using (var scope = provider.CreateAsyncScope())
        {
            var handler = CreatePostHandler(scope.ServiceProvider, ownerId);
            impairmentEntryId = Assert.IsType<Guid>(await handler.Handle(
                new PostFixedAssetImpairmentCommand(
                    bookId, assetId, 50m, ImpairmentDate),
                CancellationToken.None));
        }

        var secondImpairmentDate = new DateOnly(2026, 12, 1);
        Guid secondImpairmentEntryId;
        await using (var scope = provider.CreateAsyncScope())
        {
            var handler = CreatePostHandler(scope.ServiceProvider, ownerId);
            secondImpairmentEntryId = Assert.IsType<Guid>(await handler.Handle(
                new PostFixedAssetImpairmentCommand(
                    bookId, assetId, 40m, secondImpairmentDate),
                CancellationToken.None));
        }

        Guid reversalEntryId;
        await using (var scope = provider.CreateAsyncScope())
        {
            var handler = CreateReverseHandler(scope.ServiceProvider, ownerId);
            reversalEntryId = Assert.IsType<Guid>(await handler.Handle(
                new ReverseFixedAssetImpairmentCommand(
                    bookId, assetId, 80m, ReversalDate),
                CancellationToken.None));
        }

        await using (var verification = new ArtaFinDbContext(_options))
        {
            var entries = await verification.JournalEntries
                .AsNoTracking()
                .Include(entry => entry.Lines)
                .Where(entry => entry.Id == impairmentEntryId ||
                                entry.Id == secondImpairmentEntryId ||
                                entry.Id == reversalEntryId)
                .ToDictionaryAsync(entry => entry.Id);

            Assert.Equal(3, entries.Count);

            var impairmentEntry = entries[impairmentEntryId];
            Assert.Equal(ImpairmentDate, impairmentEntry.AccountingDate);
            Assert.Equal(2, impairmentEntry.Lines.Count);
            Assert.Equal(50m, impairmentEntry.Lines.Where(line => line.Side == PostingSide.Debit).Sum(line => line.Amount.Amount));
            Assert.Equal(50m, impairmentEntry.Lines.Where(line => line.Side == PostingSide.Credit).Sum(line => line.Amount.Amount));
            Assert.Equal(50m, impairmentEntry.Lines.Single(
                line => line.Side == PostingSide.Debit).Amount.Amount);
            Assert.Equal(impairmentExpenseAccountId, impairmentEntry.Lines.Single(
                line => line.Side == PostingSide.Debit).AccountId);
            Assert.Equal(accumulatedImpairmentAccountId, impairmentEntry.Lines.Single(
                line => line.Side == PostingSide.Credit).AccountId);

            var secondImpairmentEntry = entries[secondImpairmentEntryId];
            Assert.Equal(secondImpairmentDate, secondImpairmentEntry.AccountingDate);
            Assert.Equal(2, secondImpairmentEntry.Lines.Count);
            Assert.Equal(10m, secondImpairmentEntry.Lines
                .Where(line => line.Side == PostingSide.Debit).Sum(line => line.Amount.Amount));
            Assert.Equal(10m, secondImpairmentEntry.Lines
                .Where(line => line.Side == PostingSide.Credit).Sum(line => line.Amount.Amount));
            Assert.Equal(impairmentExpenseAccountId, secondImpairmentEntry.Lines.Single(
                line => line.Side == PostingSide.Debit).AccountId);
            Assert.Equal(accumulatedImpairmentAccountId, secondImpairmentEntry.Lines.Single(
                line => line.Side == PostingSide.Credit).AccountId);

            var reversalEntry = entries[reversalEntryId];
            Assert.Equal(ReversalDate, reversalEntry.AccountingDate);
            Assert.Equal(2, reversalEntry.Lines.Count);
            Assert.Equal(30m, reversalEntry.Lines.Where(line => line.Side == PostingSide.Debit).Sum(line => line.Amount.Amount));
            Assert.Equal(30m, reversalEntry.Lines.Where(line => line.Side == PostingSide.Credit).Sum(line => line.Amount.Amount));
            Assert.Equal(30m, reversalEntry.Lines.Single(
                line => line.Side == PostingSide.Debit).Amount.Amount);
            Assert.Equal(accumulatedImpairmentAccountId, reversalEntry.Lines.Single(
                line => line.Side == PostingSide.Debit).AccountId);
            Assert.Equal(impairmentExpenseAccountId, reversalEntry.Lines.Single(
                line => line.Side == PostingSide.Credit).AccountId);

            var events = await verification.FixedAssetEvents
                .AsNoTracking()
                .Where(item => item.FinancialBookId == bookId &&
                               item.FixedAssetId == assetId)
                .OrderBy(item => item.EventType)
                .ToListAsync();

            var impairmentEvent = Assert.Single(events,
                item => item.EventType == FixedAssetEventType.ImpairmentPosted &&
                        item.AccountingDate == ImpairmentDate);
            Assert.Equal(50m, impairmentEvent.Amount);
            Assert.Equal(impairmentEntryId, impairmentEvent.JournalEntryId);
            Assert.Equal(ImpairmentDate, impairmentEvent.AccountingDate);

            var secondImpairmentEvent = Assert.Single(events,
                item => item.EventType == FixedAssetEventType.ImpairmentPosted &&
                        item.AccountingDate == secondImpairmentDate);
            Assert.Equal(10m, secondImpairmentEvent.Amount);
            Assert.Equal(secondImpairmentEntryId, secondImpairmentEvent.JournalEntryId);

            var reversalEvent = Assert.Single(events,
                item => item.EventType == FixedAssetEventType.ImpairmentReversed);
            Assert.Equal(30m, reversalEvent.Amount);
            Assert.Equal(reversalEntryId, reversalEvent.JournalEntryId);
            Assert.Equal(ReversalDate, reversalEvent.AccountingDate);

            var netImpairment = await verification.FixedAssetEvents
                .Where(item => item.FinancialBookId == bookId &&
                               item.FixedAssetId == assetId &&
                               item.EventType == FixedAssetEventType.ImpairmentPosted)
                .SumAsync(item => item.Amount)
                - await verification.FixedAssetEvents
                    .Where(item => item.FinancialBookId == bookId &&
                                   item.FixedAssetId == assetId &&
                                   item.EventType == FixedAssetEventType.ImpairmentReversed)
                    .SumAsync(item => item.Amount);
            Assert.Equal(30m, netImpairment);
        }

        // Repeating impairment and reversal commands for the same asset/date must
        // return the original journal entries rather than creating duplicate postings.
        await using (var scope = provider.CreateAsyncScope())
        {
            var handler = CreatePostHandler(scope.ServiceProvider, ownerId);
            var duplicate = await handler.Handle(
                new PostFixedAssetImpairmentCommand(
                    bookId, assetId, 50m, ImpairmentDate),
                CancellationToken.None);
            Assert.Equal(impairmentEntryId, duplicate);
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var handler = CreatePostHandler(scope.ServiceProvider, ownerId);
            var duplicate = await handler.Handle(
                new PostFixedAssetImpairmentCommand(
                    bookId, assetId, 40m, secondImpairmentDate),
                CancellationToken.None);
            Assert.Equal(secondImpairmentEntryId, duplicate);
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var handler = CreateReverseHandler(scope.ServiceProvider, ownerId);
            var duplicate = await handler.Handle(
                new ReverseFixedAssetImpairmentCommand(
                    bookId, assetId, 80m, ReversalDate),
                CancellationToken.None);
            Assert.Equal(reversalEntryId, duplicate);
        }

        await using (var verification = new ArtaFinDbContext(_options))
        {
            Assert.Equal(4, await verification.JournalEntries.CountAsync(
                entry => entry.FinancialBookId == bookId));
            Assert.Equal(3, await verification.FixedAssetEvents.CountAsync(
                item => item.FinancialBookId == bookId &&
                        item.FixedAssetId == assetId));
        }
    }

    private static PostFixedAssetDepreciationCommandHandler CreateDepreciationHandler(
        IServiceProvider services, Guid ownerId) =>
        new(
            new TestCurrentUser(ownerId),
            services.GetRequiredService<IFinancialBookRepository>(),
            services.GetRequiredService<IAccountRepository>(),
            services.GetRequiredService<IFixedAssetRepository>(),
            services.GetRequiredService<IFixedAssetDepreciationPolicyRepository>(),
            services.GetRequiredService<IFixedAssetDepreciationRunRepository>(),
            services.GetRequiredService<IJournalEntryRepository>(),
            services.GetRequiredService<IUnitOfWork>(),
            new FixedTimeProvider(Now));

    private static PostFixedAssetImpairmentCommandHandler CreatePostHandler(
        IServiceProvider services, Guid ownerId) =>
        new(
            new TestCurrentUser(ownerId),
            services.GetRequiredService<IFinancialBookRepository>(),
            services.GetRequiredService<IAccountRepository>(),
            services.GetRequiredService<IFixedAssetRepository>(),
            services.GetRequiredService<IFixedAssetDepreciationRunRepository>(),
            services.GetRequiredService<IJournalEntryRepository>(),
            services.GetRequiredService<IUnitOfWork>(),
            new FixedTimeProvider(Now));

    private static ReverseFixedAssetImpairmentCommandHandler CreateReverseHandler(
        IServiceProvider services, Guid ownerId) =>
        new(
            new TestCurrentUser(ownerId),
            services.GetRequiredService<IFinancialBookRepository>(),
            services.GetRequiredService<IAccountRepository>(),
            services.GetRequiredService<IFixedAssetRepository>(),
            services.GetRequiredService<IFixedAssetDepreciationPolicyRepository>(),
            services.GetRequiredService<IFixedAssetDepreciationRunRepository>(),
            services.GetRequiredService<IJournalEntryRepository>(),
            services.GetRequiredService<IUnitOfWork>(),
            new FixedTimeProvider(Now));

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed class TestCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId { get; } = userId;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
