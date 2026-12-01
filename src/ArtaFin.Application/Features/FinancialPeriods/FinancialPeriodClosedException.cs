namespace ArtaFin.Application.Features.FinancialPeriods;

public sealed class FinancialPeriodClosedException(Guid financialBookId, Guid financialPeriodId, DateOnly accountingDate)
    : InvalidOperationException($"Accounting date {accountingDate:yyyy-MM-dd} belongs to closed financial period {financialPeriodId}.")
{
    public Guid FinancialBookId { get; } = financialBookId;
    public Guid FinancialPeriodId { get; } = financialPeriodId;
    public DateOnly AccountingDate { get; } = accountingDate;
}
