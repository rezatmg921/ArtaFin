using ArtaFin.Application.Features.FinancialPeriods;
using ArtaFin.Domain.Finance;
using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ArtaFin.Infrastructure.IntegrationTests;

public sealed class FinancialPeriodEnforcementIntegrationTests : IAsyncLifetime
{
    private readonly DbContextOptions<ArtaFinDbContext> _options;

    public FinancialPeriodEnforcementIntegrationTests()
    {
        _options = new DbContextOptionsBuilder<ArtaFinDbContext>()
            .UseSqlServer(IntegrationTestDatabase.GetConnectionString())
            .Options;
    }

    public async Task InitializeAsync()
    {
        await using var context = new ArtaFinDbContext(_options);
        await context.Database.MigrateAsync();
    }

    [Fact]
    public async Task EnsureAccountingDateIsOpen_WhenDateBelongsToClosedPeriod_RejectsInsideTransaction()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        var book = FinancialBook.Create(bookId, ownerId, "Closed-period integration test", "USD", now);
        var period = FinancialPeriod.Create(Guid.NewGuid(), bookId, "November 2026",
            new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), now);
        period.Close(ownerId, now);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(book);
            setup.FinancialPeriods.Add(period);
            await setup.SaveChangesAsync();
        }

        await using var context = new ArtaFinDbContext(_options);
        await context.ExecuteInTransactionAsync(async cancellationToken =>
        {
            await context.AcquireFinancialBookPeriodLockAsync(bookId, cancellationToken);
            await Assert.ThrowsAsync<FinancialPeriodClosedException>(() =>
                context.EnsureAccountingDateIsOpenAsync(bookId, new DateOnly(2026, 11, 15), cancellationToken));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task EnsureAccountingDateIsOpen_WhenDateBelongsToOpenOrUnconfiguredPeriod_AllowsOperation()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        var book = FinancialBook.Create(bookId, ownerId, "Open-period integration test", "USD", now);
        var period = FinancialPeriod.Create(Guid.NewGuid(), bookId, "November 2026",
            new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), now);

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(book);
            setup.FinancialPeriods.Add(period);
            await setup.SaveChangesAsync();
        }

        await using var context = new ArtaFinDbContext(_options);
        await context.ExecuteInTransactionAsync(async cancellationToken =>
        {
            await context.AcquireFinancialBookPeriodLockAsync(bookId, cancellationToken);
            await context.EnsureAccountingDateIsOpenAsync(bookId, new DateOnly(2026, 11, 15), cancellationToken);
            await context.EnsureAccountingDateIsOpenAsync(bookId, new DateOnly(2026, 12, 15), cancellationToken);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AcquireFinancialBookPeriodLock_RequiresAnActiveTransaction()
    {
        await using var context = new ArtaFinDbContext(_options);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.AcquireFinancialBookPeriodLockAsync(Guid.NewGuid(), CancellationToken.None));
    }

    public Task DisposeAsync() => Task.CompletedTask;
}
