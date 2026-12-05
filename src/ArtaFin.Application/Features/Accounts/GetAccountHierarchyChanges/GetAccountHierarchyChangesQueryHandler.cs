using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.Accounts.GetAccountHierarchyChanges;

public sealed class GetAccountHierarchyChangesQueryHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IAccountRepository accountRepository,
    TimeProvider timeProvider)
    : IRequestHandler<GetAccountHierarchyChangesQuery, IReadOnlyList<AccountHierarchyChangeResponse>?>
{
    public async Task<IReadOnlyList<AccountHierarchyChangeResponse>?> Handle(
        GetAccountHierarchyChangesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.FinancialBookId == Guid.Empty || query.AccountId == Guid.Empty)
            throw new ArgumentException("Financial book and account ids are required.", nameof(query));

        var book = await financialBookRepository.GetByIdAsync(query.FinancialBookId, cancellationToken);
        if (book is null)
            throw new FinancialBookAccessDeniedException();

        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var membership = await financialBookRepository.GetMemberAsync(book.Id, currentUser.UserId, cancellationToken);
            if (membership is null || !membership.IsActiveAt(timeProvider.GetUtcNow()))
                throw new FinancialBookAccessDeniedException();
        }

        var account = await accountRepository.GetByIdAsync(book.Id, query.AccountId, cancellationToken);
        if (account is null)
            return null;

        var changes = await accountRepository.GetHierarchyChangesAsync(book.Id, account.Id, cancellationToken);
        return changes.Select(change => new AccountHierarchyChangeResponse(
            change.Id,
            change.AccountId,
            change.PreviousParentAccountId,
            change.NewParentAccountId,
            change.PerformedByUserId,
            change.OccurredAt,
            change.Reason)).ToArray();
    }
}
