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
