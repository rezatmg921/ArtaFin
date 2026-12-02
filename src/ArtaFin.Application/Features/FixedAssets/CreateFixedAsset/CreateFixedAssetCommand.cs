namespace ArtaFin.Application.Features.FixedAssets.CreateFixedAsset;

public sealed record CreateFixedAssetCommand(
    Guid FinancialBookId,
    string AssetNumber,
    string Name,
    string AssetClass,
    DateOnly AcquisitionDate,
    DateOnly InServiceDate,
    decimal AcquisitionCost,
    decimal ResidualValue,
    int UsefulLifeMonths,
    string Currency,
    Guid CostAccountId,
    Guid AccumulatedDepreciationAccountId,
    Guid DepreciationExpenseAccountId,
    string? Description = null,
    string? Location = null,
    string? Custodian = null,
    Guid? DisposalGainLossAccountId = null,
    Guid? AccumulatedImpairmentAccountId = null,
    Guid? ImpairmentExpenseAccountId = null);