using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.CapitalizeFixedAsset;

/// <summary>
/// Capitalizes a draft asset by posting its acquisition cost to the asset cost
/// account against the account that funded or currently holds the acquisition.
/// </summary>
public sealed record CapitalizeFixedAssetCommand(
    Guid FinancialBookId,
    Guid FixedAssetId,
    Guid CreditAccountId,
    DateOnly? AccountingDate = null) : IRequest<Guid?>;
