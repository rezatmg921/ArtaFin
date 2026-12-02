using ArtaFin.Domain.Finance;
using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ArtaFin.Infrastructure.IntegrationTests;

public sealed class AccountHierarchyChangePersistenceIntegrationTests : IAsyncLifetime
{
    private readonly DbContextOptions<ArtaFinDbContext> _options;

    public AccountHierarchyChangePersistenceIntegrationTests()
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
    public async Task SaveAndReload_PreservesAccountHierarchyChangeAudit()
    {
        var bookId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var previousParentId = Guid.NewGuid();
        var newParentId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var changeId = Guid.NewGuid();
        var occurredAt = new DateTimeOffset(2026, 12, 2, 9, 30, 0, TimeSpan.Zero);
        const string reason = "تفکیک ساختار حساب‌های دریافتنی";

        await using (var write = new ArtaFinDbContext(_options))
        {
            write.AccountHierarchyChanges.Add(AccountHierarchyChange.Record(
                changeId,
                bookId,
                accountId,
                previousParentId,
                newParentId,
                userId,
                occurredAt,
                reason));

            await write.SaveChangesAsync();
        }

        await using var read = new ArtaFinDbContext(_options);
        var persisted = await read.AccountHierarchyChanges
            .AsNoTracking()
            .SingleAsync(change => change.Id == changeId);

        Assert.Equal(bookId, persisted.FinancialBookId);
        Assert.Equal(accountId, persisted.AccountId);
        Assert.Equal(previousParentId, persisted.PreviousParentAccountId);
        Assert.Equal(newParentId, persisted.NewParentAccountId);
        Assert.Equal(userId, persisted.PerformedByUserId);
        Assert.Equal(occurredAt, persisted.OccurredAt);
        Assert.Equal(reason, persisted.Reason);
    }

    [Fact]
    public async Task SaveAndReload_PreservesMultipleChangesInOccurrenceOrder()
    {
        var bookId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var firstAt = new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
        var secondAt = firstAt.AddMinutes(15);

        await using (var write = new ArtaFinDbContext(_options))
        {
            write.AccountHierarchyChanges.AddRange(
                AccountHierarchyChange.Record(
                    firstId, bookId, accountId, null, Guid.NewGuid(),
                    Guid.NewGuid(), firstAt, "ایجاد والد اولیه"),
                AccountHierarchyChange.Record(
                    secondId, bookId, accountId, Guid.NewGuid(), null,
                    Guid.NewGuid(), secondAt, "حذف والد"));

            await write.SaveChangesAsync();
        }

        await using var read = new ArtaFinDbContext(_options);
        var changes = await read.AccountHierarchyChanges
            .AsNoTracking()
            .Where(change => change.FinancialBookId == bookId && change.AccountId == accountId)
            .OrderBy(change => change.OccurredAt)
            .ToArrayAsync();

        Assert.Equal(new[] { firstId, secondId }, changes.Select(change => change.Id).ToArray());
        Assert.Equal(new[] { firstAt, secondAt }, changes.Select(change => change.OccurredAt).ToArray());
    }

    [Fact]
    public async Task ChangeParent_WhenAuditInsertFails_RollsBackAccountMutation()
    {
        var now = DateTimeOffset.UtcNow;
        var bookId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var duplicateAuditId = Guid.NewGuid();

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(
                bookId, ownerId, "Hierarchy transaction rollback", "USD", now));
            setup.Accounts.AddRange(
                Account.Create(parentId, bookId, "1000", "Parent", AccountType.Asset, now),
                Account.Create(childId, bookId, "1100", "Child", AccountType.Asset, now));
            setup.AccountHierarchyChanges.Add(AccountHierarchyChange.Record(
                duplicateAuditId, Guid.NewGuid(), Guid.NewGuid(), null, Guid.NewGuid(),
                Guid.NewGuid(), now, "Existing audit row"));
            await setup.SaveChangesAsync();
        }

        await using (var operation = new ArtaFinDbContext(_options))
        {
            var child = await operation.Accounts.SingleAsync(account => account.Id == childId);
            var parent = await operation.Accounts.SingleAsync(account => account.Id == parentId);

            await Assert.ThrowsAsync<DbUpdateException>(() =>
                operation.ExecuteInTransactionAsync(async ct =>
                {
                    await operation.AcquireAccountHierarchyLockAsync(bookId, ct);
                    child.ChangeParent(parent, [parent.Id]);
                    operation.AccountHierarchyChanges.Add(AccountHierarchyChange.Record(
                        duplicateAuditId, bookId, childId, null, parentId,
                        ownerId, now.AddMinutes(1), "This insert must fail"));
                    await operation.SaveChangesAsync(ct);
                }, CancellationToken.None));
        }

        await using var verify = new ArtaFinDbContext(_options);
        var persistedChild = await verify.Accounts
            .AsNoTracking()
            .SingleAsync(account => account.Id == childId);

        Assert.Null(persistedChild.ParentAccountId);
        Assert.Equal(1, await verify.AccountHierarchyChanges.CountAsync(
            change => change.Id == duplicateAuditId));
    }

    public async Task DisposeAsync()
    {
        await using var context = new ArtaFinDbContext(_options);
        await context.Database.EnsureDeletedAsync();
    }
}
