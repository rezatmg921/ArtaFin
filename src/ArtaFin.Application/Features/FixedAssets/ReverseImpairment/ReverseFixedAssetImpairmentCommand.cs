using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.ReverseImpairment;

public sealed record ReverseFixedAssetImpairmentCommand(
    Guid FinancialBookId,
    Guid FixedAssetId,
    decimal RecoverableAmount,
    DateOnly? AccountingDate = null) : IRequest<Guid?>;
