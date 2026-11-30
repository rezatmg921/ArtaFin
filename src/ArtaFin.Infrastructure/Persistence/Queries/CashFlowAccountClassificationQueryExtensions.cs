using ArtaFin.Domain.Finance;

namespace ArtaFin.Infrastructure.Persistence.Queries;

/// <summary>
/// Shared SQL-translatable resolver for the effective cash-flow classification.
/// The last row whose EffectiveFrom is not after the requested accounting date wins.
/// </summary>
internal static class CashFlowAccountClassificationQueryExtensions
{
    public static IQueryable<CashFlowAccountType> EffectiveCashFlowTypeAt(
        this IQueryable<AccountCashFlowClassification> classifications,
        Guid financialBookId,
        Guid accountId,
        DateOnly accountingDate) =>
        classifications
            .Where(item => item.FinancialBookId == financialBookId &&
                           item.AccountId == accountId &&
                           item.EffectiveFrom <= accountingDate)
            .OrderByDescending(item => item.EffectiveFrom)
            .Select(item => item.CashFlowAccountType);
}
