using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.ReadFixedAssets;

public sealed record ListFixedAssetEventsQuery(Guid FinancialBookId, Guid FixedAssetId)
    : IRequest<IReadOnlyList<FixedAssetEvent>?>;

public sealed class ListFixedAssetEventsQueryHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IFixedAssetRepository fixedAssetRepository,
    TimeProvider timeProvider)
    : IRequestHandler<ListFixedAssetEventsQuery, IReadOnlyList<FixedAssetEvent>?>
{
    public async Task<IReadOnlyList<FixedAssetEvent>?> Handle(
        ListFixedAssetEventsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.FinancialBookId == Guid.Empty || query.FixedAssetId == Guid.Empty)
            throw new ArgumentException("Financial book and fixed asset ids are required.", nameof(query));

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

        var asset = await fixedAssetRepository.GetByIdAsync(
            book.Id, query.FixedAssetId, cancellationToken);
        if (asset is null)
            return null;

        return await fixedAssetRepository.ListEventsAsync(book.Id, asset.Id, cancellationToken);
    }
}
