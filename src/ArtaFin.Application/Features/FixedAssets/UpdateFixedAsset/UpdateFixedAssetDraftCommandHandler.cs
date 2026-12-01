using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.UpdateFixedAsset;

public sealed record UpdateFixedAssetDraftCommand(
    Guid FinancialBookId,
    Guid FixedAssetId,
    string Name,
    string AssetClass,
    string? Description,
    string? Location,
    string? Custodian) : IRequest<bool>;

public sealed class UpdateFixedAssetDraftCommandHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IFixedAssetRepository fixedAssetRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IRequestHandler<UpdateFixedAssetDraftCommand, bool>
{
    public async Task<bool> Handle(
        UpdateFixedAssetDraftCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.FinancialBookId == Guid.Empty || command.FixedAssetId == Guid.Empty)
            throw new ArgumentException("Financial book and fixed asset ids are required.", nameof(command));

        var book = await financialBookRepository.GetByIdAsync(command.FinancialBookId, cancellationToken);
        if (book is null)
            throw new FinancialBookAccessDeniedException();

        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var membership = await financialBookRepository.GetMemberAsync(
                book.Id, currentUser.UserId, cancellationToken);
            if (membership is null || !membership.CanCreateAccountsAt(timeProvider.GetUtcNow()))
                throw new FinancialBookAccessDeniedException();
        }

        var asset = await fixedAssetRepository.GetForUpdateAsync(
            book.Id, command.FixedAssetId, cancellationToken);
        if (asset is null)
            return false;

        asset.UpdateDraftMetadata(
            command.Name, command.AssetClass, command.Description,
            command.Location, command.Custodian);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}
