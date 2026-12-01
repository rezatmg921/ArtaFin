using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Abstractions.Persistence;

/// <summary>
/// Persistence port for the Account aggregate root.
/// Implementations should return a tracked aggregate for command-side updates.
/// </summary>
public interface IAccountRepository
{
    Task<Account?> GetByIdAsync(Guid financialBookId, Guid accountId, CancellationToken cancellationToken);

    Task<AccountReadSnapshot?> GetReadSnapshotByIdAsync(Guid financialBookId, Guid accountId, CancellationToken cancellationToken);

    Task<AccountReadSnapshot?> GetForUpdateAsync(
        Guid financialBookId,
        Guid accountId,
        byte[]? expectedRowVersion,
        CancellationToken cancellationToken);

    Task<bool> ExistsByCodeAsync(Guid financialBookId, string normalizedCode, CancellationToken cancellationToken);

    /// <summary>Loads the accounts in one book for explicit parent-chain validation.</summary>
    Task<IReadOnlyList<Account>> GetForHierarchyAsync(Guid financialBookId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("This repository does not support account hierarchy loading.");

    /// <summary>Returns an account by its normalized code for read-only chart validation.</summary>
    Task<Account?> GetByCodeAsync(Guid financialBookId, string normalizedCode, CancellationToken cancellationToken) =>
        throw new NotSupportedException("This repository does not support account lookup by code.");

    /// <summary>
    /// Removes the account only when no journal line references it.
    /// Returns false when accounting history exists.
    /// </summary>
    Task<bool> DeleteIfUnusedAsync(Account account, CancellationToken cancellationToken);

    Task AddAsync(Account account, CancellationToken cancellationToken);

    Task<bool> HasPostedJournalEntriesAsync(
        Guid financialBookId, Guid accountId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("This repository does not support account posting-history checks.");

    Task AddHierarchyChangeAsync(
        AccountHierarchyChange change, CancellationToken cancellationToken) =>
        throw new NotSupportedException("This repository does not support account hierarchy audit records.");

    Task<IReadOnlyList<AccountHierarchyChange>> GetHierarchyChangesAsync(
        Guid financialBookId, Guid accountId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("This repository does not support account hierarchy audit queries.");

    Task<AccountCashFlowClassification?> GetLatestCashFlowClassificationAsync(
        Guid financialBookId, Guid accountId, CancellationToken cancellationToken) =>
        Task.FromResult<AccountCashFlowClassification?>(null);

    Task AddCashFlowClassificationAsync(
        AccountCashFlowClassification classification, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}