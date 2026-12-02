using ArtaFin.Application.Features.Accounts.DeleteAccount;
using ArtaFin.Domain.Common;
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

    [Fact]
    public async Task ConcurrentPosting_WhenPostingAcquiresAccountLockFirst_PreventsHierarchyChange()
    {
        var now = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        var bookId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(
                bookId, ownerId, "Concurrent hierarchy governance", "USD", now));
            setup.Accounts.AddRange(
                Account.Create(childId, bookId, "1000", "Cash", AccountType.Asset, now,
                    AccountBalancePolicy.AllowNegative),
                Account.Create(parentId, bookId, "2000", "Other assets", AccountType.Asset, now,
                    AccountBalancePolicy.AllowNegative));
            await setup.SaveChangesAsync();
        }

        var entry = JournalEntry.Post(
            entryId,
            bookId,
            now,
            "Concurrent posting",
            [
                new JournalLine(childId, PostingSide.Debit, new Money(25m, "USD")),
                new JournalLine(parentId, PostingSide.Credit, new Money(25m, "USD"))
            ]);

        var postingLockAcquired = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var allowPostingToCommit = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var hierarchyAttemptStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var hierarchyChangeRejected = false;

        var postingTask = Task.Run(async () =>
        {
            await using var posting = new ArtaFinDbContext(_options);
            await posting.ExecuteInTransactionAsync(async cancellationToken =>
            {
                // This is the same account-row lock used by the journal-posting workflow.
                await posting.EnsureCanPostAsync(bookId, entry.Lines, cancellationToken);
                postingLockAcquired.SetResult(true);
                await allowPostingToCommit.Task.WaitAsync(cancellationToken);
                posting.JournalEntries.Add(entry);
                await posting.SaveChangesAsync(cancellationToken);
            }, CancellationToken.None);
        });

        await postingLockAcquired.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var hierarchyTask = Task.Run(async () =>
        {
            await using var hierarchy = new ArtaFinDbContext(_options);
            await hierarchy.ExecuteInTransactionAsync(async cancellationToken =>
            {
                // Signal immediately before attempting the exclusive hierarchy lock.
                // Posting already owns the matching shared application lock, so this
                // acquisition must wait until the posting transaction commits.
                hierarchyAttemptStarted.SetResult(true);
                await hierarchy.AcquireAccountHierarchyLockAsync(bookId, cancellationToken);

                // Once the hierarchy lock is acquired, the posted journal entry is visible.
                var child = await hierarchy.Accounts.SingleAsync(
                    account => account.FinancialBookId == bookId && account.Id == childId,
                    cancellationToken);

                var hasPostedEntries = await hierarchy.JournalEntries.AnyAsync(
                    journalEntry => journalEntry.FinancialBookId == bookId &&
                                    journalEntry.Lines.Any(line => line.AccountId == childId),
                    cancellationToken);

                if (hasPostedEntries)
                {
                    hierarchyChangeRejected = true;
                    return;
                }

                var parent = await hierarchy.Accounts.SingleAsync(
                    account => account.FinancialBookId == bookId && account.Id == parentId,
                    cancellationToken);
                child.ChangeParent(parent, [parent.Id]);
                hierarchy.AccountHierarchyChanges.Add(AccountHierarchyChange.Record(
                    Guid.NewGuid(), bookId, childId, null, parentId, ownerId,
                    now.AddMinutes(1), "Concurrent hierarchy change"));
                await hierarchy.SaveChangesAsync(cancellationToken);
            }, CancellationToken.None);
        });

        try
        {
            await hierarchyAttemptStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            // The hierarchy transaction is now attempting its serializable account read.
            await Task.Delay(TimeSpan.FromMilliseconds(150));
        }
        finally
        {
            allowPostingToCommit.TrySetResult(true);
        }

        await Task.WhenAll(postingTask, hierarchyTask);

        Assert.True(hierarchyChangeRejected);

        await using var verify = new ArtaFinDbContext(_options);
        var persistedChild = await verify.Accounts.AsNoTracking()
            .SingleAsync(account => account.FinancialBookId == bookId && account.Id == childId);
        Assert.Null(persistedChild.ParentAccountId);
        Assert.Equal(1, await verify.JournalEntries.CountAsync(
            journalEntry => journalEntry.FinancialBookId == bookId && journalEntry.Id == entryId));
        Assert.Equal(0, await verify.AccountHierarchyChanges.CountAsync(
            change => change.FinancialBookId == bookId && change.AccountId == childId));
    }

    [Fact]
    public async Task ConcurrentPosting_WhenHierarchyChangeCommitsFirst_AllowsSubsequentPosting()
    {
        var now = new DateTimeOffset(2026, 12, 2, 11, 0, 0, TimeSpan.Zero);
        var bookId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(
                bookId, ownerId, "Hierarchy before posting", "USD", now));
            setup.Accounts.AddRange(
                Account.Create(childId, bookId, "1000", "Cash", AccountType.Asset, now,
                    AccountBalancePolicy.AllowNegative),
                Account.Create(parentId, bookId, "1100", "Other assets", AccountType.Asset, now,
                    AccountBalancePolicy.AllowNegative));
            await setup.SaveChangesAsync();
        }

        // Commit the hierarchy mutation and its audit record before posting starts.
        await using (var hierarchy = new ArtaFinDbContext(_options))
        {
            await hierarchy.ExecuteInTransactionAsync(async cancellationToken =>
            {
                await hierarchy.AcquireAccountHierarchyLockAsync(bookId, cancellationToken);
                var child = await hierarchy.Accounts.SingleAsync(
                    account => account.FinancialBookId == bookId && account.Id == childId,
                    cancellationToken);
                var parent = await hierarchy.Accounts.SingleAsync(
                    account => account.FinancialBookId == bookId && account.Id == parentId,
                    cancellationToken);

                child.ChangeParent(parent, [parent.Id]);
                hierarchy.AccountHierarchyChanges.Add(AccountHierarchyChange.Record(
                    Guid.NewGuid(), bookId, childId, null, parentId, ownerId,
                    now.AddMinutes(1), "Hierarchy change committed before posting"));
                await hierarchy.SaveChangesAsync(cancellationToken);
            }, CancellationToken.None);
        }

        var entry = JournalEntry.Post(
            entryId,
            bookId,
            now.AddMinutes(2),
            "Posting after hierarchy change",
            [
                new JournalLine(childId, PostingSide.Debit, new Money(25m, "USD")),
                new JournalLine(parentId, PostingSide.Credit, new Money(25m, "USD"))
            ]);

        // A later posting is valid: the hierarchy governance rule blocks changing
        // the parent of an account with posted lines; it does not freeze the account.
        await using (var posting = new ArtaFinDbContext(_options))
        {
            await posting.ExecuteInTransactionAsync(async cancellationToken =>
            {
                await posting.EnsureCanPostAsync(bookId, entry.Lines, cancellationToken);
                posting.JournalEntries.Add(entry);
                await posting.SaveChangesAsync(cancellationToken);
            }, CancellationToken.None);
        }

        await using var verify = new ArtaFinDbContext(_options);
        var persistedChild = await verify.Accounts.AsNoTracking()
            .SingleAsync(account => account.FinancialBookId == bookId && account.Id == childId);
        Assert.Equal(parentId, persistedChild.ParentAccountId);
        Assert.Equal(1, await verify.AccountHierarchyChanges.CountAsync(
            change => change.FinancialBookId == bookId && change.AccountId == childId));
        Assert.Equal(1, await verify.JournalEntries.CountAsync(
            journalEntry => journalEntry.FinancialBookId == bookId && journalEntry.Id == entryId));
    }

    [Fact]
    public async Task ConcurrentPosting_WhenHierarchyChangeHoldsAccountLockFirst_WaitsUntilHierarchyChangeCommits()
    {
        var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        var bookId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var entryId = Guid.NewGuid();

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(
                bookId, ownerId, "Hierarchy lock before posting", "USD", now));
            setup.Accounts.AddRange(
                Account.Create(childId, bookId, "1000", "Cash", AccountType.Asset, now,
                    AccountBalancePolicy.AllowNegative),
                Account.Create(parentId, bookId, "1100", "Other assets", AccountType.Asset, now,
                    AccountBalancePolicy.AllowNegative));
            await setup.SaveChangesAsync();
        }

        var hierarchyLockAcquired = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var allowHierarchyCommit = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var postingAttemptStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var hierarchyTask = Task.Run(async () =>
        {
            await using var hierarchy = new ArtaFinDbContext(_options);
            await hierarchy.ExecuteInTransactionAsync(async cancellationToken =>
            {
                await hierarchy.AcquireAccountHierarchyLockAsync(bookId, cancellationToken);
                hierarchyLockAcquired.SetResult(true);

                var child = await hierarchy.Accounts.SingleAsync(
                    account => account.FinancialBookId == bookId && account.Id == childId,
                    cancellationToken);
                var parent = await hierarchy.Accounts.SingleAsync(
                    account => account.FinancialBookId == bookId && account.Id == parentId,
                    cancellationToken);

                child.ChangeParent(parent, [parent.Id]);
                hierarchy.AccountHierarchyChanges.Add(AccountHierarchyChange.Record(
                    Guid.NewGuid(), bookId, childId, null, parentId, ownerId,
                    now.AddMinutes(1), "Hierarchy change holds lock before posting"));
                await hierarchy.SaveChangesAsync(cancellationToken);

                // Keep the exclusive transaction-scoped lock until the posting
                // workflow has attempted to acquire its matching shared lock.
                await allowHierarchyCommit.Task.WaitAsync(cancellationToken);
            }, CancellationToken.None);
        });

        await hierarchyLockAcquired.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var entry = JournalEntry.Post(
            entryId,
            bookId,
            now.AddMinutes(2),
            "Posting after hierarchy lock release",
            [
                new JournalLine(childId, PostingSide.Debit, new Money(25m, "USD")),
                new JournalLine(parentId, PostingSide.Credit, new Money(25m, "USD"))
            ]);

        var postingTask = Task.Run(async () =>
        {
            await using var posting = new ArtaFinDbContext(_options);
            await posting.ExecuteInTransactionAsync(async cancellationToken =>
            {
                // Posting takes the shared application lock. It must wait while
                // the hierarchy transaction owns the exclusive application lock.
                postingAttemptStarted.SetResult(true);
                await posting.EnsureCanPostAsync(bookId, entry.Lines, cancellationToken);
                posting.JournalEntries.Add(entry);
                await posting.SaveChangesAsync(cancellationToken);
            }, CancellationToken.None);
        });

        try
        {
            await postingAttemptStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await Task.Delay(TimeSpan.FromMilliseconds(150));

            Assert.False(postingTask.IsCompleted,
                "Posting should remain blocked while the hierarchy transaction owns the exclusive lock.");
        }
        finally
        {
            allowHierarchyCommit.TrySetResult(true);
        }

        await Task.WhenAll(hierarchyTask, postingTask);

        await using var verify = new ArtaFinDbContext(_options);
        var persistedChild = await verify.Accounts.AsNoTracking()
            .SingleAsync(account => account.FinancialBookId == bookId && account.Id == childId);

        Assert.Equal(parentId, persistedChild.ParentAccountId);
        Assert.Equal(1, await verify.AccountHierarchyChanges.CountAsync(
            change => change.FinancialBookId == bookId && change.AccountId == childId));
        Assert.Equal(1, await verify.JournalEntries.CountAsync(
            journalEntry => journalEntry.FinancialBookId == bookId && journalEntry.Id == entryId));
    }

    [Fact]
    public async Task SaveChanges_WhenExistingHierarchyAuditIsModified_RejectsMutation()
    {
        var now = DateTimeOffset.UtcNow;
        var changeId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var accountId = Guid.NewGuid();

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.AccountHierarchyChanges.Add(AccountHierarchyChange.Record(
                changeId, bookId, accountId, null, Guid.NewGuid(),
                Guid.NewGuid(), now, "Original reason"));
            await setup.SaveChangesAsync();
        }

        await using var operation = new ArtaFinDbContext(_options);
        var audit = await operation.AccountHierarchyChanges
            .SingleAsync(change => change.Id == changeId);

        operation.Entry(audit).State = EntityState.Modified;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => operation.SaveChangesAsync());

        await using var verify = new ArtaFinDbContext(_options);
        var persisted = await verify.AccountHierarchyChanges
            .AsNoTracking()
            .SingleAsync(change => change.Id == changeId);
        Assert.Equal("Original reason", persisted.Reason);
    }

    [Fact]
    public async Task SaveChanges_WhenExistingHierarchyAuditIsDeleted_RejectsDeletion()
    {
        var now = DateTimeOffset.UtcNow;
        var changeId = Guid.NewGuid();

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.AccountHierarchyChanges.Add(AccountHierarchyChange.Record(
                changeId, Guid.NewGuid(), Guid.NewGuid(), null, Guid.NewGuid(),
                Guid.NewGuid(), now, "Append-only audit"));
            await setup.SaveChangesAsync();
        }

        await using var operation = new ArtaFinDbContext(_options);
        var audit = await operation.AccountHierarchyChanges
            .SingleAsync(change => change.Id == changeId);

        operation.AccountHierarchyChanges.Remove(audit);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => operation.SaveChangesAsync());

        await using var verify = new ArtaFinDbContext(_options);
        Assert.Equal(1, await verify.AccountHierarchyChanges.CountAsync(
            change => change.Id == changeId));
    }


    [Fact]
    public async Task ChangeParent_RejectsSelfCrossBookDifferentTypeAndCyclicAncestry()
    {
        var now = DateTimeOffset.UtcNow;
        var bookId = Guid.NewGuid();
        var otherBookId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var sameBookParentId = Guid.NewGuid();
        var otherBookParentId = Guid.NewGuid();
        var liabilityParentId = Guid.NewGuid();

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.AddRange(
                FinancialBook.Create(bookId, ownerId, "Hierarchy validation", "USD", now),
                FinancialBook.Create(otherBookId, Guid.NewGuid(), "Other hierarchy validation", "USD", now));
            setup.Accounts.AddRange(
                Account.Create(childId, bookId, "1000", "Child", AccountType.Asset, now),
                Account.Create(sameBookParentId, bookId, "1100", "Parent", AccountType.Asset, now),
                Account.Create(otherBookParentId, otherBookId, "1200", "Other book parent", AccountType.Asset, now),
                Account.Create(liabilityParentId, bookId, "2000", "Liability parent", AccountType.Liability, now));
            await setup.SaveChangesAsync();
        }

        await using var read = new ArtaFinDbContext(_options);
        var child = await read.Accounts.SingleAsync(account => account.Id == childId);
        var sameBookParent = await read.Accounts.SingleAsync(account => account.Id == sameBookParentId);
        var otherBookParent = await read.Accounts.SingleAsync(account => account.Id == otherBookParentId);
        var liabilityParent = await read.Accounts.SingleAsync(account => account.Id == liabilityParentId);

        Assert.Throws<DomainException>(() => child.ChangeParent(child, [child.Id]));
        Assert.Throws<DomainException>(() => child.ChangeParent(otherBookParent, [otherBookParent.Id]));
        Assert.Throws<DomainException>(() => child.ChangeParent(liabilityParent, [liabilityParent.Id]));
        Assert.Throws<DomainException>(() => child.ChangeParent(sameBookParent, [sameBookParent.Id, child.Id]));
        Assert.Throws<DomainException>(() => child.ChangeParent(sameBookParent, []));

        Assert.Null(child.ParentAccountId);
    }


    [Fact]
    public async Task DeleteParent_WhenChildAccountsExist_RejectsDeletionAndPreservesHierarchy()
    {
        var now = DateTimeOffset.UtcNow;
        var bookId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var grandchildId = Guid.NewGuid();

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(
                bookId, ownerId, "Parent deletion protection", "USD", now));
            var parent = Account.Create(parentId, bookId, "1000", "Parent", AccountType.Asset, now);
            var child = Account.Create(childId, bookId, "1100", "Child", AccountType.Asset, now);
            var grandchild = Account.Create(grandchildId, bookId, "1110", "Grandchild", AccountType.Asset, now);
            child.ChangeParent(parent, [parent.Id]);
            grandchild.ChangeParent(child, [child.Id, parent.Id]);
            setup.Accounts.AddRange(parent, child, grandchild);
            await setup.SaveChangesAsync();
        }

        await using (var operation = new ArtaFinDbContext(_options))
        {
            var parent = await operation.Accounts.SingleAsync(account => account.Id == parentId);
            operation.Accounts.Remove(parent);

            await Assert.ThrowsAsync<AccountHasChildAccountsException>(
                () => operation.SaveChangesAsync());
        }

        await using var verify = new ArtaFinDbContext(_options);
        var persistedParent = await verify.Accounts.AsNoTracking()
            .SingleAsync(account => account.Id == parentId);
        var persistedChild = await verify.Accounts.AsNoTracking()
            .SingleAsync(account => account.Id == childId);
        var persistedGrandchild = await verify.Accounts.AsNoTracking()
            .SingleAsync(account => account.Id == grandchildId);

        Assert.Null(persistedParent.ParentAccountId);
        Assert.Equal(parentId, persistedChild.ParentAccountId);
        Assert.Equal(childId, persistedGrandchild.ParentAccountId);
    }


    [Fact]
    public async Task DeleteParent_AfterChildIsDetached_PreservesChildAndHierarchyAudit()
    {
        var now = DateTimeOffset.UtcNow;
        var bookId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var parentId = Guid.NewGuid();
        var childId = Guid.NewGuid();
        var auditId = Guid.NewGuid();

        await using (var setup = new ArtaFinDbContext(_options))
        {
            setup.FinancialBooks.Add(FinancialBook.Create(
                bookId, ownerId, "Detach before parent deletion", "USD", now));
            var parent = Account.Create(parentId, bookId, "1000", "Parent", AccountType.Asset, now);
            var child = Account.Create(childId, bookId, "1100", "Child", AccountType.Asset, now);
            child.ChangeParent(parent, [parent.Id]);
            setup.Accounts.AddRange(parent, child);
            await setup.SaveChangesAsync();
        }

        await using (var detach = new ArtaFinDbContext(_options))
        {
            await detach.ExecuteInTransactionAsync(async ct =>
            {
                await detach.AcquireAccountHierarchyLockAsync(bookId, ct);
                var child = await detach.Accounts.SingleAsync(account => account.Id == childId, ct);
                child.ChangeParent(null);
                detach.AccountHierarchyChanges.Add(AccountHierarchyChange.Record(
                    auditId, bookId, childId, parentId, null, ownerId,
                    now.AddMinutes(1), "Detach child before deleting parent"));
                await detach.SaveChangesAsync(ct);
            }, CancellationToken.None);
        }

        await using (var deletion = new ArtaFinDbContext(_options))
        {
            var parent = await deletion.Accounts.SingleAsync(account => account.Id == parentId);
            deletion.Accounts.Remove(parent);
            await deletion.SaveChangesAsync();
        }

        await using var verify = new ArtaFinDbContext(_options);
        Assert.False(await verify.Accounts.AnyAsync(account => account.Id == parentId));
        var childAfterDelete = await verify.Accounts.AsNoTracking()
            .SingleAsync(account => account.Id == childId);
        Assert.Null(childAfterDelete.ParentAccountId);
        var audit = await verify.AccountHierarchyChanges.AsNoTracking()
            .SingleAsync(change => change.Id == auditId);
        Assert.Equal(parentId, audit.PreviousParentAccountId);
        Assert.Null(audit.NewParentAccountId);
    }

    public async Task DisposeAsync()
    {
        await using var context = new ArtaFinDbContext(_options);
        await context.Database.EnsureDeletedAsync();
    }
}
