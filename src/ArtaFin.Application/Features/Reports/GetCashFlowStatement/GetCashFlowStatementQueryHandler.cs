using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.Accounts.CreateAccount;
using ArtaFin.Domain.Finance;
using MediatR;

namespace ArtaFin.Application.Features.Reports.GetCashFlowStatement;

public sealed class GetCashFlowStatementQueryHandler(
    ICurrentUser currentUser,
    IFinancialBookRepository financialBookRepository,
    ICashFlowStatementReadRepository cashFlowStatementReadRepository,
    TimeProvider timeProvider)
    : IRequestHandler<GetCashFlowStatementQuery, CashFlowStatementResult>
{
    public async Task<CashFlowStatementResult> Handle(
        GetCashFlowStatementQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.FinancialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(query));
        if (query.From >= query.To)
            throw new ArgumentException("From must be earlier than To.", nameof(query));

        var book = await financialBookRepository.GetByIdAsync(
            query.FinancialBookId, cancellationToken);

        if (book is null)
            throw new FinancialBookAccessDeniedException();

        if (!book.IsOwnedBy(currentUser.UserId))
        {
            var member = await financialBookRepository.GetMemberAsync(
                book.Id, currentUser.UserId, cancellationToken);
            if (member is null || !member.IsActiveAt(timeProvider.GetUtcNow()))
                throw new FinancialBookAccessDeniedException();
        }

        static DateOnly AccountingDateOf(DateOnly accountingDate, DateTimeOffset postedAt) =>
            accountingDate == default ? DateOnly.FromDateTime(postedAt.UtcDateTime) : accountingDate;

        var fromDate = DateOnly.FromDateTime(query.From.UtcDateTime);
        var toDate = DateOnly.FromDateTime(query.To.UtcDateTime);
        var snapshot = await cashFlowStatementReadRepository.GetForPeriodAsync(
            book.Id, fromDate, query.To, cancellationToken);

        var entries = snapshot.Lines
            .GroupBy(line => line.JournalEntryId)
            .ToDictionary(group => group.Key, group => group.ToArray());

        var finalized = snapshot.FinalizedAllocations
            .GroupBy(item => (item.JournalEntryId, item.SourceLineNumber))
            .ToDictionary(group => group.Key, group => group.ToArray());

        var drafts = snapshot.Drafts
            .Select(item => (item.JournalEntryId, item.SourceLineNumber))
            .ToHashSet();

        var exceptions = new List<CashFlowStatementExceptionResult>();
        var internalCashTransfers = new List<CashFlowInternalTransferResult>();
        var categoryTotals = new Dictionary<(CashFlowActivity Activity, string Category), (decimal Receipts, decimal Payments)>();

        decimal CashBalanceAt(DateOnly date, bool opening) =>
            snapshot.Lines
                .Where(line =>
                    AccountingDateOf(line.AccountingDate, line.PostedAt) < date &&
                    (opening
                        ? line.CashFlowAccountTypeAtOpening is CashFlowAccountType.Cash or CashFlowAccountType.CashEquivalent
                        : line.CashFlowAccountTypeAtClosing is CashFlowAccountType.Cash or CashFlowAccountType.CashEquivalent) &&
                    StringComparer.Ordinal.Equals(line.Currency, book.BaseCurrency.Code))
                .Sum(line => line.Side == PostingSide.Debit ? line.Amount : -line.Amount);

        var openingCash = CashBalanceAt(fromDate, opening: true);
        var closingCash = CashBalanceAt(toDate, opening: false);

        foreach (var line in snapshot.Lines.Where(line =>
                     AccountingDateOf(line.AccountingDate, line.PostedAt) >= fromDate &&
                     AccountingDateOf(line.AccountingDate, line.PostedAt) < toDate &&
                     (line.CashFlowAccountType is CashFlowAccountType.Cash or CashFlowAccountType.CashEquivalent) &&
                     !StringComparer.Ordinal.Equals(line.Currency, book.BaseCurrency.Code)))
        {
            exceptions.Add(ToException(
                "UNSUPPORTED_CURRENCY",
                $"Cash movement currency {line.Currency} cannot be converted to the financial book base currency {book.BaseCurrency.Code}; foreign-currency translation is not implemented.",
                line));
        }

        foreach (var entry in entries.Values)
        {
            var cashLines = entry
                .Where(line => line.CashFlowAccountType is CashFlowAccountType.Cash or CashFlowAccountType.CashEquivalent)
                .ToArray();

            if (cashLines.Length == 0)
                continue;

            // A journal entry made exclusively of cash/cash-equivalent accounts
            // is an internal movement and is excluded from external cash flows.
            if (cashLines.Length == entry.Length)
            {
                if (AccountingDateOf(cashLines[0].AccountingDate, cashLines[0].PostedAt) >= fromDate && AccountingDateOf(cashLines[0].AccountingDate, cashLines[0].PostedAt) < toDate)
                    internalCashTransfers.AddRange(BuildInternalTransfers(cashLines));
                continue;
            }

            foreach (var cashLine in cashLines.Where(line =>
                         AccountingDateOf(line.AccountingDate, line.PostedAt) >= fromDate &&
                         AccountingDateOf(line.AccountingDate, line.PostedAt) < toDate &&
                         StringComparer.Ordinal.Equals(line.Currency, book.BaseCurrency.Code)))
            {
                var key = (cashLine.JournalEntryId, cashLine.LineNumber);
                if (!finalized.TryGetValue(key, out var allocations) || allocations.Length == 0)
                {
                    exceptions.Add(ToException(
                        drafts.Contains(key) ? "ALLOCATION_DRAFT_NOT_FINALIZED" : "UNCLASSIFIED_CASH_MOVEMENT",
                        drafts.Contains(key)
                            ? "A cash-flow allocation Draft exists but has not been finalized; Draft data is excluded from financial statements."
                            : "This cash/cash-equivalent movement has no finalized cash-flow allocation.",
                        cashLine));
                    continue;
                }

                var invalidCounterpart = allocations.Any(allocation =>
                {
                    if (!allocation.CounterpartLineNumber.HasValue)
                        return true;

                    var counterpart = entry.SingleOrDefault(line =>
                        line.LineNumber == allocation.CounterpartLineNumber.Value);

                    return counterpart is null ||
                           counterpart.Side == cashLine.Side ||
                           counterpart.CashFlowAccountType is CashFlowAccountType.Cash or CashFlowAccountType.CashEquivalent;
                });

                if (invalidCounterpart || allocations.Sum(item => item.Amount) != cashLine.Amount)
                {
                    exceptions.Add(ToException(
                        "INVALID_FINALIZED_ALLOCATION",
                        "The finalized allocation does not fully and validly classify its source cash line.",
                        cashLine));
                    continue;
                }

                foreach (var allocation in allocations)
                {
                    var categoryKey = (allocation.Activity, allocation.Category);
                    categoryTotals.TryGetValue(categoryKey, out var totals);

                    if (cashLine.Side == PostingSide.Debit)
                        totals.Receipts += allocation.Amount;
                    else
                        totals.Payments += allocation.Amount;

                    categoryTotals[categoryKey] = totals;
                }
            }
        }

        var categories = categoryTotals
            .OrderBy(item => item.Key.Activity)
            .ThenBy(item => item.Key.Category, StringComparer.Ordinal)
            .Select(item => new CashFlowCategoryResult(
                item.Key.Activity,
                item.Key.Category,
                item.Value.Receipts,
                item.Value.Payments,
                item.Value.Receipts - item.Value.Payments))
            .ToArray();

        var activities = Enum.GetValues<CashFlowActivity>()
            .Select(activity =>
            {
                var rows = categories.Where(item => item.Activity == activity).ToArray();
                var receipts = rows.Sum(item => item.CashReceipts);
                var payments = rows.Sum(item => item.CashPayments);
                return new CashFlowActivityResult(
                    activity, receipts, payments, receipts - payments);
            })
            .ToArray();

        var netIncreaseDecrease = activities.Sum(item => item.NetCashFlow);
        var reconciliationDifference = closingCash - openingCash - netIncreaseDecrease;
        var isReconciled = exceptions.Count == 0 && reconciliationDifference == 0m;

        return new CashFlowStatementResult(
            query.From,
            query.To,
            book.BaseCurrency.Code,
            openingCash,
            activities,
            categories,
            netIncreaseDecrease,
            closingCash,
            reconciliationDifference,
            isReconciled,
            exceptions,
            internalCashTransfers.OrderBy(item => item.PostedAt).ThenBy(item => item.JournalEntryId).ToArray(),
            snapshot.NonCashDisclosures
                .Where(item => AccountingDateOf(item.AccountingDate, item.PostedAt) >= fromDate && AccountingDateOf(item.AccountingDate, item.PostedAt) < toDate)
                .Select(item => new CashFlowNonCashDisclosureResult(
                    item.Id,
                    item.JournalEntryId,
                    item.SourceLineNumber,
                    item.PostedAt,
                    AccountingDateOf(item.AccountingDate, item.PostedAt),
                    item.Description,
                    item.Amount,
                    item.Currency,
                    item.Activity,
                    item.Category,
                    item.Memo))
                .ToArray());
    }


    private static IReadOnlyList<CashFlowInternalTransferResult> BuildInternalTransfers(
        IReadOnlyList<CashFlowStatementLineSnapshot> cashLines)
    {
        var transfers = new List<CashFlowInternalTransferResult>();

        foreach (var currencyGroup in cashLines.GroupBy(line => line.Currency, StringComparer.Ordinal))
        {
            var debits = currencyGroup.Where(line => line.Side == PostingSide.Debit)
                .OrderBy(line => line.LineNumber).ToArray();
            var credits = currencyGroup.Where(line => line.Side == PostingSide.Credit)
                .OrderBy(line => line.LineNumber).ToArray();

            var debitIndex = 0;
            var creditIndex = 0;
            var debitRemaining = debits.Length > 0 ? debits[0].Amount : 0m;
            var creditRemaining = credits.Length > 0 ? credits[0].Amount : 0m;

            while (debitIndex < debits.Length && creditIndex < credits.Length)
            {
                var debit = debits[debitIndex];
                var credit = credits[creditIndex];
                var amount = Math.Min(debitRemaining, creditRemaining);

                if (amount > 0)
                {
                    transfers.Add(new CashFlowInternalTransferResult(
                        debit.JournalEntryId,
                        debit.PostedAt,
                        debit.AccountingDate == default ? DateOnly.FromDateTime(debit.PostedAt.UtcDateTime) : debit.AccountingDate,
                        debit.Description,
                        credit.AccountCode,
                        credit.AccountName,
                        debit.AccountCode,
                        debit.AccountName,
                        amount,
                        debit.Currency));
                }

                debitRemaining -= amount;
                creditRemaining -= amount;

                if (debitRemaining == 0m && ++debitIndex < debits.Length)
                    debitRemaining = debits[debitIndex].Amount;
                if (creditRemaining == 0m && ++creditIndex < credits.Length)
                    creditRemaining = credits[creditIndex].Amount;
            }
        }

        return transfers;
    }

    private static CashFlowStatementExceptionResult ToException(
        string code,
        string message,
        CashFlowStatementLineSnapshot line) =>
        new(code, message, line.JournalEntryId, line.LineNumber,
            line.PostedAt, line.AccountingDate == default ? DateOnly.FromDateTime(line.PostedAt.UtcDateTime) : line.AccountingDate,
            line.Description, line.Amount, line.Currency);
}
