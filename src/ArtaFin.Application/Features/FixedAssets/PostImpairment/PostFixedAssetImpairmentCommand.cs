using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.PostImpairment;

public sealed record PostFixedAssetImpairmentCommand(
    Guid FinancialBookId,
    Guid FixedAssetId,
    decimal RecoverableAmount,
    DateOnly? AccountingDate = null) : IRequest<Guid?>;
