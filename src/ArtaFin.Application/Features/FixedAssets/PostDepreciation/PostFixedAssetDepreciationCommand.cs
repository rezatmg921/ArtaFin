using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.PostDepreciation;

public sealed record PostFixedAssetDepreciationCommand(
    Guid FinancialBookId,
    Guid FixedAssetId,
    DateOnly PeriodStart,
    DateOnly? AccountingDate = null) : IRequest<Guid?>;
