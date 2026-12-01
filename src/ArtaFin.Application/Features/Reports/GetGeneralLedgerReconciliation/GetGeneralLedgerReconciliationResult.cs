namespace ArtaFin.Application.Features.Reports.GetGeneralLedgerReconciliation;

public sealed record GeneralLedgerReconciliationAccountResult(
    Guid AccountId,
    string AccountCode,
    string AccountName,
    decimal ExpectedBalance,
    decimal LedgerBalance,
    decimal Difference,
    bool IsReconciled);

public sealed record GeneralLedgerReconciliationResult(
    DateTimeOffset From,
    DateTimeOffset To,
    DateTimeOffset TrialBalanceAsOf,
    string Currency,
    IReadOnlyList<GeneralLedgerReconciliationAccountResult> EquityAccounts,
    decimal ExpectedEquity,
    decimal LedgerEquity,
    decimal EquityDifference,
    decimal ExpectedUnclosedNetIncome,
    decimal LedgerUnclosedNetIncome,
    decimal UnclosedNetIncomeDifference,
    decimal ExpectedTotalEquity,
    decimal LedgerTotalEquity,
    decimal TotalEquityDifference,
    bool IsReconciled);
