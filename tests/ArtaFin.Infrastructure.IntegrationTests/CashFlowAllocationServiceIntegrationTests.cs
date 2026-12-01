using System.Data.Common;
using ArtaFin.Application;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.CashFlowAllocations;
using ArtaFin.Application.Features.JournalEntries.CreateJournalEntry;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using ArtaFin.Infrastructure;
using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ArtaFin.Infrastructure.IntegrationTests;

public sealed class CashFlowAllocationServiceIntegrationTests : IAsyncLifetime
{
    private readonly string _connectionString;
    private readonly DbContextOptions<ArtaFinDbContext> _options;

    public CashFlowAllocationServiceIntegrationTests()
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
    public async Task AllocationLifecycle_FinalizesExactAmount_AndKeepsRevisionHistory()
    {
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var cashAccountId = Guid.NewGuid();
        var incomeAccountId = Guid.NewGuid();
        var journalEntryId = Guid.NewGuid();

        var book = FinancialBook.Create(bookId, ownerId, "Cash flow allocation test", "USD", now);
        var cash = Account.Create(cashAccountId, bookId, "1000", "Cash", AccountType.Asset, now);
        cash.ConfigureCashFlowClassification(CashFlowAccountType.Cash);
        var income = Account.Create(incomeAccountId, bookId, "4000", "Service income", AccountType.Income, now);
        var entry = JournalEntry.Post(
            journalEntryId,
            bookId,
            now,
            "Customer receipt",
            [
                new JournalLine(cashAccountId, PostingSide.Debit, new Money(100m, "USD")),
                new JournalLine(incomeAccountId, PostingSide.Credit, new Money(100m, "USD"))
            ]);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(book);
            setup.Accounts.AddRange(cash, income);
            setup.JournalEntries.Add(entry);
            await setup.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ArtaFin"] = _connectionString
            })
            .Build();
        services.AddApplication();
        services.AddInfrastructure(configuration);
        services.AddScoped<ICurrentUser>(_ => new TestCurrentUser(ownerId));

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();

        var draft = await service.CreateDraftAsync(
            bookId, journalEntryId, 1, CancellationToken.None);

        Assert.Equal("Draft", draft.Status);
        Assert.Equal(100m, draft.SourceAmount);
        Assert.Equal(100m, draft.RemainingAmount);

        await service.AddAllocationAsync(
            bookId, draft.Id,
            new AddCashFlowAllocationInput(60m, CashFlowActivity.Operating,
                "CUSTOMER_RECEIPTS", 2, "Operating cash receipt"),
            CancellationToken.None);

        var incomplete = await service.GetAsync(bookId, draft.Id, CancellationToken.None);
        Assert.Equal(60m, incomplete.AllocatedAmount);
        Assert.Equal(40m, incomplete.RemainingAmount);

        await Assert.ThrowsAsync<DomainException>(() =>
            service.FinalizeAsync(bookId, draft.Id, CancellationToken.None));

        await service.AddAllocationAsync(
            bookId, draft.Id,
            new AddCashFlowAllocationInput(40m, CashFlowActivity.Operating,
                "CUSTOMER_RECEIPTS", 2, null),
            CancellationToken.None);

        var finalized = await service.FinalizeAsync(
            bookId, draft.Id, CancellationToken.None);

        Assert.Equal("Finalized", finalized.Status);
        Assert.Equal(100m, finalized.AllocatedAmount);
        Assert.Equal(0m, finalized.RemainingAmount);
        Assert.Equal(2, finalized.Allocations.Count);

        await Assert.ThrowsAsync<CashFlowAllocationStateConflictException>(() =>
            service.AddAllocationAsync(
                bookId, draft.Id,
                new AddCashFlowAllocationInput(1m, CashFlowActivity.Operating,
                    "LATE_EDIT", 2, null),
                CancellationToken.None));

        var revision = await service.CreateRevisionAsync(
            bookId, draft.Id, CancellationToken.None);
        Assert.Equal(2, revision.Version);
        Assert.Equal(draft.Id, revision.SupersedesAllocationSetId);
        Assert.Equal("Draft", revision.Status);

        await service.AddAllocationAsync(
            bookId, revision.Id,
            new AddCashFlowAllocationInput(100m, CashFlowActivity.Operating,
                "CUSTOMER_RECEIPTS", 2, "RECLASSIFIED"),
            CancellationToken.None);

        var revised = await service.FinalizeAsync(
            bookId, revision.Id, CancellationToken.None);

        Assert.Equal("Finalized", revised.Status);
        Assert.Equal(100m, revised.AllocatedAmount);

        var oldVersion = await service.GetAsync(bookId, draft.Id, CancellationToken.None);
        Assert.Equal("Superseded", oldVersion.Status);
        Assert.Equal(2, oldVersion.Allocations.Count);

        var history = await service.GetHistoryAsync(
            bookId, journalEntryId, 1, CancellationToken.None);
        Assert.Equal(2, history.Count);
        Assert.Equal(new[] { "Superseded", "Finalized" },
            history.Select(version => version.Status).ToArray());
    }

    [Fact]
    public async Task CreateDraft_RejectsJournalLinesFromNonCashAccounts()
    {
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var bankAccountId = Guid.NewGuid();
        var incomeAccountId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(bookId, ownerId, "Non-cash test", "USD", now));
            setup.Accounts.AddRange(
                Account.Create(bankAccountId, bookId, "1100", "Unclassified bank", AccountType.Asset, now),
                Account.Create(incomeAccountId, bookId, "4000", "Income", AccountType.Income, now));
            setup.JournalEntries.Add(JournalEntry.Post(
                entryId, bookId, now, "Receipt",
                [
                    new JournalLine(bankAccountId, PostingSide.Debit, new Money(25m, "USD")),
                    new JournalLine(incomeAccountId, PostingSide.Credit, new Money(25m, "USD"))
                ]));
            await setup.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ArtaFin"] = _connectionString
            })
            .Build();
        services.AddApplication();
        services.AddInfrastructure(configuration);
        services.AddScoped<ICurrentUser>(_ => new TestCurrentUser(ownerId));

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();

        await Assert.ThrowsAsync<CashFlowSourceLineInvalidException>(() =>
            service.CreateDraftAsync(bookId, entryId, 1, CancellationToken.None));
    }


    [Fact]
    public async Task AddAllocation_RejectsTransfersBetweenCashAndCashEquivalents()
    {
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var savingsId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        var cash = Account.Create(cashId, bookId, "1000", "Cash", AccountType.Asset, now);
        cash.ConfigureCashFlowClassification(CashFlowAccountType.Cash);
        var savings = Account.Create(savingsId, bookId, "1010", "Savings", AccountType.Asset, now);
        savings.ConfigureCashFlowClassification(CashFlowAccountType.Cash);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(bookId, ownerId, "Internal transfer test", "USD", now));
            setup.Accounts.AddRange(cash, savings);
            setup.JournalEntries.Add(JournalEntry.Post(
                entryId, bookId, now, "Move cash to savings",
                [
                    new JournalLine(cashId, PostingSide.Debit, new Money(50m, "USD")),
                    new JournalLine(savingsId, PostingSide.Credit, new Money(50m, "USD"))
                ]));
            await setup.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ArtaFin"] = _connectionString
            })
            .Build();
        services.AddApplication();
        services.AddInfrastructure(configuration);
        services.AddScoped<ICurrentUser>(_ => new TestCurrentUser(ownerId));

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();

        var draft = await service.CreateDraftAsync(bookId, entryId, 1, CancellationToken.None);

        await Assert.ThrowsAsync<CashFlowSourceLineInvalidException>(() =>
            service.AddAllocationAsync(
                bookId, draft.Id,
                new AddCashFlowAllocationInput(50m, CashFlowActivity.Operating,
                    "INTERNAL_TRANSFER", 2, null),
                CancellationToken.None));
    }


    [Fact]
    public async Task AllocationAccess_RejectsViewerAndRevokedAccountant()
    {
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var viewerId = Guid.NewGuid();
        var revokedAccountantId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var incomeId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        var cash = Account.Create(cashId, bookId, "1000", "Cash", AccountType.Asset, now);
        cash.ConfigureCashFlowClassification(CashFlowAccountType.Cash);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(
                bookId, ownerId, "Cash-flow allocation authorization", "USD", now));
            setup.Users.AddRange(
                ArtaFin.Domain.Security.AppUser.Register(viewerId, "cash-flow-viewer@example.com", now),
                ArtaFin.Domain.Security.AppUser.Register(revokedAccountantId, "cash-flow-revoked@example.com", now));
            setup.FinancialBookMembers.AddRange(
                FinancialBookMember.Grant(
                    Guid.NewGuid(), bookId, viewerId, FinancialBookRole.Viewer, now),
                CreateRevokedAccountant(bookId, revokedAccountantId, now));
            setup.Accounts.AddRange(
                cash,
                Account.Create(incomeId, bookId, "4000", "Income", AccountType.Income, now));
            setup.JournalEntries.Add(JournalEntry.Post(
                entryId, bookId, now, "Authorization test",
                [
                    new JournalLine(cashId, PostingSide.Debit, new Money(100m, "USD")),
                    new JournalLine(incomeId, PostingSide.Credit, new Money(100m, "USD"))
                ]));
            await setup.SaveChangesAsync();
        }

        ServiceProvider BuildProvider(Guid userId)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:ArtaFin"] = _connectionString
                })
                .Build();
            var services = new ServiceCollection();
            services.AddApplication();
            services.AddInfrastructure(configuration);
            services.AddScoped<ICurrentUser>(_ => new TestCurrentUser(userId));
            return services.BuildServiceProvider();
        }

        await using var ownerProvider = BuildProvider(ownerId);
        await using var ownerScope = ownerProvider.CreateAsyncScope();
        var ownerService = ownerScope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();
        var draft = await ownerService.CreateDraftAsync(bookId, entryId, 1, CancellationToken.None);

        await using var viewerProvider = BuildProvider(viewerId);
        await using var viewerScope = viewerProvider.CreateAsyncScope();
        var viewerService = viewerScope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();

        await Assert.ThrowsAsync<JournalEntryAccessDeniedException>(() =>
            viewerService.GetAsync(bookId, draft.Id, CancellationToken.None));
        await Assert.ThrowsAsync<JournalEntryAccessDeniedException>(() =>
            viewerService.AddAllocationAsync(
                bookId, draft.Id,
                new AddCashFlowAllocationInput(100m, CashFlowActivity.Operating,
                    "CUSTOMER_RECEIPTS", 2, null),
                CancellationToken.None));
        await Assert.ThrowsAsync<JournalEntryAccessDeniedException>(() =>
            viewerService.GetHistoryAsync(bookId, entryId, 1, CancellationToken.None));

        await using var revokedProvider = BuildProvider(revokedAccountantId);
        await using var revokedScope = revokedProvider.CreateAsyncScope();
        var revokedService = revokedScope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();

        await Assert.ThrowsAsync<JournalEntryAccessDeniedException>(() =>
            revokedService.CreateDraftAsync(bookId, entryId, 2, CancellationToken.None));
    }

    private static FinancialBookMember CreateRevokedAccountant(
        Guid bookId,
        Guid userId,
        DateTimeOffset now)
    {
        var member = FinancialBookMember.Grant(
            Guid.NewGuid(), bookId, userId, FinancialBookRole.Accountant, now.AddMinutes(-10));
        member.Revoke(now.AddMinutes(-1));
        return member;
    }

    [Fact]
    public async Task RemovingOrCancellingDraftReleasesCapacity_ButRevisionDraftKeepsFinalizedCapacityReserved()
    {
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var firstCashId = Guid.NewGuid();
        var secondCashId = Guid.NewGuid();
        var firstIncomeId = Guid.NewGuid();
        var secondIncomeId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        var firstCash = Account.Create(firstCashId, bookId, "1000", "Cash A", AccountType.Asset, now);
        firstCash.ConfigureCashFlowClassification(CashFlowAccountType.Cash);
        var secondCash = Account.Create(secondCashId, bookId, "1010", "Cash B", AccountType.Asset, now);
        secondCash.ConfigureCashFlowClassification(CashFlowAccountType.Cash);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(bookId, ownerId, "Allocation capacity lifecycle", "USD", now));
            setup.Accounts.AddRange(
                firstCash,
                secondCash,
                Account.Create(firstIncomeId, bookId, "4000", "Income A", AccountType.Income, now),
                Account.Create(secondIncomeId, bookId, "4010", "Income B", AccountType.Income, now));
            setup.JournalEntries.Add(JournalEntry.Post(
                entryId, bookId, now, "Two cash sources and two counterpart lines",
                [
                    new JournalLine(firstCashId, PostingSide.Debit, new Money(100m, "USD")),
                    new JournalLine(secondCashId, PostingSide.Debit, new Money(100m, "USD")),
                    new JournalLine(firstIncomeId, PostingSide.Credit, new Money(100m, "USD")),
                    new JournalLine(secondIncomeId, PostingSide.Credit, new Money(100m, "USD"))
                ]));
            await setup.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ArtaFin"] = _connectionString
            })
            .Build();
        services.AddApplication();
        services.AddInfrastructure(configuration);
        services.AddScoped<ICurrentUser>(_ => new TestCurrentUser(ownerId));

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();

        var firstDraft = await service.CreateDraftAsync(bookId, entryId, 1, CancellationToken.None);
        var secondDraft = await service.CreateDraftAsync(bookId, entryId, 2, CancellationToken.None);

        await service.AddAllocationAsync(
            bookId, firstDraft.Id,
            new AddCashFlowAllocationInput(60m, CashFlowActivity.Operating,
                "CUSTOMER_RECEIPTS", 3, null),
            CancellationToken.None);

        await Assert.ThrowsAsync<DomainException>(() =>
            service.AddAllocationAsync(
                bookId, secondDraft.Id,
                new AddCashFlowAllocationInput(50m, CashFlowActivity.Operating,
                    "CUSTOMER_RECEIPTS", 3, null),
                CancellationToken.None));

        var firstWithAllocation = await service.GetAsync(bookId, firstDraft.Id, CancellationToken.None);
        var allocationId = Assert.Single(firstWithAllocation.Allocations).Id;
        await service.RemoveAllocationAsync(
            bookId, firstDraft.Id, allocationId, CancellationToken.None);

        await service.AddAllocationAsync(
            bookId, secondDraft.Id,
            new AddCashFlowAllocationInput(100m, CashFlowActivity.Operating,
                "CUSTOMER_RECEIPTS", 3, null),
            CancellationToken.None);

        await service.CancelDraftAsync(bookId, secondDraft.Id, CancellationToken.None);

        await service.AddAllocationAsync(
            bookId, firstDraft.Id,
            new AddCashFlowAllocationInput(100m, CashFlowActivity.Operating,
                "CUSTOMER_RECEIPTS", 3, null),
            CancellationToken.None);
        var finalized = await service.FinalizeAsync(bookId, firstDraft.Id, CancellationToken.None);
        Assert.Equal("Finalized", finalized.Status);

        var revision = await service.CreateRevisionAsync(bookId, firstDraft.Id, CancellationToken.None);
        var revisionDraft = await service.GetAsync(bookId, revision.Id, CancellationToken.None);
        Assert.Empty(revisionDraft.Allocations);

        var secondDraftAfterFinalization = await service.CreateDraftAsync(
            bookId, entryId, 2, CancellationToken.None);

        await Assert.ThrowsAsync<DomainException>(() =>
            service.AddAllocationAsync(
                bookId, secondDraftAfterFinalization.Id,
                new AddCashFlowAllocationInput(1m, CashFlowActivity.Operating,
                    "CUSTOMER_RECEIPTS", 3, null),
                CancellationToken.None));

        await service.CancelDraftAsync(bookId, revision.Id, CancellationToken.None);

        await Assert.ThrowsAsync<DomainException>(() =>
            service.AddAllocationAsync(
                bookId, secondDraftAfterFinalization.Id,
                new AddCashFlowAllocationInput(1m, CashFlowActivity.Operating,
                    "CUSTOMER_RECEIPTS", 3, null),
                CancellationToken.None));

        var history = await service.GetHistoryAsync(bookId, entryId, 1, CancellationToken.None);
        var historicalFinalized = Assert.Single(history);
        Assert.Equal(firstDraft.Id, historicalFinalized.Id);
        Assert.Equal("Finalized", historicalFinalized.Status);
        Assert.Equal(100m, historicalFinalized.AllocatedAmount);
    }

    [Fact]
    public async Task AllocationsAcrossCashSourceLines_ShareCounterpartCapacityIncludingDrafts()
    {
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var firstCashId = Guid.NewGuid();
        var secondCashId = Guid.NewGuid();
        var incomeId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        var firstCash = Account.Create(firstCashId, bookId, "1000", "Cash A", AccountType.Asset, now);
        firstCash.ConfigureCashFlowClassification(CashFlowAccountType.Cash);
        var secondCash = Account.Create(secondCashId, bookId, "1010", "Cash B", AccountType.Asset, now);
        secondCash.ConfigureCashFlowClassification(CashFlowAccountType.Cash);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(bookId, ownerId, "Shared counterpart capacity", "USD", now));
            setup.Accounts.AddRange(
                firstCash,
                secondCash,
                Account.Create(incomeId, bookId, "4000", "Income", AccountType.Income, now));
            setup.JournalEntries.Add(JournalEntry.Post(
                entryId, bookId, now, "Two cash sources and one counterpart",
                [
                    new JournalLine(firstCashId, PostingSide.Debit, new Money(60m, "USD")),
                    new JournalLine(secondCashId, PostingSide.Debit, new Money(40m, "USD")),
                    new JournalLine(incomeId, PostingSide.Credit, new Money(100m, "USD"))
                ]));
            await setup.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ArtaFin"] = _connectionString
            })
            .Build();
        services.AddApplication();
        services.AddInfrastructure(configuration);
        services.AddScoped<ICurrentUser>(_ => new TestCurrentUser(ownerId));

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();

        var firstDraft = await service.CreateDraftAsync(
            bookId, entryId, 1, CancellationToken.None);
        var secondDraft = await service.CreateDraftAsync(
            bookId, entryId, 2, CancellationToken.None);

        await service.AddAllocationAsync(
            bookId, firstDraft.Id,
            new AddCashFlowAllocationInput(60m, CashFlowActivity.Operating,
                "CUSTOMER_RECEIPTS", 3, null),
            CancellationToken.None);

        await Assert.ThrowsAsync<DomainException>(() =>
            service.AddAllocationAsync(
                bookId, secondDraft.Id,
                new AddCashFlowAllocationInput(41m, CashFlowActivity.Operating,
                    "CUSTOMER_RECEIPTS", 3, null),
                CancellationToken.None));

        await service.AddAllocationAsync(
            bookId, secondDraft.Id,
            new AddCashFlowAllocationInput(40m, CashFlowActivity.Operating,
                "CUSTOMER_RECEIPTS", 3, null),
            CancellationToken.None);

        var secondFinalized = await service.FinalizeAsync(
            bookId, secondDraft.Id, CancellationToken.None);
        var firstFinalized = await service.FinalizeAsync(
            bookId, firstDraft.Id, CancellationToken.None);

        Assert.Equal("Finalized", secondFinalized.Status);
        Assert.Equal(40m, secondFinalized.AllocatedAmount);
        Assert.Equal("Finalized", firstFinalized.Status);
        Assert.Equal(60m, firstFinalized.AllocatedAmount);
        Assert.Equal(100m, secondFinalized.AllocatedAmount + firstFinalized.AllocatedAmount);
    }

    [Fact]
    public async Task ConcurrentAllocationsAcrossCashSourceLines_CannotOverAllocateSharedCounterpart()
    {
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var firstCashId = Guid.NewGuid();
        var secondCashId = Guid.NewGuid();
        var incomeId = Guid.NewGuid();
        var otherIncomeId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        var firstCash = Account.Create(firstCashId, bookId, "1000", "Cash A", AccountType.Asset, now);
        firstCash.ConfigureCashFlowClassification(CashFlowAccountType.Cash);
        var secondCash = Account.Create(secondCashId, bookId, "1010", "Cash B", AccountType.Asset, now);
        secondCash.ConfigureCashFlowClassification(CashFlowAccountType.Cash);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(bookId, ownerId, "Concurrent shared counterpart test", "USD", now));
            setup.Accounts.AddRange(
                firstCash,
                secondCash,
                Account.Create(incomeId, bookId, "4000", "Shared income", AccountType.Income, now),
                Account.Create(otherIncomeId, bookId, "4010", "Other income", AccountType.Income, now));
            setup.JournalEntries.Add(JournalEntry.Post(
                entryId, bookId, now, "Concurrent allocations from separate cash lines",
                [
                    new JournalLine(firstCashId, PostingSide.Debit, new Money(100m, "USD")),
                    new JournalLine(secondCashId, PostingSide.Debit, new Money(100m, "USD")),
                    new JournalLine(incomeId, PostingSide.Credit, new Money(150m, "USD")),
                    new JournalLine(otherIncomeId, PostingSide.Credit, new Money(50m, "USD"))
                ]));
            await setup.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ArtaFin"] = _connectionString
            })
            .Build();
        services.AddApplication();
        services.AddInfrastructure(configuration);
        services.AddScoped<ICurrentUser>(_ => new TestCurrentUser(ownerId));

        await using var provider = services.BuildServiceProvider();
        await using var setupScope = provider.CreateAsyncScope();
        var setupService = setupScope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();

        var firstDraft = await setupService.CreateDraftAsync(bookId, entryId, 1, CancellationToken.None);
        var secondDraft = await setupService.CreateDraftAsync(bookId, entryId, 2, CancellationToken.None);

        async Task<bool> TryAllocateAsync(Guid allocationSetId)
        {
            await using var scope = provider.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();
            try
            {
                await service.AddAllocationAsync(
                    bookId, allocationSetId,
                    new AddCashFlowAllocationInput(100m, CashFlowActivity.Operating,
                        "CUSTOMER_RECEIPTS", 3, null),
                    CancellationToken.None);
                return true;
            }
            catch (DomainException)
            {
                return false;
            }
        }

        var outcomes = await Task.WhenAll(
            TryAllocateAsync(firstDraft.Id),
            TryAllocateAsync(secondDraft.Id));

        Assert.Single(outcomes, succeeded => succeeded);
        Assert.Single(outcomes, succeeded => !succeeded);

        var firstPersisted = await setupService.GetAsync(bookId, firstDraft.Id, CancellationToken.None);
        var secondPersisted = await setupService.GetAsync(bookId, secondDraft.Id, CancellationToken.None);
        Assert.Equal(100m, firstPersisted.AllocatedAmount + secondPersisted.AllocatedAmount);
        Assert.Contains(
            new[] { firstPersisted.AllocatedAmount, secondPersisted.AllocatedAmount },
            amount => amount == 100m);
        Assert.Contains(
            new[] { firstPersisted.AllocatedAmount, secondPersisted.AllocatedAmount },
            amount => amount == 0m);
    }

    [Fact]
    public async Task ConcurrentAllocations_CannotOverAllocateOneSourceLine()
    {
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var incomeId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        var cash = Account.Create(cashId, bookId, "1000", "Cash", AccountType.Asset, now);
        cash.ConfigureCashFlowClassification(CashFlowAccountType.Cash);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(bookId, ownerId, "Concurrent allocation test", "USD", now));
            setup.Accounts.AddRange(
                cash,
                Account.Create(incomeId, bookId, "4000", "Income", AccountType.Income, now));
            setup.JournalEntries.Add(JournalEntry.Post(
                entryId, bookId, now, "Receipt",
                [
                    new JournalLine(cashId, PostingSide.Debit, new Money(100m, "USD")),
                    new JournalLine(incomeId, PostingSide.Credit, new Money(100m, "USD"))
                ]));
            await setup.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ArtaFin"] = _connectionString
            })
            .Build();
        services.AddApplication();
        services.AddInfrastructure(configuration);
        services.AddScoped<ICurrentUser>(_ => new TestCurrentUser(ownerId));

        await using var provider = services.BuildServiceProvider();
        await using var setupScope = provider.CreateAsyncScope();
        var setupService = setupScope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();
        var draft = await setupService.CreateDraftAsync(bookId, entryId, 1, CancellationToken.None);

        async Task<bool> TryAllocateAsync()
        {
            await using var scope = provider.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();
            try
            {
                await service.AddAllocationAsync(
                    bookId, draft.Id,
                    new AddCashFlowAllocationInput(60m, CashFlowActivity.Operating,
                        "CUSTOMER_RECEIPTS", 2, null),
                    CancellationToken.None);
                return true;
            }
            catch (DomainException)
            {
                return false;
            }
        }

        var outcomes = await Task.WhenAll(TryAllocateAsync(), TryAllocateAsync());

        Assert.Single(outcomes, succeeded => succeeded);
        Assert.Single(outcomes, succeeded => !succeeded);

        var persisted = await setupService.GetAsync(bookId, draft.Id, CancellationToken.None);
        Assert.Equal(60m, persisted.AllocatedAmount);
        Assert.Equal(40m, persisted.RemainingAmount);
    }

    [Fact]
    public async Task AllocationAccess_DoesNotExposeDataAcrossFinancialBooks()
    {
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var otherOwnerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var otherBookId = Guid.NewGuid();
        var cashId = Guid.NewGuid();
        var incomeId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        var cash = Account.Create(cashId, bookId, "1000", "Cash", AccountType.Asset, now);
        cash.ConfigureCashFlowClassification(CashFlowAccountType.Cash);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.AddRange(
                FinancialBook.Create(bookId, ownerId, "Allocation tenant A", "USD", now),
                FinancialBook.Create(otherBookId, otherOwnerId, "Allocation tenant B", "USD", now));
            setup.Accounts.AddRange(
                cash,
                Account.Create(incomeId, bookId, "4000", "Income", AccountType.Income, now));
            setup.JournalEntries.Add(JournalEntry.Post(
                entryId, bookId, now, "Tenant isolation receipt",
                [
                    new JournalLine(cashId, PostingSide.Debit, new Money(100m, "USD")),
                    new JournalLine(incomeId, PostingSide.Credit, new Money(100m, "USD"))
                ]));
            await setup.SaveChangesAsync();
        }

        ServiceProvider BuildProvider(Guid userId)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:ArtaFin"] = _connectionString
                })
                .Build();
            var services = new ServiceCollection();
            services.AddApplication();
            services.AddInfrastructure(configuration);
            services.AddScoped<ICurrentUser>(_ => new TestCurrentUser(userId));
            return services.BuildServiceProvider();
        }

        await using var ownerProvider = BuildProvider(ownerId);
        await using var ownerScope = ownerProvider.CreateAsyncScope();
        var ownerService = ownerScope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();
        var draft = await ownerService.CreateDraftAsync(bookId, entryId, 1, CancellationToken.None);

        await using var otherOwnerProvider = BuildProvider(otherOwnerId);
        await using var otherOwnerScope = otherOwnerProvider.CreateAsyncScope();
        var otherOwnerService = otherOwnerScope.ServiceProvider.GetRequiredService<CashFlowAllocationService>();

        await Assert.ThrowsAsync<JournalEntryAccessDeniedException>(() =>
            otherOwnerService.GetAsync(bookId, draft.Id, CancellationToken.None));
        await Assert.ThrowsAsync<JournalEntryAccessDeniedException>(() =>
            otherOwnerService.GetHistoryAsync(bookId, entryId, 1, CancellationToken.None));

        // Authorization is evaluated before resource lookup so an inaccessible
        // financial book is consistently hidden as an access-denied condition.
        await Assert.ThrowsAsync<JournalEntryAccessDeniedException>(() =>
            ownerService.GetAsync(otherBookId, draft.Id, CancellationToken.None));
        await Assert.ThrowsAsync<JournalEntryAccessDeniedException>(() =>
            ownerService.GetHistoryAsync(otherBookId, entryId, 1, CancellationToken.None));
    }

    public async Task DisposeAsync()
    {
        await using var context = new ArtaFinDbContext(_options);
        await context.Database.EnsureDeletedAsync();
    }

    private sealed class TestCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId { get; } = userId;
    }
}
