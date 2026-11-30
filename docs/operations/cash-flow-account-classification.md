# Cash flow account classification

Cash and cash-equivalent classification is effective-dated. The account columns remain a latest-classification projection for account responses and compatibility; the immutable history table is the source of truth for accounting and reporting.

## Configure an account

Use the existing account update endpoint:

`PUT /api/financial-books/{financialBookId}/accounts/{accountId}`

The endpoint requires the current account ETag in `If-Match`. To change cash-flow classification, supply all of:

- `cashFlowAccountType`: `None`, `Cash`, or `CashEquivalent`.
- `cashFlowClassificationEffectiveFrom`: explicit accounting-effective date in `yyyy-MM-dd` format.
- `cashEquivalentMaturityDays`: required for `CashEquivalent`; acquisition maturity must be 0–90 days.
- `cashEquivalentRiskInsignificant`: must be `true` for `CashEquivalent`.

Example for a cash account:

```json
{
  "name": "Main bank",
  "cashFlowAccountType": "Cash",
  "cashFlowClassificationEffectiveFrom": "2026-12-01"
}
```

Example for a qualifying cash equivalent:

```json
{
  "name": "Short-term deposit",
  "cashFlowAccountType": "CashEquivalent",
  "cashFlowClassificationEffectiveFrom": "2026-12-01",
  "cashEquivalentMaturityDays": 60,
  "cashEquivalentRiskInsignificant": true
}
```

To remove the classification, send `cashFlowAccountType: "None"`, the effective date, and omit the assessment fields.

## History and accounting safeguards

- Only Asset accounts can be classified as Cash or CashEquivalent.
- Each classification is appended to `AccountCashFlowClassifications`; previous rows are not overwritten.
- The effective classification for a date is the row with the greatest `EffectiveFrom` that is less than or equal to that date.
- A unique account/effective-date key prevents two classifications for the same account on the same date.
- New accounts receive a `None` baseline automatically. Existing accounts are backfilled from their current classification at `DateOnly.MinValue`; this is a compatibility baseline, not a claim about when the historical assessment was originally made.
- Classification changes require an explicit date and use the account's existing ETag/row-version concurrency protection.
- Until a financial-period closing/locking capability exists, changes are forward-only: an effective date earlier than the financial book's current local accounting date is rejected. This conservative rule prevents a classification edit from silently rewriting prior-period reports.
- History rows cannot be modified or independently deleted. They are removed only when an unused account itself is deleted.

A CashEquivalent still requires the IAS 7 qualitative tests: it must be held to meet short-term cash commitments, readily convertible to a known amount of cash, and subject to an insignificant risk of changes in value. The 90-day value is a practical validation boundary, not a substitute for those tests.
