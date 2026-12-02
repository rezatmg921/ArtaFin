# ADR-0010: Fixed-Asset Register and Depreciation

- Status: Accepted
- Date: 2026-12-01
- Decision owners: ArtaFin maintainers

## Context

ArtaFin derives account balances and financial statements from immutable posted journal entries. Fixed assets add operational facts (identity, location, custodian, in-service date, useful life, residual value) and lifecycle events (capitalization, depreciation, impairment, revaluation, and disposal).

The asset register must not become a competing general ledger. Carrying amounts must reconcile to posted journal entries, and all accounting effects must remain visible in the journal.

## Decision

### 1. Separate asset facts from accounting balances

Introduce a `FixedAsset` aggregate scoped to one `FinancialBook`. It stores descriptive and depreciation-policy facts, not a mutable carrying amount or accumulated-depreciation balance.

The aggregate should include:
- asset number and name, unique within a financial book;
- asset class and optional description/location/custodian metadata;
- acquisition and in-service dates;
- cost, residual value, and useful life in months;
- linked cost, accumulated-depreciation, depreciation-expense, and (when needed) disposal gain/loss accounts;
- lifecycle status (Draft, Active, FullyDepreciated, Disposed).

Account links must be validated against the same financial book and appropriate account types. Asset cost and depreciation amounts use the financial book's base currency in the first release. Foreign-currency fixed assets are deferred until IAS 21 transaction and translation policies are implemented.

### 2. Journal entries remain the accounting source of truth

Capitalization, subsequent capital expenditure, depreciation, impairment, revaluation, and disposal must create balanced journal entries through the existing posting boundary. The asset module stores immutable references from lifecycle events to journal entries (and relevant lines), but must not post directly to account balances.

A fixed-asset event and its journal entry must commit atomically. Posted entries remain immutable; corrections use the existing reversal/adjustment workflows. A journal entry linked to a fixed-asset event must not be independently reversed if doing so would leave the asset lifecycle inconsistent; provide a dedicated correction workflow.

### 3. Depreciation is explicit, reproducible, and idempotent

The first release supports straight-line depreciation only:
- depreciable base = capitalized cost less residual value;
- useful life is a positive whole number of months;
- the schedule is derived from the approved in-service date and useful life;
- each depreciation period produces at most one posted run per asset;
- each run records the calculation inputs, period, amount, rounding result, and resulting journal-entry reference.

Do not silently infer a depreciation convention. The book must select an explicit start convention (in-service month or following month) and rounding policy before depreciation can be posted. The selected policy is versioned/effective-dated so later policy changes do not rewrite posted runs.

Declining-balance methods, component accounting, units-of-production, tax depreciation, and automatic catch-up postings are outside the first release.

### 4. Respect financial-period controls

Every capitalization, depreciation, impairment, revaluation, disposal, and correction posting must:
1. run inside the existing unit-of-work transaction;
2. acquire the shared financial-book period lock;
3. validate the accounting date with `EnsureAccountingDateIsOpenAsync`;
4. create the journal entry and immutable asset event/run in the same transaction.

This ensures period close and asset posting serialize on the same book-level lock.

### 5. Impairment is posted and allocated prospectively

Impairment uses dedicated, optional account mappings on each fixed asset: a debit-normal Expense account for impairment losses and a credit-normal contra-asset account for accumulated impairment. Both mappings must be configured together before an impairment can be posted. They must be distinct from the cost, depreciation, and each other. The schema keeps these mappings nullable for existing assets; assets without them remain usable for depreciation and disposal, but cannot receive a new impairment posting until configured. Existing capitalized assets with no impairment history can be configured through `PUT /api/financial-books/{financialBookId}/fixed-assets/{fixedAssetId}/impairment-accounts`. The configuration is serialized with posting under the financial-book period lock. Once impairment has been posted, changing the mappings is blocked because it requires an explicit reclassification journal. Legacy assets whose historical impairment was posted to the combined depreciation contra account continue to dispose and reconcile through that combined account.

For an impairment assessment:
- carrying amount = acquisition cost less posted depreciation and net impairment (recognized losses less posted reversals);
- impairment loss = carrying amount less recoverable amount;
- recoverable amount must be at least residual value and below carrying amount;
- the impairment event and balanced journal entry commit atomically under the financial-book period lock;
- one impairment event per asset per accounting date is idempotent;
- future depreciation is recalculated prospectively over the remaining scheduled periods; previously posted runs remain unchanged;
- disposal clears accumulated depreciation and accumulated impairment through their respective contra-asset accounts; reconciliation reports both balances separately. Historical impairment postings created before this mapping change remain reconciled through the legacy combined account when no dedicated impairment account is configured.

Impairment reversal is supported as a separate, append-only workflow at
`POST /api/financial-books/{financialBookId}/fixed-assets/{fixedAssetId}/impairment-reversal`.
The reversal debits the accumulated-impairment contra-asset account and credits the impairment-expense account. The amount is limited to the lowest of (a) the recoverable-amount headroom over current carrying amount, (b) the carrying amount that would have existed had no impairment been recognized less current carrying amount, and (c) the remaining recognized impairment balance. The no-impairment carrying amount is reconstructed from the asset's original straight-line schedule and policy version; depreciation runs and impairment/reversal events are evaluated as of the reversal accounting date. Subsequent depreciation uses net impairment (impairment losses less reversals) prospectively. Disposal and reconciliation also use that net balance. Revaluation remains a separate workflow.

### 6. Preserve audit history

Lifecycle events and depreciation runs are append-only. Do not update or delete posted event facts. A correction is represented by a new compensating event and journal entry linked to the original event. Draft asset metadata may be edited under optimistic concurrency before capitalization.

### 7. Reconciliation is a required read capability

Provide an as-of asset register projection showing:
- gross cost;
- accumulated depreciation;
- accumulated impairment/revaluation adjustments where supported;
- carrying amount;
- linked general-ledger control-account balances;
- unexplained reconciliation differences.

A difference must be visible and traceable; it must never be silently plugged.

## Consequences

- The general ledger remains authoritative for financial statements.
- Asset lifecycle metadata is auditable without duplicating ledger balances.
- Depreciation runs are reproducible and safe to retry.
- Asset postings participate in the same closed-period and concurrency guarantees as all other accounting writes.
- The initial implementation is deliberately narrower than a complete IAS 16 implementation; unsupported accounting treatments must be reported as unavailable rather than approximated.

## Implementation sequence

1. Add domain aggregates and invariants for fixed assets and immutable lifecycle events.
2. Add EF Core mappings, constraints, indexes, and migration with no destructive changes.
3. Add book-scoped asset create/list/detail/update-draft APIs and account-type validation.
4. Add capitalization workflow that links a balanced journal entry to the asset atomically.
5. Add explicit, versioned depreciation policy and deterministic straight-line schedule calculation.
6. Add idempotent depreciation posting with financial-period locking and append-only run records.
7. Add disposal and reconciliation projections.
8. Add unit, API, and SQL Server integration tests for tenant isolation, duplicate asset numbers, rounding, idempotency, closed periods, and close-vs-post concurrency.
