using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArtaFin.Infrastructure.Persistence.Configurations;

public sealed class FixedAssetEventConfiguration : IEntityTypeConfiguration<FixedAssetEvent>
{
    public void Configure(EntityTypeBuilder<FixedAssetEvent> builder)
    {
        builder.ToTable("FixedAssetEvents", table =>
        {
            table.HasCheckConstraint("CK_FixedAssetEvents_Type_Valid", "[EventType] IN (1, 2, 3, 4, 5, 6, 7)");
            table.HasCheckConstraint("CK_FixedAssetEvents_Amount_Positive", "[Amount] > 0");
        });
        builder.HasKey(item => item.Id);
        builder.Property(item => item.FinancialBookId).IsRequired();
        builder.Property(item => item.FixedAssetId).IsRequired();
        builder.Property(item => item.EventType).HasConversion<byte>().HasColumnType("tinyint").IsRequired();
        builder.Property(item => item.AccountingDate).HasColumnType("date").IsRequired();
        builder.Property(item => item.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(item => item.Currency).HasColumnType("char(3)").HasMaxLength(3)
            .IsUnicode(false).IsFixedLength().IsRequired();
        builder.Property(item => item.JournalEntryId).IsRequired();
        builder.Property(item => item.PerformedByUserId).IsRequired();
        builder.Property(item => item.OccurredAt).HasColumnType("datetimeoffset(7)").IsRequired();

        builder.HasOne<FixedAsset>().WithMany()
            .HasForeignKey(item => new { item.FinancialBookId, item.FixedAssetId })
            .HasPrincipalKey(asset => new { asset.FinancialBookId, asset.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JournalEntry>().WithMany()
            .HasForeignKey(item => new { item.FinancialBookId, item.JournalEntryId })
            .HasPrincipalKey(entry => new { entry.FinancialBookId, entry.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FixedAssetEvent>().WithMany()
            .HasForeignKey(item => item.CorrectsEventId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(item => new { item.FinancialBookId, item.FixedAssetId, item.AccountingDate })
            .HasDatabaseName("IX_FixedAssetEvents_Book_Asset_AccountingDate");
        builder.HasIndex(item => new { item.JournalEntryId, item.FixedAssetId })
            .IsUnique().HasDatabaseName("UX_FixedAssetEvents_JournalEntry_Asset");
        builder.HasIndex(item => new { item.FinancialBookId, item.FixedAssetId })
            .IsUnique().HasFilter("[EventType] = 5")
            .HasDatabaseName("UX_FixedAssetEvents_Book_Asset_Disposal");
        builder.HasIndex(item => item.CorrectsEventId)
            .HasDatabaseName("IX_FixedAssetEvents_CorrectsEventId");
    }
}
