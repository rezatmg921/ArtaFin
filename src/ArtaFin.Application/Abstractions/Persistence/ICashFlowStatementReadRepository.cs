using ArtaFin.Domain.Finance;

namespace ArtaFin.Application.Abstractions.Persistence;

/// <summary>
/// Read-only source data for the IAS 7 direct-method cash-flow statement.
/// </summary>
public interface ICashFlowStatementReadRepository
{
    Task<CashFlowStatementReadSnapshot> GetBeforeAsync(
        Guid financialBookId,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    async Task<CashFlowStatementReadSnapshot> GetForPeriodAsync(
        Guid financialBookId,
        DateOnly fromDate,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var snapshot = await GetBeforeAsync(financialBookId, to, cancellationToken);
        return snapshot with
        {
            Lines = snapshot.Lines.Select(line => line with
            {
                CashFlowAccountTypeAtOpening = line.CashFlowAccountType,
                CashFlowAccountTypeAtClosing = line.CashFlowAccountType
            }).ToArray()
        };
    }
}

public sealed record CashFlowStatementReadSnapshot(
    IReadOnlyList<CashFlowStatementLineSnapshot> Lines,
    IReadOnlyList<CashFlowStatementAllocationSnapshot> FinalizedAllocations,
    IReadOnlyList<CashFlowStatementDraftSnapshot> Drafts,
    IReadOnlyList<CashFlowNonCashDisclosureSnapshot> NonCashDisclosures);

public sealed record CashFlowStatementLineSnapshot(
    Guid JournalEntryId,
    DateTimeOffset PostedAt,
    string Description,
    int LineNumber,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    AccountType AccountType,
    CashFlowAccountType CashFlowAccountType,
    PostingSide Side,
    decimal Amount,
    string Currency)
{
    public DateOnly AccountingDate { get; init; }
    public CashFlowAccountType CashFlowAccountTypeAtOpening { get; init; }
    public CashFlowAccountType CashFlowAccountTypeAtClosing { get; init; }
}

public sealed record CashFlowStatementAllocationSnapshot(
    Guid JournalEntryId,
    int SourceLineNumber,
    decimal Amount,
    CashFlowActivity Activity,
    string Category,
    int? CounterpartLineNumber);

public sealed record CashFlowStatementDraftSnapshot(
    Guid JournalEntryId,
    int SourceLineNumber);

public sealed record CashFlowNonCashDisclosureSnapshot(
    Guid Id,
    Guid JournalEntryId,
    int SourceLineNumber,
    DateTimeOffset PostedAt,
    string Description,
    decimal Amount,
    string Currency,
    CashFlowActivity Activity,
    string Category,
    string? Memo)
{
    public DateOnly AccountingDate { get; init; }
}
