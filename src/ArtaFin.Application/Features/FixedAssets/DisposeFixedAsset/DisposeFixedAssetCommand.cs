using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.DisposeFixedAsset;

public sealed record DisposeFixedAssetCommand(
    Guid FinancialBookId,
    Guid FixedAssetId,
    decimal ProceedsAmount,
    Guid? ProceedsAccountId = null,
    DateOnly? AccountingDate = null) : IRequest<Guid?>;
