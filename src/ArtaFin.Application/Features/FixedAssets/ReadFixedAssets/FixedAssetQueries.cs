using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.ReadFixedAssets;

public sealed record ListFixedAssetsQuery(
    Guid FinancialBookId,
    FixedAssetStatus? Status,
    int Page,
    int PageSize) : IRequest<FixedAssetPage>;

public sealed record GetFixedAssetQuery(
    Guid FinancialBookId,
    Guid FixedAssetId) : IRequest<FixedAsset?>;

public sealed record FixedAssetPage(
    IReadOnlyList<FixedAsset> Items,
    bool HasMore);

public sealed class ListFixedAssetsQueryHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IFixedAssetRepository fixedAssetRepository,
    TimeProvider timeProvider)
    : IRequestHandler<ListFixedAssetsQuery, FixedAssetPage>
{
    public async Task<FixedAssetPage> Handle(
        ListFixedAssetsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.FinancialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(query));
        if (query.PageSize is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(query), "Page size must be between 1 and 100.");
        if (query.Page < 1 || query.Page > int.MaxValue / (query.PageSize + 1))
            throw new ArgumentOutOfRangeException(nameof(query), "Page must be a valid positive number.");

        var book = await financialBookRepository.GetByIdAsync(query.FinancialBookId, cancellationToken);
        if (book is null)
            throw new FinancialBookAccessDeniedException();

        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var membership = await financialBookRepository.GetMemberAsync(book.Id, currentUser.UserId, cancellationToken);
            if (membership is null || !membership.IsActiveAt(timeProvider.GetUtcNow()))
                throw new FinancialBookAccessDeniedException();
        }

        var rows = await fixedAssetRepository.ListAsync(
            book.Id, query.Status, (query.Page - 1) * query.PageSize,
            query.PageSize + 1, cancellationToken);
        return new FixedAssetPage(rows.Take(query.PageSize).ToArray(), rows.Count > query.PageSize);
    }
}

public sealed class GetFixedAssetQueryHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IFixedAssetRepository fixedAssetRepository,
    TimeProvider timeProvider)
    : IRequestHandler<GetFixedAssetQuery, FixedAsset?>
{
    public async Task<FixedAsset?> Handle(
        GetFixedAssetQuery query,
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
            var membership = await financialBookRepository.GetMemberAsync(book.Id, currentUser.UserId, cancellationToken);
            if (membership is null || !membership.IsActiveAt(timeProvider.GetUtcNow()))
                throw new FinancialBookAccessDeniedException();
        }

        return await fixedAssetRepository.GetByIdAsync(book.Id, query.FixedAssetId, cancellationToken);
    }
}
