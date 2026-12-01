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

## Console output

The maintenance CLI writes UTF-8 output so Persian account names can be displayed
correctly in terminals configured for UTF-8. If names still appear garbled, configure
the terminal itself to use UTF-8.

Routine EF Core SQL command logs are suppressed by this executable; warnings and
errors remain available. This logging filter is scoped to the Maintenance host and
does not change API logging.
