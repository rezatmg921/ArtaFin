using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.FixedAssets.ReconcileFixedAssets;

public sealed record FixedAssetReconciliationQuery(Guid FinancialBookId, DateOnly AsOfDate)
    : IRequest<FixedAssetReconciliationReport>;

public sealed record FixedAssetReconciliationReport(
    Guid FinancialBookId, DateOnly AsOfDate, string Currency,
    decimal TotalCost, decimal TotalAccumulatedDepreciation, decimal NetBookValue,
    IReadOnlyList<FixedAssetReconciliationAssetRow> Assets,
    IReadOnlyList<FixedAssetReconciliationAccountRow> Accounts,
    decimal TotalAccumulatedImpairment = 0m);

public sealed record FixedAssetReconciliationAssetRow(
    Guid FixedAssetId, string AssetNumber, string Name, string Status,
    DateOnly CapitalizationDate, DateOnly? DisposalDate, decimal AcquisitionCost,
    decimal AccumulatedDepreciation, decimal NetBookValue, DateOnly? LastDepreciationDate,
    decimal AccumulatedImpairment = 0m);

public sealed record FixedAssetReconciliationAccountRow(
    Guid AccountId, string AccountCode, string AccountName, string AccountRole,
    decimal SubledgerBalance, decimal GeneralLedgerBalance, decimal Difference, bool IsReconciled);

public sealed class FixedAssetReconciliationQueryHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    IFixedAssetReconciliationReadRepository reconciliationRepository,
    TimeProvider timeProvider)
    : IRequestHandler<FixedAssetReconciliationQuery, FixedAssetReconciliationReport>
{
    public async Task<FixedAssetReconciliationReport> Handle(
        FixedAssetReconciliationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.FinancialBookId == Guid.Empty || query.AsOfDate == default)
            throw new ArgumentException("Financial book and as-of date are required.", nameof(query));

        var book = await financialBookRepository.GetByIdAsync(query.FinancialBookId, cancellationToken);
        if (book is null) throw new FinancialBookAccessDeniedException();
        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var member = await financialBookRepository.GetMemberAsync(book.Id, currentUser.UserId, cancellationToken);
            if (member is null || !member.IsActiveAt(timeProvider.GetUtcNow()))
                throw new FinancialBookAccessDeniedException();
        }

        var data = await reconciliationRepository.GetAsync(book.Id, query.AsOfDate, cancellationToken);
        var assets = data.Assets.Select(asset =>
        {
            var disposed = asset.DisposalDate.HasValue;
            var depreciableBase = Math.Max(0m, asset.AcquisitionCost - asset.ResidualValue);
            var depreciation = Math.Min(asset.PostedDepreciation, depreciableBase);
            var impairment = Math.Min(asset.PostedImpairment, Math.Max(0m, depreciableBase - depreciation));
            var cost = disposed ? 0m : asset.AcquisitionCost;
            var accumulated = disposed ? 0m : depreciation;
            var accumulatedImpairment = disposed ? 0m : impairment;
            return new FixedAssetReconciliationAssetRow(
                asset.AssetId, asset.AssetNumber, asset.Name,
                disposed ? FixedAssetStatus.Disposed.ToString() :
                    depreciation >= asset.AcquisitionCost - asset.ResidualValue
                        ? FixedAssetStatus.FullyDepreciated.ToString()
                        : FixedAssetStatus.Active.ToString(),
                asset.CapitalizationDate, asset.DisposalDate, cost, accumulated,
                cost - accumulated - accumulatedImpairment, asset.LastDepreciationDate,
                accumulatedImpairment);
        }).ToArray();

        var accountRows = new List<FixedAssetReconciliationAccountRow>();
        var costAccountIds = data.Assets.Select(asset => asset.CostAccountId).Distinct();
        var accumulatedAccountIds = data.Assets.Select(asset => asset.AccumulatedDepreciationAccountId).Distinct();
        var impairmentAccountIds = data.Assets.Where(asset => asset.AccumulatedImpairmentAccountId.HasValue)
            .Select(asset => asset.AccumulatedImpairmentAccountId!.Value).Distinct();
        foreach (var accountId in costAccountIds)
        {
            var subledger = data.Assets.Where(asset => asset.CostAccountId == accountId && !asset.DisposalDate.HasValue)
                .Sum(asset => asset.AcquisitionCost);
            AddAccountRow(accountId, "Cost", subledger, AccountNormalBalance.Debit);
        }
        foreach (var accountId in accumulatedAccountIds)
        {
            var subledger = data.Assets.Where(asset => asset.AccumulatedDepreciationAccountId == accountId && !asset.DisposalDate.HasValue)
                .Sum(asset => Math.Min(asset.PostedDepreciation +
                    (asset.AccumulatedImpairmentAccountId is null ? asset.PostedImpairment : 0m),
                    asset.AcquisitionCost - asset.ResidualValue));
            AddAccountRow(accountId, "AccumulatedDepreciation", subledger, AccountNormalBalance.Credit);
        }
        foreach (var accountId in impairmentAccountIds)
        {
            var subledger = data.Assets.Where(asset =>
                    asset.AccumulatedImpairmentAccountId == accountId &&
                    !asset.DisposalDate.HasValue)
                .Sum(asset => Math.Min(asset.PostedImpairment,
                    Math.Max(0m, asset.AcquisitionCost - asset.ResidualValue - asset.PostedDepreciation)));
            if (subledger > 0m)
                AddAccountRow(accountId, "AccumulatedImpairment", subledger, AccountNormalBalance.Credit);
        }

        return new FixedAssetReconciliationReport(
            book.Id, query.AsOfDate, book.BaseCurrency.Code,
            assets.Sum(asset => asset.AcquisitionCost),
            assets.Sum(asset => asset.AccumulatedDepreciation),
            assets.Sum(asset => asset.NetBookValue), assets, accountRows,
            assets.Sum(asset => asset.AccumulatedImpairment));

        void AddAccountRow(Guid accountId, string role, decimal subledger, AccountNormalBalance expectedNormal)
        {
            var ledger = data.Ledger.SingleOrDefault(item => item.AccountId == accountId);
            var gl = ledger is null ? 0m :
                expectedNormal == AccountNormalBalance.Debit
                    ? ledger.Debits - ledger.Credits
                    : ledger.Credits - ledger.Debits;
            accountRows.Add(new FixedAssetReconciliationAccountRow(
                accountId, ledger?.AccountCode ?? string.Empty, ledger?.AccountName ?? string.Empty,
                role, subledger, gl, subledger - gl, subledger == gl));
        }
    }
}
