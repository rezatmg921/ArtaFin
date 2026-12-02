using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace ArtaFin.Infrastructure.Persistence.Repositories;

internal sealed class FixedAssetReconciliationReadRepository(ArtaFinDbContext dbContext)
    : IFixedAssetReconciliationReadRepository
{
    public async Task<FixedAssetReconciliationData> GetAsync(
        Guid financialBookId, DateOnly asOfDate, CancellationToken cancellationToken)
    {
        var assets = await dbContext.FixedAssets.AsNoTracking()
            .Where(asset => asset.FinancialBookId == financialBookId)
            .Join(
                dbContext.FixedAssetEvents.AsNoTracking().Where(item =>
                    item.FinancialBookId == financialBookId &&
                    item.EventType == FixedAssetEventType.Capitalized &&
                    item.AccountingDate <= asOfDate),
                asset => asset.Id,
                capitalized => capitalized.FixedAssetId,
                (asset, capitalized) => new { Asset = asset, Capitalized = capitalized })
            .ToListAsync(cancellationToken);

        var assetIds = assets.Select(item => item.Asset.Id).ToArray();
        if (assetIds.Length == 0)
        {
            var emptyLedger = await GetLedgerAsync(financialBookId, asOfDate, cancellationToken);
            return new FixedAssetReconciliationData([], emptyLedger);
        }

        var disposalEvents = await dbContext.FixedAssetEvents.AsNoTracking()
            .Where(item => item.FinancialBookId == financialBookId &&
                assetIds.Contains(item.FixedAssetId) &&
                item.EventType == FixedAssetEventType.Disposed &&
                item.AccountingDate <= asOfDate)
            .Select(item => new { item.FixedAssetId, item.AccountingDate })
            .ToListAsync(cancellationToken);

        var depreciationRuns = await dbContext.FixedAssetDepreciationRuns.AsNoTracking()
            .Where(run => run.FinancialBookId == financialBookId &&
                assetIds.Contains(run.FixedAssetId) && run.AccountingDate <= asOfDate)
            .Select(run => new { run.FixedAssetId, run.Amount, run.AccountingDate })
            .ToListAsync(cancellationToken);

        var impairmentEvents = await dbContext.FixedAssetEvents.AsNoTracking()
            .Where(item => item.FinancialBookId == financialBookId &&
                assetIds.Contains(item.FixedAssetId) &&
                (item.EventType == FixedAssetEventType.ImpairmentPosted ||
                 item.EventType == FixedAssetEventType.ImpairmentReversed) &&
                item.AccountingDate <= asOfDate)
            .Select(item => new { item.FixedAssetId, item.Amount, item.AccountingDate, item.EventType })
            .ToListAsync(cancellationToken);

        var rows = assets.Select(item =>
        {
            var disposalDate = disposalEvents
                .Where(e => e.FixedAssetId == item.Asset.Id)
                .Select(e => (DateOnly?)e.AccountingDate)
                .Min();
            var runs = depreciationRuns.Where(run => run.FixedAssetId == item.Asset.Id).ToArray();
            return new FixedAssetReconciliationAssetData(
                item.Asset.Id, item.Asset.AssetNumber, item.Asset.Name, item.Asset.Currency,
                item.Asset.Status, item.Capitalized.AccountingDate, disposalDate,
                item.Asset.AcquisitionCost, item.Asset.ResidualValue, item.Asset.CostAccountId,
                item.Asset.AccumulatedDepreciationAccountId,
                runs.Sum(run => run.Amount),
                runs.Length == 0 ? null : runs.Max(run => run.AccountingDate),
                item.Asset.AccumulatedImpairmentAccountId,
                impairmentEvents.Where(e => e.FixedAssetId == item.Asset.Id &&
                    e.EventType == FixedAssetEventType.ImpairmentPosted).Sum(e => e.Amount) -
                impairmentEvents.Where(e => e.FixedAssetId == item.Asset.Id &&
                    e.EventType == FixedAssetEventType.ImpairmentReversed).Sum(e => e.Amount));
        }).OrderBy(item => item.AssetNumber).ToArray();

        var ledger = await GetLedgerAsync(financialBookId, asOfDate, cancellationToken);
        return new FixedAssetReconciliationData(rows, ledger);
    }

    private async Task<IReadOnlyList<FixedAssetReconciliationLedgerData>> GetLedgerAsync(
        Guid financialBookId, DateOnly asOfDate, CancellationToken cancellationToken)
    {
        var accounts = await dbContext.Accounts.AsNoTracking()
            .Where(account => account.FinancialBookId == financialBookId)
            .Select(account => new { account.Id, account.Code, account.Name, account.NormalBalance })
            .ToListAsync(cancellationToken);
        var accountIds = accounts.Select(account => account.Id).ToArray();

        var lines = await dbContext.JournalEntries.AsNoTracking()
            .Where(entry => entry.FinancialBookId == financialBookId && entry.AccountingDate <= asOfDate)
            .SelectMany(entry => entry.Lines, (entry, line) => new
            {
                line.AccountId, line.Side, Amount = EF.Property<decimal>(line, "_amount")
            })
            .Where(line => accountIds.Contains(line.AccountId))
            .ToListAsync(cancellationToken);

        return accounts.Select(account =>
        {
            var accountLines = lines.Where(line => line.AccountId == account.Id).ToArray();
            return new FixedAssetReconciliationLedgerData(
                account.Id, account.Code, account.Name, account.NormalBalance,
                accountLines.Where(line => line.Side == PostingSide.Debit).Sum(line => line.Amount),
                accountLines.Where(line => line.Side == PostingSide.Credit).Sum(line => line.Amount));
        }).ToArray();
    }
}
