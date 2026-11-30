using MediatR;

namespace ArtaFin.Application.Features.Reports.GetGeneralLedgerReconciliation;

public sealed record GetGeneralLedgerReconciliationQuery(
    Guid FinancialBookId,
    DateTimeOffset From,
    DateTimeOffset To) : IRequest<GeneralLedgerReconciliationResult>;
