# ArtaFin Maintenance

This executable hosts operational maintenance commands separately from the public API.

## Configuration

The tool uses the same `ConnectionStrings:ArtaFin` configuration key as the API.
For local development it reads the shared user-secrets store; in deployed environments,
provide the connection string through the normal .NET configuration providers, preferably
an environment variable named `ConnectionStrings__ArtaFin`.

## Chart of accounts

Always inspect the proposed changes before applying them:

```bash
dotnet run --project src/ArtaFin.Maintenance -- chart-of-accounts plan --all
```

Apply to all financial books:

```bash
dotnet run --project src/ArtaFin.Maintenance -- chart-of-accounts apply --all
```

Or target one financial book:

```bash
dotnet run --project src/ArtaFin.Maintenance -- chart-of-accounts plan --book-id <GUID>
dotnet run --project src/ArtaFin.Maintenance -- chart-of-accounts apply --book-id <GUID>
```

The plan command is read-only. The apply command creates missing standard accounts and
does not update or delete existing accounts.

## Standard chart catalog version

The built-in general-purpose chart catalog exposes an ArtaFin-owned version identifier.
The `plan` output displays this identifier so an operator can see which catalog definition
was used for the comparison. Increment `StandardChartCatalogMetadata.Version` whenever
an account template or its accounting classification changes. This identifier is an
application catalog version; it does not imply certification against a statutory or
professional chart of accounts.

## Standard chart hierarchy metadata

The application catalog model supports the conventional four levels:

- `Group` (گروه)
- `Control` (کل)
- `Subsidiary` (معین)
- `Detail` (تفصیلی)

Each catalog definition can identify its `ParentCode` and `Level`. The five root groups
(`1` through `5`) are virtual catalog nodes: they participate in hierarchy validation,
but are deliberately excluded from account seeding and are not created as posting accounts.

When a parent is specified, validation requires that the parent exists uniquely,
both levels are declared, the parent is above the child, and both accounts have
the same accounting type. Strictly increasing levels also prevent hierarchy cycles.

The catalog's explicit `ParentCode` is used when a standard account is newly created:
if the declared parent is a real account already present in the same financial book,
the new account receives that persisted parent link. The five virtual group nodes are
not created as ledger accounts, so accounts whose parent is one of those groups remain
hierarchy roots in the persisted ledger tree.

Maintenance never rewrites or backfills parent links on existing accounts. Relationships
that have not been explicitly assigned in the catalog remain unassigned; account-code
prefixes are never used to infer a parent. The `Level` value remains catalog metadata
and does not by itself impose posting restrictions.

## Console output

The maintenance CLI writes UTF-8 output so Persian account names can be displayed
correctly in terminals configured for UTF-8. If names still appear garbled, configure
the terminal itself to use UTF-8.

Routine EF Core SQL command logs are suppressed by this executable; warnings and
errors remain available. This logging filter is scoped to the Maintenance host and
does not change API logging.

## Standard chart parent correction plan

Inspect existing account parent links against the catalog's explicit `ParentCode` metadata:

```bash
dotnet run --project src/ArtaFin.Maintenance -- account-hierarchy plan-parent-corrections --all
```

Or inspect one financial book:

```bash
dotnet run --project src/ArtaFin.Maintenance -- account-hierarchy plan-parent-corrections --book-id <GUID>
```

This command is strictly read-only. It reports only when both the existing account and
its explicitly declared parent are persisted in the same financial book and their current
parent link differs. It never infers relationships from account-code prefixes, never
creates missing accounts, and never changes accounts or hierarchy audit history.
Catalog entries without an explicit `ParentCode` are intentionally excluded; their
parentage remains an accounting decision requiring separate approval.

Exit code `0` means no suggestions were found, `3` means suggestions were reported,
and `2` means invalid command arguments or target selection.

## Account hierarchy audit

Run a read-only integrity audit across all financial books:

```bash
dotnet run --project src/ArtaFin.Maintenance -- account-hierarchy audit --all
```

Or audit one financial book:

```bash
dotnet run --project src/ArtaFin.Maintenance -- account-hierarchy audit --book-id <GUID>
```

The audit reports missing parent references, self-parent references, parent/child
account-type mismatches, and cycles. A parent reference that points outside the
selected financial book is reported as a missing parent in that book. The command
never inserts, updates, or deletes accounts. Exit code `0` means no issues were
found, `3` means integrity issues were reported, and `2` means invalid command
arguments or target selection.
