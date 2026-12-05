using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Abstractions.Persistence;

/// <summary>
/// Commits the changes tracked by the current persistence unit of work.
/// Posting operations execute validation and persistence in one transaction.
/// </summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);

    Task AcquireIdempotencyLockAsync(
        Guid financialBookId,
        Guid userId,
        string idempotencyKey,
        CancellationToken cancellationToken) => Task.CompletedTask;

    Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken) => operation(cancellationToken);

    Task AcquireFinancialBookPeriodLockAsync(Guid financialBookId, CancellationToken cancellationToken) => Task.CompletedTask;

    Task AcquireAccountHierarchyLockAsync(Guid financialBookId, CancellationToken cancellationToken) => Task.CompletedTask;

    Task EnsureAccountingDateIsOpenAsync(Guid financialBookId, DateOnly accountingDate, CancellationToken cancellationToken) => Task.CompletedTask;

    Task EnsureCanPostAsync(
        Guid financialBookId,
        IReadOnlyCollection<JournalLine> lines,
        CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Revalidates posting permission while holding a transaction-scoped lock on
    /// the membership row (or its key range) until the journal entry is committed.
    /// </summary>
    Task EnsureCanPostJournalEntriesAsync(
        Guid financialBookId,
        Guid ownerUserId,
        Guid userId,
        DateTimeOffset at,
        CancellationToken cancellationToken) => Task.CompletedTask;
}
