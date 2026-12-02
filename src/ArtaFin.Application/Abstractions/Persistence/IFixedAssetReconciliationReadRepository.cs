using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Abstractions.Persistence;

public interface IFixedAssetReconciliationReadRepository
{
    Task<FixedAssetReconciliationData> GetAsync(Guid financialBookId, DateOnly asOfDate, CancellationToken cancellationToken);
}

public sealed record FixedAssetReconciliationData(
    IReadOnlyList<FixedAssetReconciliationAssetData> Assets,
    IReadOnlyList<FixedAssetReconciliationLedgerData> Ledger);

public sealed record FixedAssetReconciliationAssetData(
    Guid AssetId, string AssetNumber, string Name, string Currency, FixedAssetStatus Status,
    DateOnly CapitalizationDate, DateOnly? DisposalDate, decimal AcquisitionCost, decimal ResidualValue,
    Guid CostAccountId, Guid AccumulatedDepreciationAccountId,
    decimal PostedDepreciation, DateOnly? LastDepreciationDate,
    Guid? AccumulatedImpairmentAccountId = null, decimal PostedImpairment = 0m);

public sealed record FixedAssetReconciliationLedgerData(
    Guid AccountId, string AccountCode, string AccountName, AccountNormalBalance NormalBalance,
    decimal Debits, decimal Credits);
