using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using ArtaFin.Infrastructure.Persistence.Queries;

namespace ArtaFin.Infrastructure.Persistence.Repositories;

/// <summary>
/// Reads posted journal lines with cash-flow classification resolved at the
/// movement date and independently at each reporting balance-sheet cutoff.
/// </summary>
internal sealed class CashFlowStatementReadRepository(ArtaFinDbContext dbContext)
    : ICashFlowStatementReadRepository
{
    public Task<CashFlowStatementReadSnapshot> GetBeforeAsync(
        Guid financialBookId,
        DateTimeOffset to,
        CancellationToken cancellationToken) =>
        GetForPeriodAsync(financialBookId, DateOnly.MinValue, to, cancellationToken);

    public async Task<CashFlowStatementReadSnapshot> GetForPeriodAsync(
        Guid financialBookId,
        DateOnly fromDate,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var closingDate = DateOnly.FromDateTime(to.UtcDateTime);

        var entryIds = await (
            from entry in dbContext.JournalEntries.AsNoTracking()
            where entry.FinancialBookId == financialBookId &&
                  (entry.AccountingDate < closingDate ||
                   (entry.AccountingDate == closingDate && entry.PostedAt < to))
            from line in entry.Lines
            join account in dbContext.Accounts.AsNoTracking()
                on new { line.FinancialBookId, line.AccountId }
                equals new { account.FinancialBookId, AccountId = account.Id }
            let movementType = dbContext.AccountCashFlowClassifications
                .Where(item => item.FinancialBookId == entry.FinancialBookId &&
                               item.AccountId == account.Id &&
                               item.EffectiveFrom <= entry.AccountingDate)
                .OrderByDescending(item => item.EffectiveFrom)
                .Select(item => item.CashFlowAccountType)
                .FirstOrDefault()
            let openingType = dbContext.AccountCashFlowClassifications
                .Where(item => item.FinancialBookId == entry.FinancialBookId &&
                               item.AccountId == account.Id &&
                               item.EffectiveFrom <= fromDate)
                .OrderByDescending(item => item.EffectiveFrom)
                .Select(item => item.CashFlowAccountType)
                .FirstOrDefault()
            let closingType = dbContext.AccountCashFlowClassifications
                .Where(item => item.FinancialBookId == entry.FinancialBookId &&
                               item.AccountId == account.Id &&
                               item.EffectiveFrom <= closingDate)
                .OrderByDescending(item => item.EffectiveFrom)
                .Select(item => item.CashFlowAccountType)
                .FirstOrDefault()
            where movementType != CashFlowAccountType.None ||
                  openingType != CashFlowAccountType.None ||
                  closingType != CashFlowAccountType.None
            select entry.Id)
            .Distinct()
            .ToListAsync(cancellationToken);

        var lines = await (
            from entry in dbContext.JournalEntries.AsNoTracking()
            where entry.FinancialBookId == financialBookId &&
                  (entry.AccountingDate < closingDate ||
                   (entry.AccountingDate == closingDate && entry.PostedAt < to)) &&
                  entryIds.Contains(entry.Id)
            from line in entry.Lines
            join account in dbContext.Accounts.AsNoTracking()
                on new { line.FinancialBookId, line.AccountId }
                equals new { account.FinancialBookId, AccountId = account.Id }
            let movementType = dbContext.AccountCashFlowClassifications
                .Where(item => item.FinancialBookId == entry.FinancialBookId &&
                               item.AccountId == account.Id &&
                               item.EffectiveFrom <= entry.AccountingDate)
                .OrderByDescending(item => item.EffectiveFrom)
                .Select(item => item.CashFlowAccountType)
                .FirstOrDefault()
            let openingType = dbContext.AccountCashFlowClassifications
                .Where(item => item.FinancialBookId == entry.FinancialBookId &&
                               item.AccountId == account.Id &&
                               item.EffectiveFrom <= fromDate)
                .OrderByDescending(item => item.EffectiveFrom)
                .Select(item => item.CashFlowAccountType)
                .FirstOrDefault()
            let closingType = dbContext.AccountCashFlowClassifications
                .Where(item => item.FinancialBookId == entry.FinancialBookId &&
                               item.AccountId == account.Id &&
                               item.EffectiveFrom <= closingDate)
                .OrderByDescending(item => item.EffectiveFrom)
                .Select(item => item.CashFlowAccountType)
                .FirstOrDefault()
            select new CashFlowStatementLineSnapshot(
                entry.Id, entry.PostedAt, entry.Description, line.LineNumber,
                account.Id, account.Code, account.Name, account.Type, movementType,
                line.Side, EF.Property<decimal>(line, "_amount"),
                EF.Property<string>(line, "_currency"))
            {
                AccountingDate = entry.AccountingDate,
                CashFlowAccountTypeAtOpening = openingType,
                CashFlowAccountTypeAtClosing = closingType
            })
            .ToListAsync(cancellationToken);

        var sets = await dbContext.CashFlowAllocationSets
            .AsNoTracking()
            .Include(set => set.Allocations)
            .Where(set => set.FinancialBookId == financialBookId &&
                          entryIds.Contains(set.SourceJournalEntryId) &&
                          set.Status != CashFlowAllocationSetStatus.Superseded)
            .ToListAsync(cancellationToken);

        var finalized = sets
            .Where(set => set.Status == CashFlowAllocationSetStatus.Finalized)
            .SelectMany(set => set.Allocations.Select(allocation =>
                new CashFlowStatementAllocationSnapshot(
                    set.SourceJournalEntryId, set.SourceLineNumber, allocation.Amount,
                    allocation.Activity, allocation.Category, allocation.CounterpartLineNumber)))
            .ToArray();

        var drafts = sets
            .Where(set => set.Status == CashFlowAllocationSetStatus.Draft)
            .Select(set => new CashFlowStatementDraftSnapshot(
                set.SourceJournalEntryId, set.SourceLineNumber))
            .ToArray();

        var nonCashDisclosures = await (
            from disclosure in dbContext.CashFlowNonCashDisclosures.AsNoTracking()
            join entry in dbContext.JournalEntries.AsNoTracking()
                on disclosure.JournalEntryId equals entry.Id
            where disclosure.FinancialBookId == financialBookId &&
                  entry.FinancialBookId == financialBookId &&
                  (entry.AccountingDate < closingDate ||
                   (entry.AccountingDate == closingDate && entry.PostedAt < to))
            orderby entry.PostedAt, disclosure.SourceLineNumber
            select new CashFlowNonCashDisclosureSnapshot(
                disclosure.Id, entry.Id, disclosure.SourceLineNumber, entry.PostedAt,
                entry.Description, disclosure.Amount, disclosure.Currency,
                disclosure.Activity, disclosure.Category, disclosure.Memo)
            { AccountingDate = entry.AccountingDate })
            .ToListAsync(cancellationToken);

        return new CashFlowStatementReadSnapshot(lines, finalized, drafts, nonCashDisclosures);
    }
}
