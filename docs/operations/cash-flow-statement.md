# IAS 7 cash-flow statement

## Endpoint

`GET /api/financial-books/{financialBookId}/reports/cash-flow-statement?from={from}&to={to}`

The period is half-open: `From` is inclusive and `To` is exclusive. Both values must be supplied and `From` must be earlier than `To`. The caller must own the financial book or be an active member.

## Direct-method presentation

The report returns:

- Opening cash and cash equivalents at `From`.
- Cash receipts, payments, and net cash flow for Operating, Investing, and Financing activities.
- Receipt/payment totals by finalized allocation category.
- Net increase/decrease in cash and cash equivalents.
- Closing cash and cash equivalents immediately before `To`.
- Reconciliation difference and an `IsReconciled` indicator.
- Explicit exceptions for cash movements that cannot be safely included.
- A separate `InternalCashTransfers` collection listing internal movements between cash/cash-equivalent accounts, including source and destination accounts, amount, currency, effective accounting date, actual posting timestamp, and journal entry.
- A separate `NonCashDisclosures` collection for non-cash investing and financing transactions, with source journal entry/line, effective accounting date, actual posting timestamp, amount, currency, activity, category, and memo.

Cash inflows are derived from debit-side cash/cash-equivalent lines; outflows are derived from credit-side lines. Their finalized allocations provide the activity and category. A split source line contributes to each category according to its allocation amount.

## Classification and safeguards

- Only posted journal entries are read. Draft allocation sets are never used in report totals.
- Only the current Finalized allocation version is used. Superseded versions are excluded.
- A cash/cash-equivalent line must have a finalized allocation that fully equals its source amount, unless the journal entry consists exclusively of cash/cash-equivalent lines. Classification is resolved from immutable account history at the line's `AccountingDate`.
- Journal entries consisting exclusively of cash/cash-equivalent lines are treated as internal movements and excluded from activity totals.
- For a multi-line internal-transfer journal entry, the report pairs credit-side source accounts with debit-side destination accounts deterministically by journal line number and splits amounts as needed. This pairing is a presentation-level allocation only: the journal entry itself does not store explicit source-to-destination relationships when multiple accounts exist on both sides. Account-level and total transferred amounts remain preserved.
- Cash lines in mixed cash/non-cash entries require explicit finalized allocation. Missing or Draft-only allocations are returned as exceptions and are not silently classified as Operating.
- Finalized allocations are checked again for a valid opposite-side, non-cash counterpart.
- Amounts in a currency other than the financial book base currency are not converted or added to base-currency totals. They are returned as `UNSUPPORTED_CURRENCY` exceptions; FX translation is not implemented.
- Report period membership is determined by the journal entry's `AccountingDate` using the half-open interval [From, To); `PostedAt` remains the actual system posting timestamp and is not the reporting-period date. Exception, internal-transfer, and non-cash disclosure rows expose both values so users can distinguish accounting-effective date from posting time.
- Unsupported-currency exceptions are limited to foreign-currency cash movements inside the requested period; historical foreign-currency movements do not contaminate later period reports.
- Non-cash disclosures are loaded independently of cash-classified journal entries and filtered by the linked entry's `AccountingDate` in the same half-open period. They never affect cash receipts, payments, net cash flow, or reconciliation.
- Opening and closing balances are derived from posted journal lines and are not stored. The account set is evaluated independently at the opening and closing cutoff dates, so a classification change during the period does not retroactively alter the opening cash population.
- The report is considered reconciled only when there are no exceptions and the closing-minus-opening cash movement equals the net cash flows.

## Scope and limitations

This IAS 7 direct-method projection uses effective-dated cash/cash-equivalent classification and finalized line allocations. Configurable interest/dividend policies, financing-liability movement disclosures (IAS 7.44A), and indirect-method adjustments remain subsequent capabilities. Category codes are reported as supplied; the API does not yet enforce a versioned category catalogue or entity-specific accounting policy.

The report does not claim full IFRS compliance by itself. The reporting framework and jurisdiction must be selected for the financial book and reviewed by the entity's accounting professional.


## Cash Flow Reconciliation

Independent control report:

`GET /api/financial-books/{financialBookId}/reports/cash-flow-reconciliation?from={from}&to={to}`

The report uses the same half-open period as the Cash Flow Statement. Trial Balance's underlying as-of query is inclusive by accounting date, so the report requests snapshots for the preceding calendar day (`From - 1 day` and `To - 1 day`). This reproduces the Cash Flow Statement's exclusive date boundaries. For accounts whose cash classification is stable across the period, debit/credit turnover is derived from the two Trial Balance snapshots. If an account's cash classification changes during the period, its turnover is instead calculated from journal lines classified at each line's `AccountingDate`, so movements after an account ceases to be cash are not incorrectly counted. The response's `TrialBalanceAsOf` reports the logical exclusive `To` boundary. Cash and cash-equivalent accounts are identified independently at the opening and closing cutoff dates using the same effective-dated classification history as the Cash Flow Statement.

Internal transfers in the period are deducted once from cash-account debits and once from cash-account credits. The resulting external inflows and outflows are compared separately with Cash Flow Statement receipts and payments. The response includes account-level turnover, both differences, the Trial Balance cutoff, and `IsReconciled`.

A report is reconciled only when the underlying Cash Flow Statement is reconciled and both turnover differences are zero. The Trial Balance snapshots and Cash Flow Statement therefore share the exact same period boundaries; callers should not compare reports generated with different cutoffs.
