# Standard Chart of Accounts Hierarchy Proposal

**Status:** Initial catalog metadata implemented; flagged mappings remain unresolved  
**Catalog:** `artafin-general-2026.2`  
**Scope:** Catalog hierarchy metadata only. No persisted ledger-account hierarchy or database rows are changed.

## 1. Design principles

1. A parent-child relationship is an explicit accounting classification; it must never be inferred from a code prefix.
2. Every account has one accounting type and must inherit the same type as its parent.
3. The hierarchy levels are `Group`, `Control`, `Subsidiary`, and `Detail`.
4. A parent is a summarization node. Whether it can receive journal postings is a separate policy and is not represented by the current `Account` entity.
5. A child account's normal balance and reporting classifications remain explicit. They are not automatically copied from the parent.
6. The existing general catalog is not represented as certified or fully compliant with a statutory Iranian chart of accounts.

## 2. Proposed top-level groups

The current catalog has no explicit account-type group nodes. The following are proposed new catalog definitions, not existing accounts:

| Code | Name | Type | Level | Parent |
|---|---|---|---|---|
| `1` | دارایی‌ها | Asset | Group | — |
| `2` | بدهی‌ها | Liability | Group | — |
| `3` | حقوق مالکانه | Equity | Group | — |
| `4` | درآمدها | Income | Group | — |
| `5` | هزینه‌ها | Expense | Group | — |

These one-character codes are proposed only to make the missing top level explicit. They require review before adoption; they are not yet part of the catalog.

## 3. Proposed relationships for existing templates

The table below proposes direct parents for existing templates. A dash means the account is proposed as a direct child of the relevant top-level group.

| Code | Account | Proposed level | Proposed parent |
|---|---|---|---|
| 1000 | صندوق | Control | 1 |
| 1001 | بانک | Control | 1 |
| 1002 | تنخواه‌گردان | Control | 1 |
| 1100 | حساب‌های دریافتنی | Control | 1 |
| 1101 | اسناد دریافتنی | Subsidiary | 1100 |
| 1102 | مطالبات از مشتریان | Subsidiary | 1100 |
| 1200 | موجودی مواد و کالا | Control | 1 |
| 1201 | ملزومات اداری | Subsidiary | 1200* |
| 1300 | پیش‌پرداخت‌ها | Control | 1 |
| 1301 | پیش‌پرداخت اجاره | Subsidiary | 1300 |
| 1302 | پیش‌پرداخت بیمه | Subsidiary | 1300 |
| 1500 | دارایی‌های ثابت مشهود | Control | 1 |
| 1501 | تجهیزات اداری | Subsidiary | 1500 |
| 1502 | وسایل نقلیه | Subsidiary | 1500 |
| 1503 | ساختمان | Subsidiary | 1500 |
| 1504 | زمین | Subsidiary | 1500 |
| 1510 | استهلاک انباشته دارایی‌های ثابت مشهود | Subsidiary | 1500 |
| 1600 | دارایی حق استفاده | Control | 1 |
| 1601 | حق استفاده از ساختمان | Subsidiary | 1600 |
| 1602 | حق استفاده از تجهیزات | Subsidiary | 1600 |
| 2000 | حساب‌های پرداختنی | Control | 2 |
| 2001 | اسناد پرداختنی | Subsidiary | 2000 |
| 2002 | بدهی به تأمین‌کنندگان | Subsidiary | 2000 |
| 2100 | حقوق پرداختنی | Control | 2 |
| 2101 | مالیات پرداختنی | Subsidiary | 2100* |
| 2102 | بیمه پرداختنی | Subsidiary | 2100* |
| 2200 | تسهیلات مالی کوتاه‌مدت | Control | 2 |
| 2300 | بدهی‌های بلندمدت | Control | 2 |
| 2301 | بدهی اجاره تأمین مالی | Subsidiary | 2300 |
| 2302 | تسهیلات مالی بلندمدت | Subsidiary | 2300 |
| 3000 | سرمایه | Control | 3 |
| 3001 | سرمایه اولیه | Subsidiary | 3000 |
| 3100 | اندوخته قانونی | Control | 3 |
| 3200 | سود و زیان انباشته | Control | 3 |
| 3300 | سود و زیان دوره | Control | 3 |
| 4000 | درآمد عملیاتی | Control | 4 |
| 4001 | درآمد خدمات | Subsidiary | 4000 |
| 4002 | درآمد فروش کالا | Subsidiary | 4000 |
| 4003 | درآمد اجاره | Subsidiary | 4000 |
| 4100 | درآمدهای غیرعملیاتی | Control | 4 |
| 4101 | درآمد سود سپرده | Subsidiary | 4100 |
| 4102 | سود فروش دارایی | Subsidiary | 4100 |
| 5000 | بهای تمام‌شده خدمات | Control | 5 |
| 5001 | بهای تمام‌شده خدمات ارائه‌شده | Subsidiary | 5000 |
| 5002 | بهای تمام‌شده کالای فروش‌رفته | Subsidiary | 5000* |
| 5100 | هزینه مستقیم پروژه‌ها | Control | 5 |
| 6000 | هزینه‌های اداری و عمومی | Control | 5 |
| 6001 | هزینه ملزومات اداری | Subsidiary | 6000 |
| 6002 | هزینه آب و برق | Subsidiary | 6000 |
| 6003 | هزینه تلفن و اینترنت | Subsidiary | 6000 |
| 6004 | هزینه تعمیر و نگهداری | Subsidiary | 6000 |
| 6100 | هزینه‌های مالی | Control | 5 |
| 6101 | هزینه بهره تأمین مالی | Subsidiary | 6100 |
| 6102 | کارمزد بانکی | Subsidiary | 6100 |
| 6103 | هزینه بهره اجاره | Subsidiary | 6100 |
| 6200 | هزینه حقوق و دستمزد | Control | 5 |
| 6201 | حقوق کارکنان | Subsidiary | 6200 |
| 6202 | بیمه سهم کارفرما | Subsidiary | 6200 |
| 6300 | هزینه استهلاک | Control | 5 |
| 6301 | استهلاک تجهیزات | Subsidiary | 6300 |
| 6302 | استهلاک ساختمان | Subsidiary | 6300 |
| 6400 | هزینه‌های عملیاتی | Control | 5 |
| 6401 | هزینه اجاره | Subsidiary | 6400 |
| 6402 | هزینه حمل‌ونقل | Subsidiary | 6400 |
| 6403 | هزینه تبلیغات | Subsidiary | 6400 |

## 4. Items requiring accounting review

The following proposed links should not be accepted automatically:

- **1201 under 1200:** ملزومات اداری may be operating supplies/prepayments rather than inventory of materials and goods. Confirm whether this is a balance-sheet supplies account or an expense account.
- **2101 and 2102 under 2100:** tax payable and insurance payable are not necessarily children of payroll payable. A separate group such as statutory payables may be more appropriate.
- **5002 under 5000:** cost of goods sold is not necessarily a child of cost of services. Consider a separate control account for cost of goods sold.
- **1510 under 1500:** accumulated depreciation is a contra-asset with a credit normal balance. It may be grouped under tangible fixed assets for presentation, but must remain explicitly classified as an asset with credit normal balance.
- **1000, 1001 and 1002:** these are proposed sibling control accounts under the assets group; the code 1000 must not be assumed to be the parent of 1001 or 1002.
- **5100 and 2200:** these are currently standalone control-level accounts. More detailed child accounts can be introduced later when there is a real business need.

## 5. Detail level and posting policy

No current template is assigned `Detail` in this draft. The catalog does not yet contain enough reviewed detail accounts to justify inventing a fourth level. New detail accounts should be introduced only when their accounting purpose and parent are known.

The hierarchy level alone must not silently determine posting permission. Before enforcing non-posting parents, ArtaFin needs an explicit posting policy (for example, `AllowPostings`) and a migration/backfill strategy for existing accounts. Existing accounts must not unexpectedly become non-postable.

## 6. Implementation status

The first catalog-only implementation now includes the five root groups as virtual hierarchy nodes and assigns reviewed, non-controversial parent relationships to existing templates. Virtual groups are used for validation only and are not seeded as ledger accounts. The catalog version is `artafin-general-2026.2`.

The relationships for 1201, 2101, 2102, 5002, and 1510 remain intentionally unassigned pending accounting review. No persisted parent-child relationship, posting restriction, database migration, or account-row update has been introduced.

## 7. Recommended implementation sequence

1. Review and approve the proposed group nodes and the flagged relationships above.
2. Add approved parent/group definitions and hierarchy metadata to the catalog, then validate all parent links.
3. Add automated tests for the complete approved hierarchy.
4. Separately design persisted parent-child relationships and posting eligibility in the `Account` aggregate and database.
5. Provide a read-only migration/maintenance plan before any existing ledger account is changed.

**No database migration, seed, or apply operation is part of this proposal.**

## 8. Persistence and posting-path review

The current implementation was reviewed before designing a persisted hierarchy. This section records the observed architecture, not a schema change.

### Existing account and journal safeguards

- `Account` is an aggregate root. It stores `FinancialBookId`, code, type, normal balance, balance policy, status, and reporting classifications. It currently has no persisted parent ID, hierarchy level, or posting-eligibility flag.
- `AccountConfiguration` already defines the alternate key `(FinancialBookId, Id)`. This is important because it allows child records to reference an account while proving that both belong to the same financial book.
- `JournalEntryConfiguration` maps journal lines with a composite foreign key `(FinancialBookId, AccountId)` to that account alternate key. The database therefore already prevents a journal line in one book from referencing an account in another book.
- `CreateJournalEntryCommandHandler` loads every requested account by both financial-book ID and account ID, rejects missing or inactive accounts, and then revalidates posting inside a transaction.
- `ArtaFinDbContext.EnsureCanPostAsync` locks account rows in deterministic order, rechecks account status and balance policy, and prevents a posting from worsening a prohibited negative normal-balance amount.
- `ReverseJournalEntryCommandHandler` also goes through the transactional posting checks. Reversal is not a bypass around account posting validation.
- Posted journal entries and their lines are immutable through the DbContext save pipeline.

### Consequences for a future persisted hierarchy

1. A nullable `ParentAccountId` is the preferred first persistence field. Its foreign key should be composite: `(FinancialBookId, ParentAccountId)` references `Accounts(FinancialBookId, Id)`. This reuses the existing alternate key and enforces same-book parentage at the database level.
2. A database check constraint should reject `ParentAccountId = Id`. Longer cycles (A → B → C → A) cannot be prevented by a simple row check; parent changes must use a transactional application operation with cycle detection and suitable serialization.
3. Parent and child must belong to the same financial book and have compatible account types. The composite foreign key enforces the first condition; the application/domain operation must enforce the second.
4. Parent changes must not rewrite account codes, normal balances, or reporting classifications. Those remain explicit properties.
5. A foreign key with restrictive delete behavior should prevent deleting a parent while children exist. Existing journal-line references must remain protected as they are today.
6. Hierarchy level and posting eligibility must remain separate concepts. Do not infer that a Group or Control account is non-postable merely from its level. If posting eligibility is introduced, its default and legacy backfill behavior need explicit review.
7. Existing account rows must not be assigned parents by code-prefix heuristics. Only reviewed catalog mappings may be proposed for backfill; unresolved accounts remain without a parent until an accounting decision is made.
8. Parent assignment, parent changes, and any future posting-eligibility change must be designed so they cannot race with journal posting. The existing posting transaction locks the account rows being posted; hierarchy mutation needs a compatible concurrency/locking policy.

### Safe implementation boundary

The next implementation should be split into separate, reviewable steps:

1. Agree on the exact persisted model and parent-change invariants.
2. Add domain behavior and application use cases with unit tests, without changing existing account rows.
3. Add EF mapping and a nullable-column migration with the composite self-reference. Do not backfill uncertain relationships in that migration.
4. Add a read-only maintenance report that identifies candidate parent mappings, missing parents, type mismatches, and cycles.
5. Only after reviewing that report, prepare a separate explicit backfill plan. No production `apply` operation is implied by this design.
