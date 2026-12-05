# Fixed Assets API

All routes are scoped to a financial book. Dates use ISO-8601 calendar dates (`YYYY-MM-DD`). Amounts are expressed in the financial book's base currency; foreign-currency fixed assets are not supported by this release.

## Permissions

| Capability | Permission |
|---|---|
| Create an asset | `Accounts.Create` |
| List, read, reconcile assets | `Accounts.Read` |
| Edit draft metadata, create depreciation policy, configure impairment accounts | `Accounts.Update` |
| Capitalize, post depreciation, impairment, impairment reversal, dispose | `Transactions.Create` |

## Asset register

### Create draft asset

`POST /api/financial-books/{financialBookId}/fixed-assets`

Required body fields:

```json
{
  "assetNumber": "FA-001",
  "name": "Production machine",
  "assetClass": "Machinery",
  "acquisitionDate": "2026-01-01",
  "inServiceDate": "2026-01-01",
  "acquisitionCost": 100000,
  "residualValue": 10000,
  "usefulLifeMonths": 60,
  "currency": "USD",
  "costAccountId": "00000000-0000-0000-0000-000000000001",
  "accumulatedDepreciationAccountId": "00000000-0000-0000-0000-000000000002",
  "depreciationExpenseAccountId": "00000000-0000-0000-0000-000000000003"
}
```

Optional fields: `description`, `location`, `custodian`, `disposalGainLossAccountId`, `accumulatedImpairmentAccountId`, and `impairmentExpenseAccountId`. Impairment accounts must be supplied together and must be distinct from the other linked accounts.

Returns `201 Created` with `fixedAssetId`.

### List assets

`GET /api/financial-books/{financialBookId}/fixed-assets?page=1&pageSize=50&status=Active`

- `page` defaults to 1.
- `pageSize` defaults to 50 and must be between 1 and 100.
- `status` is optional: `Draft`, `Active`, `FullyDepreciated`, or `Disposed`.

Returns a page of register items and `hasMore`.

### Read asset

`GET /api/financial-books/{financialBookId}/fixed-assets/{fixedAssetId}`

Returns the asset detail, including account mappings, status, and capitalization reference; returns `404` when not found or inaccessible.

### Lifecycle event history

`GET /api/financial-books/{financialBookId}/fixed-assets/{fixedAssetId}/events`

Returns the immutable lifecycle audit trail in accounting-date order, including event type, amount, journal-entry reference, actor, and correction link. Requires `Accounts.Read`.

### Edit draft metadata

`PUT /api/financial-books/{financialBookId}/fixed-assets/{fixedAssetId}`

Body: `name`, `assetClass`, and optional `description`, `location`, `custodian`. Only draft assets can be edited. Returns `204 No Content` or `404 Not Found`.

## Accounting workflows

All posting workflows use the financial-book period lock and validate that the accounting date is open. Journal entries and immutable asset events/runs are persisted in the same transaction. Retrying an already-posted period/action returns the original journal-entry reference where the workflow is idempotent.

### Capitalize

`POST /api/financial-books/{financialBookId}/fixed-assets/{fixedAssetId}/capitalization`

Body: `{ "creditAccountId": "...", "accountingDate": "2026-01-01" }`; `accountingDate` is optional. Returns `201 Created` with the journal-entry reference.

### Depreciation policy history

`GET /api/financial-books/{financialBookId}/fixed-assets/depreciation-policies`

Returns immutable policy versions ordered newest first. Requires `Accounts.Read`.

### Depreciation policy

`POST /api/financial-books/{financialBookId}/fixed-assets/depreciation-policies`

Body: `{ "effectiveFrom": "2026-01-01", "startConvention": "InServiceMonth", "rounding": "ToEven" }`.

The effective date must be the first day of a month. Policies are immutable, book-scoped, versioned, and effective-dated. Returns `201 Created`.

### Depreciation run history

`GET /api/financial-books/{financialBookId}/fixed-assets/{fixedAssetId}/depreciation-runs`

Returns the asset's posted depreciation runs in chronological period order, including amount, policy version, accounting date, and journal-entry reference. Requires `Accounts.Read`.

### Post depreciation

`POST /api/financial-books/{financialBookId}/fixed-assets/{fixedAssetId}/depreciation-runs`

Body: `{ "periodStart": "2026-02-01", "accountingDate": "2026-02-28" }`; `accountingDate` is optional. `periodStart` must be the first day of a month. At most one run is posted for an asset and period.

### Configure impairment accounts

`PUT /api/financial-books/{financialBookId}/fixed-assets/{fixedAssetId}/impairment-accounts`

Body: `{ "accumulatedImpairmentAccountId": "...", "impairmentExpenseAccountId": "..." }`.

Both accounts are required, must be active, belong to the same book, have the required normal balances/types, and be distinct from the asset's other accounts. Once impairment events exist, changing these mappings is blocked pending an explicit reclassification workflow. Returns `204 No Content`.

### Post impairment

`POST /api/financial-books/{financialBookId}/fixed-assets/{fixedAssetId}/impairment`

Body: `{ "recoverableAmount": 70000, "accountingDate": "2026-11-30" }`; `accountingDate` is optional.

The recoverable amount must be below carrying amount and not below residual value. Dedicated impairment accounts must be configured. Returns `200 OK` with the journal-entry reference.

### Reverse impairment (IAS 36)

`POST /api/financial-books/{financialBookId}/fixed-assets/{fixedAssetId}/impairment-reversal`

Body: `{ "recoverableAmount": 85000, "accountingDate": "2026-11-30" }`; `accountingDate` is optional.

The reversal is capped at the lowest of:
1. recoverable amount less current carrying amount;
2. the carrying amount that would have existed had no impairment been recognized, less current carrying amount;
3. the remaining recognized impairment balance.

The reversal debits accumulated impairment and credits impairment expense. The event is append-only; future depreciation, disposal, and reconciliation use net impairment. Returns `200 OK` with the journal-entry reference.

### Dispose

`POST /api/financial-books/{financialBookId}/fixed-assets/{fixedAssetId}/disposal`

Body: `{ "proceedsAmount": 25000, "proceedsAccountId": "...", "accountingDate": "2026-11-30" }`; proceeds account and accounting date are optional when proceeds are zero. The workflow clears cost and contra-asset balances and recognizes gain/loss. Returns `200 OK` with the journal-entry reference.

## Reconciliation

`GET /api/financial-books/{financialBookId}/fixed-assets/reconciliation?asOfDate=2026-11-30`

Returns an as-of register and control-account reconciliation, including gross cost, accumulated depreciation, accumulated impairment, carrying amount, ledger balances, and differences. Differences are reported rather than automatically adjusted.

## Error handling

- `400`: invalid request, invalid accounting state, or domain validation failure.
- `401`: missing or invalid authentication.
- `403`: missing endpoint permission (where authorization policy exposes it).
- `404`: resource missing or financial book access intentionally hidden.
- `409`: persistence concurrency conflict or duplicate/conflicting posting.

A successful posting response contains the journal-entry id so clients can navigate to the authoritative accounting record.
