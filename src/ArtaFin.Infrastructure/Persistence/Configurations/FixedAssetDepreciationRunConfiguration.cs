using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArtaFin.Infrastructure.Persistence.Configurations;

public sealed class FixedAssetDepreciationRunConfiguration
    : IEntityTypeConfiguration<FixedAssetDepreciationRun>
{
    public void Configure(EntityTypeBuilder<FixedAssetDepreciationRun> builder)
    {
        builder.ToTable("FixedAssetDepreciationRuns", table =>
        {
            table.HasCheckConstraint("CK_FixedAssetDepreciationRuns_Amount_Positive", "[Amount] > 0");
            table.HasCheckConstraint("CK_FixedAssetDepreciationRuns_PolicyVersion_Positive", "[PolicyVersion] > 0");
        });

        builder.HasKey(run => run.Id);
        builder.Property(run => run.FinancialBookId).IsRequired();
        builder.Property(run => run.FixedAssetId).IsRequired();
        builder.Property(run => run.PeriodStart).HasColumnType("date").IsRequired();
        builder.Property(run => run.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(run => run.Currency).HasColumnType("char(3)").HasMaxLength(3)
            .IsUnicode(false).IsFixedLength().IsRequired();
        builder.Property(run => run.PolicyId).IsRequired();
        builder.Property(run => run.PolicyVersion).IsRequired();
        builder.Property(run => run.AccountingDate).HasColumnType("date").IsRequired();
        builder.Property(run => run.JournalEntryId).IsRequired();
        builder.Property(run => run.PerformedByUserId).IsRequired();
        builder.Property(run => run.PostedAt).HasColumnType("datetimeoffset(7)").IsRequired();

        builder.HasOne<FixedAsset>().WithMany()
            .HasForeignKey(run => new { run.FinancialBookId, run.FixedAssetId })
            .HasPrincipalKey(asset => new { asset.FinancialBookId, asset.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FixedAssetDepreciationPolicy>().WithMany()
            .HasForeignKey(run => new { run.FinancialBookId, run.PolicyId })
            .HasPrincipalKey(policy => new { policy.FinancialBookId, policy.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JournalEntry>().WithMany()
            .HasForeignKey(run => new { run.FinancialBookId, run.JournalEntryId })
            .HasPrincipalKey(entry => new { entry.FinancialBookId, entry.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(run => new { run.FinancialBookId, run.FixedAssetId, run.PeriodStart })
            .IsUnique().HasDatabaseName("UX_FixedAssetDepreciationRuns_Book_Asset_Period");
        builder.HasIndex(run => new { run.FinancialBookId, run.JournalEntryId })
            .HasDatabaseName("IX_FixedAssetDepreciationRuns_Book_JournalEntry");
        builder.HasIndex(run => new { run.JournalEntryId, run.FixedAssetId })
            .IsUnique().HasDatabaseName("UX_FixedAssetDepreciationRuns_JournalEntry_Asset");
    }
}
