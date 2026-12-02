using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Features.Accounts.AuditAccountHierarchy;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Features.FinancialBooks.CreateFinancialBook;

/// <summary>
/// Applies catalog-defined parent corrections with transactional revalidation and audit history.
/// </summary>
public sealed class ApplyStandardChartParentCorrectionsService(
    IFinancialBookIdReadRepository financialBookIdRepository,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<ApplyStandardChartParentCorrectionsResult> ApplyAsync(
        Guid financialBookId,
        CancellationToken cancellationToken = default)
    {
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("A single non-empty financial book id is required.", nameof(financialBookId));

        var ids = await financialBookIdRepository.GetAllIdsAsync(cancellationToken);
        if (!ids.Contains(financialBookId))
            throw new InvalidOperationException($"Financial book '{financialBookId}' was not found.");

        var book = await financialBookRepository.GetByIdAsync(financialBookId, cancellationToken)
            ?? throw new InvalidOperationException($"Financial book '{financialBookId}' was not found.");

        var applied = 0;
        var skippedAccountCodes = new List<string>();
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireAccountHierarchyLockAsync(financialBookId, ct);

            var accounts = await accountRepository.GetForHierarchyAsync(financialBookId, ct);
            var entries = accounts.Select(account => new AccountHierarchyAuditEntry(
                account.Id, account.ParentAccountId, account.Code, account.Type)).ToArray();
            var hierarchyIssues = AccountHierarchyAuditService.Analyze(financialBookId, entries);
            if (hierarchyIssues.Count != 0)
                throw new InvalidOperationException("Existing account hierarchy is invalid. No parent corrections were applied.");

            var suggestions = StandardChartOfAccounts.GetParentCorrectionSuggestions(financialBookId, accounts);
            var byId = accounts.ToDictionary(account => account.Id);
            foreach (var suggestion in suggestions)
            {
                ct.ThrowIfCancellationRequested();
                var child = await accountRepository.GetByIdAsync(financialBookId, suggestion.AccountId, ct)
                    ?? throw new InvalidOperationException($"Account '{suggestion.AccountCode}' disappeared during apply.");

                if (child.ParentAccountId != suggestion.CurrentParentAccountId)
                    throw new InvalidOperationException($"Parent of account '{suggestion.AccountCode}' changed after planning. No corrections were applied.");

                if (await accountRepository.HasPostedJournalEntriesAsync(financialBookId, child.Id, ct))
                {
                    // Preserve the domain rule: posted accounts cannot be reparented because
                    // doing so could change the presentation of historical ledger activity.
                    // Skip them while allowing independent, unused accounts to be corrected.
                    skippedAccountCodes.Add(suggestion.AccountCode);
                    continue;
                }

                if (!byId.TryGetValue(suggestion.ProposedParentAccountId, out var proposedParent))
                    throw new InvalidOperationException($"Proposed parent '{suggestion.ProposedParentCode}' was not found.");

                var ancestry = new List<Guid>();
                var visited = new HashSet<Guid>();
                Account? current = proposedParent;
                while (current is not null)
                {
                    if (!visited.Add(current.Id))
                        throw new DomainException("The proposed account hierarchy contains a cycle.");
                    ancestry.Add(current.Id);
                    if (current.ParentAccountId is not Guid parentId)
                        break;
                    if (!byId.TryGetValue(parentId, out current))
                        throw new DomainException("The proposed account hierarchy contains a missing parent.");
                }

                child.ChangeParent(proposedParent, ancestry);
                await accountRepository.AddHierarchyChangeAsync(
                    AccountHierarchyChange.Record(
                        Guid.NewGuid(), financialBookId, child.Id,
                        suggestion.CurrentParentAccountId, child.ParentAccountId,
                        book.OwnerId, timeProvider.GetUtcNow(),
                        "Maintenance: apply standard chart parent correction"),
                    ct);
                applied++;
            }

            await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        return new ApplyStandardChartParentCorrectionsResult(financialBookId, applied, skippedAccountCodes);
    }
}

public sealed record ApplyStandardChartParentCorrectionsResult(
    Guid FinancialBookId,
    int CorrectionsApplied,
    IReadOnlyList<string> SkippedAccountCodes);
