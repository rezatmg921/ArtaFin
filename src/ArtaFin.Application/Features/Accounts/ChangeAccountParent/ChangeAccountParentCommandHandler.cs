using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.Accounts.ChangeAccountParent;

/// <summary>
/// Changes an account parent under a transaction-scoped per-book lock.
/// The lock serializes hierarchy changes so concurrent requests cannot create a cycle.
/// </summary>
public sealed class ChangeAccountParentCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<ChangeAccountParentCommand, bool>
{
    public async Task<bool> Handle(ChangeAccountParentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.FinancialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(command));
        if (command.AccountId == Guid.Empty)
            throw new ArgumentException("Account id cannot be empty.", nameof(command));
        if (command.ParentAccountId == Guid.Empty)
            throw new ArgumentException("Parent account id cannot be empty.", nameof(command));
        if (string.IsNullOrWhiteSpace(command.Reason) ||
            command.Reason.Trim().Length > AccountHierarchyChange.MaxReasonLength)
            throw new ArgumentException($"A reason between 1 and {AccountHierarchyChange.MaxReasonLength} characters is required.", nameof(command));

        var book = await financialBookRepository.GetByIdAsync(command.FinancialBookId, cancellationToken);
        if (book is null)
            throw new FinancialBookAccessDeniedException();

        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var membership = await financialBookRepository.GetMemberAsync(book.Id, currentUser.UserId, cancellationToken);
            if (membership is null || !membership.CanManageAccountHierarchyAt(timeProvider.GetUtcNow()))
                throw new FinancialBookAccessDeniedException();
        }

        var updated = false;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await unitOfWork.AcquireAccountHierarchyLockAsync(book.Id, ct);
            var child = await accountRepository.GetByIdAsync(book.Id, command.AccountId, ct);
            if (child is null)
                return;

            var previousParentAccountId = child.ParentAccountId;
            if (previousParentAccountId == command.ParentAccountId)
            {
                updated = true;
                return;
            }

            // ExecuteInTransactionAsync uses SERIALIZABLE isolation. The posting-history
            // predicate is evaluated before the hierarchy mutation so concurrent posting
            // cannot slip between the check and commit.
            if (await accountRepository.HasPostedJournalEntriesAsync(book.Id, child.Id, ct))
                throw new AccountHierarchyChangeNotAllowedException();

            if (command.ParentAccountId is null)
            {
                child.ChangeParent(null);
            }
            else
            {
                var accounts = await accountRepository.GetForHierarchyAsync(book.Id, ct);
                var byId = accounts.ToDictionary(account => account.Id);
                if (!byId.TryGetValue(command.ParentAccountId.Value, out var parent))
                    throw new DomainException("The selected parent account does not exist in this financial book.");

                var ancestryIds = new List<Guid>();
                var visited = new HashSet<Guid>();
                Account? current = parent;
                while (current is not null)
                {
                    if (!visited.Add(current.Id))
                        throw new DomainException("The existing account hierarchy contains a cycle.");
                    ancestryIds.Add(current.Id);
                    if (current.ParentAccountId is not Guid ancestorId)
                        break;
                    if (!byId.TryGetValue(ancestorId, out current))
                        throw new DomainException("The existing account hierarchy contains a missing parent.");
                }

                child.ChangeParent(parent, ancestryIds);
            }

            var change = AccountHierarchyChange.Record(
                Guid.NewGuid(),
                book.Id,
                child.Id,
                previousParentAccountId,
                child.ParentAccountId,
                currentUser.UserId,
                timeProvider.GetUtcNow(),
                command.Reason);

            await accountRepository.AddHierarchyChangeAsync(change, ct);
            await unitOfWork.SaveChangesAsync(ct);
            updated = true;
        }, cancellationToken);

        return updated;
    }
}
