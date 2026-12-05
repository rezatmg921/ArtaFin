namespace ArtaFin.Application.Features.JournalEntries.ReverseJournalEntry;

public sealed class JournalEntryLinkedToFixedAssetException()
    : InvalidOperationException(
        "Journal entries linked to fixed-asset lifecycle events cannot be reversed directly. Use a fixed-asset correction workflow.");
