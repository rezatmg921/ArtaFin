using ArtaFin.Application;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Application.Features.Reports.GetGeneralLedgerReconciliation;
using ArtaFin.Domain.Finance;
using ArtaFin.Domain.Security;
using ArtaFin.Infrastructure;
using ArtaFin.Infrastructure.Persistence;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ArtaFin.Infrastructure.IntegrationTests;

public sealed class GeneralLedgerReconciliationIntegrationTests : IAsyncLifetime
{
    private readonly string _connectionString;
    private readonly DbContextOptions<ArtaFinDbContext> _options;

    public GeneralLedgerReconciliationIntegrationTests()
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
    public async Task Handle_ReconcilesSqlServerData_AndExcludesPostingAtExclusiveEnd()
    {
        var from = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var book = FinancialBook.Create(bookId, ownerId, "General ledger reconciliation integration", "USD", from.AddDays(-30));

        var cash = Account.Create(Guid.NewGuid(), bookId, "1000", "Cash", AccountType.Asset, from.AddDays(-30));
        var capital = Account.Create(Guid.NewGuid(), bookId, "3000", "Capital", AccountType.Equity, from.AddDays(-30));
        var drawings = Account.Create(Guid.NewGuid(), bookId, "3002", "Owner drawings", AccountType.Equity, from.AddDays(-30));
        var income = Account.Create(Guid.NewGuid(), bookId, "4000", "Sales", AccountType.Income, from.AddDays(-30));
        var expense = Account.Create(Guid.NewGuid(), bookId, "6000", "Rent", AccountType.Expense, from.AddDays(-30));

        var entries = new[]
        {
            JournalEntry.Post(Guid.NewGuid(), bookId, from.AddDays(1), "Owner contribution",
            [
                new JournalLine(cash.Id, PostingSide.Debit, new Money(1_000m, "USD")),
                new JournalLine(capital.Id, PostingSide.Credit, new Money(1_000m, "USD"), EquityMovementType.OwnerContribution)
            ]),
            JournalEntry.Post(Guid.NewGuid(), bookId, from.AddDays(2), "Owner drawings",
            [
                new JournalLine(drawings.Id, PostingSide.Debit, new Money(200m, "USD"), EquityMovementType.OwnerDistribution),
                new JournalLine(cash.Id, PostingSide.Credit, new Money(200m, "USD"))
            ]),
            JournalEntry.Post(Guid.NewGuid(), bookId, from.AddDays(3), "Sales",
            [
                new JournalLine(cash.Id, PostingSide.Debit, new Money(500m, "USD")),
                new JournalLine(income.Id, PostingSide.Credit, new Money(500m, "USD"))
            ]),
            JournalEntry.Post(Guid.NewGuid(), bookId, from.AddDays(4), "Rent",
            [
                new JournalLine(expense.Id, PostingSide.Debit, new Money(150m, "USD")),
                new JournalLine(cash.Id, PostingSide.Credit, new Money(150m, "USD"))
            ]),
            // This balanced posting is exactly at the exclusive period end and must not be included.
            JournalEntry.Post(Guid.NewGuid(), bookId, to, "Posting at exclusive end",
            [
                new JournalLine(cash.Id, PostingSide.Debit, new Money(50m, "USD")),
                new JournalLine(capital.Id, PostingSide.Credit, new Money(50m, "USD"), EquityMovementType.OwnerContribution)
            ])
        };

        await using (var write = new ArtaFinDbContext(_options))
        {
            write.FinancialBooks.Add(book);
            write.Accounts.AddRange(cash, capital, drawings, income, expense);
            write.JournalEntries.AddRange(entries);
            await write.SaveChangesAsync();
        }

        await using var provider = CreateProvider(ownerId);
        await using var scope = provider.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var result = await sender.Send(
            new GetGeneralLedgerReconciliationQuery(bookId, from, to),
            CancellationToken.None);

        Assert.Equal(from, result.From);
        Assert.Equal(to, result.To);
        Assert.Equal(to, result.TrialBalanceAsOf);
        Assert.Equal("USD", result.Currency);

        var capitalResult = Assert.Single(result.EquityAccounts, x => x.AccountId == capital.Id);
        Assert.Equal(1_000m, capitalResult.ExpectedBalance);
        Assert.Equal(1_000m, capitalResult.LedgerBalance);
        Assert.True(capitalResult.IsReconciled);

        var drawingsResult = Assert.Single(result.EquityAccounts, x => x.AccountId == drawings.Id);
        Assert.Equal(-200m, drawingsResult.ExpectedBalance);
        Assert.Equal(-200m, drawingsResult.LedgerBalance);
        Assert.True(drawingsResult.IsReconciled);

        Assert.Equal(800m, result.ExpectedEquity);
        Assert.Equal(800m, result.LedgerEquity);
        Assert.Equal(0m, result.EquityDifference);
        Assert.Equal(350m, result.ExpectedUnclosedNetIncome);
        Assert.Equal(350m, result.LedgerUnclosedNetIncome);
        Assert.Equal(0m, result.UnclosedNetIncomeDifference);
        Assert.Equal(1_150m, result.ExpectedTotalEquity);
        Assert.Equal(1_150m, result.LedgerTotalEquity);
        Assert.Equal(0m, result.TotalEquityDifference);
        Assert.True(result.IsReconciled);
    }

    [Fact]
    public async Task Handle_DeniesUserWhoIsNotOwnerOrBookMember()
    {
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var bookId = Guid.NewGuid();

        await using (var write = new ArtaFinDbContext(_options))
        {
            write.FinancialBooks.Add(FinancialBook.Create(
                bookId, ownerId, "Private reconciliation book", "USD", now));
            await write.SaveChangesAsync();
        }

        await using var provider = CreateProvider(otherUserId);
        await using var scope = provider.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        await Assert.ThrowsAsync<FinancialBookAccessDeniedException>(() =>
            sender.Send(
                new GetGeneralLedgerReconciliationQuery(bookId, now.AddDays(-1), now.AddDays(1)),
                CancellationToken.None));
    }

    [Theory]
    [InlineData(FinancialBookRole.Accountant)]
    [InlineData(FinancialBookRole.Auditor)]
    [InlineData(FinancialBookRole.Viewer)]
    public async Task Handle_AllowsActiveMembersToReadReport(FinancialBookRole role)
    {
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var book = FinancialBook.Create(
            bookId, ownerId, $"Active {role} reconciliation", "USD", now.AddDays(-2));
        var member = FinancialBookMember.Grant(
            Guid.NewGuid(), bookId, memberId, role, now.AddDays(-2));

        await using (var write = new ArtaFinDbContext(_options))
        {
            write.FinancialBooks.Add(book);
            write.Users.Add(AppUser.Register(
                memberId, $"active-{role}-{Guid.NewGuid():N}@example.com", now.AddDays(-2)));
            write.FinancialBookMembers.Add(member);
            await write.SaveChangesAsync();
        }

        await using var provider = CreateProvider(memberId);
        await using var scope = provider.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var result = await sender.Send(
            new GetGeneralLedgerReconciliationQuery(
                bookId, now.AddDays(-1), now.AddDays(1)),
            CancellationToken.None);

        Assert.True(result.IsReconciled);
        Assert.Empty(result.EquityAccounts);
    }

    [Fact]
    public async Task Handle_DeniesRevokedBookMember()
    {
        var now = DateTimeOffset.UtcNow;
        var ownerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var book = FinancialBook.Create(bookId, ownerId, "Revoked member reconciliation", "USD", now.AddDays(-2));
        var member = FinancialBookMember.Grant(
            Guid.NewGuid(), bookId, memberId, FinancialBookRole.Auditor, now.AddDays(-2));
        member.Revoke(now.AddMinutes(-1));

        await using (var write = new ArtaFinDbContext(_options))
        {
            write.FinancialBooks.Add(book);
            write.Users.Add(AppUser.Register(memberId, "revoked-auditor@example.com", now.AddDays(-2)));
            write.FinancialBookMembers.Add(member);
            await write.SaveChangesAsync();
        }

        await using var provider = CreateProvider(memberId);
        await using var scope = provider.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        await Assert.ThrowsAsync<FinancialBookAccessDeniedException>(() =>
            sender.Send(
                new GetGeneralLedgerReconciliationQuery(bookId, now.AddDays(-1), now.AddDays(1)),
                CancellationToken.None));
    }

    public async Task DisposeAsync()
    {
        await using var context = new ArtaFinDbContext(_options);
        await context.Database.EnsureDeletedAsync();
    }

    private ServiceProvider CreateProvider(Guid currentUserId)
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
        services.AddScoped<ICurrentUser>(_ => new TestCurrentUser(currentUserId));
        return services.BuildServiceProvider();
    }

    private sealed class TestCurrentUser(Guid userId) : ICurrentUser
    {
        public Guid UserId { get; } = userId;
    }
}
