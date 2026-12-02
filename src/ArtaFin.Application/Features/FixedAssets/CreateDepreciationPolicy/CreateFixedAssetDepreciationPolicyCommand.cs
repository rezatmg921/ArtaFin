using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.CreateDepreciationPolicy;

public sealed record CreateFixedAssetDepreciationPolicyCommand(
    Guid FinancialBookId,
    DateOnly EffectiveFrom,
    DepreciationStartConvention StartConvention,
    MidpointRounding Rounding) : IRequest<FixedAssetDepreciationPolicy>;
