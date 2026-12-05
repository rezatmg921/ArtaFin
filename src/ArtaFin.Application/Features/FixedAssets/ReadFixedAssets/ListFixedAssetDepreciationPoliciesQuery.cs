using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Domain.Finance;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.ReadFixedAssets;

public sealed record ListFixedAssetDepreciationPoliciesQuery(Guid FinancialBookId)
    : IRequest<IReadOnlyList<FixedAssetDepreciationPolicy>>;

public sealed class ListFixedAssetDepreciationPoliciesQueryHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IFixedAssetDepreciationPolicyRepository policyRepository,
    TimeProvider timeProvider)
    : IRequestHandler<ListFixedAssetDepreciationPoliciesQuery, IReadOnlyList<FixedAssetDepreciationPolicy>>
{
    public async Task<IReadOnlyList<FixedAssetDepreciationPolicy>> Handle(
        ListFixedAssetDepreciationPoliciesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.FinancialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id is required.", nameof(query));

        var book = await financialBookRepository.GetByIdAsync(query.FinancialBookId, cancellationToken);
        if (book is null)
            throw new FinancialBookAccessDeniedException();

        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var member = await financialBookRepository.GetMemberAsync(
                book.Id, currentUser.UserId, cancellationToken);
            if (member is null || !member.IsActiveAt(timeProvider.GetUtcNow()))
                throw new FinancialBookAccessDeniedException();
        }

        return await policyRepository.ListAsync(book.Id, cancellationToken);
    }
}
