using System.Data;
using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ArtaFin.Infrastructure.IntegrationTests;

public sealed class FinancialBookPeriodLockIntegrationTests : IAsyncLifetime
{
    private readonly DbContextOptions<ArtaFinDbContext> _options;

    public FinancialBookPeriodLockIntegrationTests()
    {
        var connectionString = IntegrationTestDatabase.GetConnectionString();
        _options = new DbContextOptionsBuilder<ArtaFinDbContext>()
            .UseSqlServer(connectionString)
            .Options;
    }

    public async Task InitializeAsync()
    {
        await using var context = new ArtaFinDbContext(_options);
        await context.Database.MigrateAsync();
    }

    [Fact]
    public async Task FinancialBookPeriodLock_IsSharedAcrossContextsAndHeldUntilTransactionCompletes()
    {
        var financialBookId = Guid.NewGuid();
        var secondTransactionStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var secondLockAcquired = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        await using var firstContext = new ArtaFinDbContext(_options);
        await using var firstTransaction = await firstContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable);
        await firstContext.AcquireFinancialBookPeriodLockAsync(
            financialBookId, CancellationToken.None);

        var secondOperation = Task.Run(async () =>
        {
            await using var secondContext = new ArtaFinDbContext(_options);
            await using var secondTransaction = await secondContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable);

            secondTransactionStarted.SetResult();
            await secondContext.AcquireFinancialBookPeriodLockAsync(
                financialBookId, CancellationToken.None);
            secondLockAcquired.SetResult();

            await secondTransaction.CommitAsync();
        });

        await secondTransactionStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(TimeSpan.FromMilliseconds(500));

        Assert.False(
            secondLockAcquired.Task.IsCompleted,
            "A second transaction acquired the same financial-book period lock before the first transaction completed.");

        await firstTransaction.CommitAsync();

        await secondLockAcquired.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await secondOperation.WaitAsync(TimeSpan.FromSeconds(5));
    }


    [Fact]
    public async Task FinancialBookPeriodLock_IsReleasedWhenOwningTransactionRollsBack()
    {
        var financialBookId = Guid.NewGuid();
        var secondTransactionStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var secondLockAcquired = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        await using var firstContext = new ArtaFinDbContext(_options);
        await using var firstTransaction = await firstContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable);
        await firstContext.AcquireFinancialBookPeriodLockAsync(
            financialBookId, CancellationToken.None);

        var secondOperation = Task.Run(async () =>
        {
            await using var secondContext = new ArtaFinDbContext(_options);
            await using var secondTransaction = await secondContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable);

            secondTransactionStarted.SetResult();
            await secondContext.AcquireFinancialBookPeriodLockAsync(
                financialBookId, CancellationToken.None);
            secondLockAcquired.SetResult();

            await secondTransaction.CommitAsync();
        });

        await secondTransactionStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(TimeSpan.FromMilliseconds(500));

        Assert.False(
            secondLockAcquired.Task.IsCompleted,
            "A second transaction acquired the lock before the owning transaction rolled back.");

        await firstTransaction.RollbackAsync();

        await secondLockAcquired.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await secondOperation.WaitAsync(TimeSpan.FromSeconds(5));
    }


    [Fact]
    public async Task FinancialBookPeriodLock_DoesNotBlockAnotherFinancialBook()
    {
        await using var firstContext = new ArtaFinDbContext(_options);
        await using var firstTransaction = await firstContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable);
        await firstContext.AcquireFinancialBookPeriodLockAsync(
            Guid.NewGuid(), CancellationToken.None);

        var secondLockAcquired = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var secondOperation = Task.Run(async () =>
        {
            await using var secondContext = new ArtaFinDbContext(_options);
            await using var secondTransaction = await secondContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable);

            await secondContext.AcquireFinancialBookPeriodLockAsync(
                Guid.NewGuid(), CancellationToken.None);
            secondLockAcquired.SetResult();

            await secondTransaction.CommitAsync();
        });

        await secondLockAcquired.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await secondOperation.WaitAsync(TimeSpan.FromSeconds(5));
    }

    public Task DisposeAsync() => Task.CompletedTask;
}
