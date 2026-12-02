using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArtaFin.Infrastructure.Persistence.Configurations;

public sealed class FixedAssetConfiguration : IEntityTypeConfiguration<FixedAsset>
{
    public void Configure(EntityTypeBuilder<FixedAsset> builder)
    {
        builder.ToTable("FixedAssets", table =>
        {
            table.HasCheckConstraint("CK_FixedAssets_Dates_Valid", "[InServiceDate] >= [AcquisitionDate]");
            table.HasCheckConstraint("CK_FixedAssets_Cost_Positive", "[AcquisitionCost] > 0");
            table.HasCheckConstraint("CK_FixedAssets_ResidualValue_Valid", "[ResidualValue] >= 0 AND [ResidualValue] <= [AcquisitionCost]");
            table.HasCheckConstraint("CK_FixedAssets_UsefulLifeMonths_Valid", "[UsefulLifeMonths] BETWEEN 1 AND 12000");
            table.HasCheckConstraint("CK_FixedAssets_Status_Valid", "[Status] IN (1, 2, 3, 4)");
            table.HasCheckConstraint("CK_FixedAssets_Accounts_Distinct",
                "[CostAccountId] <> [AccumulatedDepreciationAccountId] AND [CostAccountId] <> [DepreciationExpenseAccountId] AND [AccumulatedDepreciationAccountId] <> [DepreciationExpenseAccountId] AND ([AccumulatedImpairmentAccountId] IS NULL OR ([AccumulatedImpairmentAccountId] <> [CostAccountId] AND [AccumulatedImpairmentAccountId] <> [AccumulatedDepreciationAccountId] AND [AccumulatedImpairmentAccountId] <> [DepreciationExpenseAccountId])) AND ([ImpairmentExpenseAccountId] IS NULL OR ([ImpairmentExpenseAccountId] <> [CostAccountId] AND [ImpairmentExpenseAccountId] <> [AccumulatedDepreciationAccountId] AND [ImpairmentExpenseAccountId] <> [DepreciationExpenseAccountId] AND [ImpairmentExpenseAccountId] <> [AccumulatedImpairmentAccountId])) AND ([DisposalGainLossAccountId] IS NULL OR ([DisposalGainLossAccountId] <> [CostAccountId] AND [DisposalGainLossAccountId] <> [AccumulatedDepreciationAccountId] AND [DisposalGainLossAccountId] <> [DepreciationExpenseAccountId] AND [DisposalGainLossAccountId] <> [AccumulatedImpairmentAccountId] AND [DisposalGainLossAccountId] <> [ImpairmentExpenseAccountId]))");
        });

        builder.HasKey(asset => asset.Id);
        builder.HasAlternateKey(asset => new { asset.FinancialBookId, asset.Id })
            .HasName("AK_FixedAssets_FinancialBookId_Id");
        builder.Property(asset => asset.FinancialBookId).IsRequired();
        builder.Property(asset => asset.AssetNumber).HasMaxLength(FixedAsset.MaxAssetNumberLength).IsRequired();
        builder.Property(asset => asset.Name).HasMaxLength(FixedAsset.MaxNameLength).IsRequired();
        builder.Property(asset => asset.Description).HasMaxLength(FixedAsset.MaxDescriptionLength);
        builder.Property(asset => asset.Location).HasMaxLength(FixedAsset.MaxMetadataLength);
        builder.Property(asset => asset.Custodian).HasMaxLength(FixedAsset.MaxMetadataLength);
        builder.Property(asset => asset.AssetClass).HasMaxLength(FixedAsset.MaxNameLength).IsRequired();
        builder.Property(asset => asset.AcquisitionDate).HasColumnType("date").IsRequired();
        builder.Property(asset => asset.InServiceDate).HasColumnType("date").IsRequired();
        builder.Property(asset => asset.AcquisitionCost).HasPrecision(18, 2).IsRequired();
        builder.Property(asset => asset.ResidualValue).HasPrecision(18, 2).IsRequired();
        builder.Property(asset => asset.UsefulLifeMonths).IsRequired();
        builder.Property(asset => asset.Currency).HasColumnType("char(3)").HasMaxLength(3)
            .IsUnicode(false).IsFixedLength().IsRequired();
        builder.Property(asset => asset.Status).HasConversion<byte>().HasColumnType("tinyint").IsRequired();
        builder.Property(asset => asset.CreatedAt).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(asset => asset.CapitalizedAt).HasColumnType("datetimeoffset(7)");

        builder.HasOne<FinancialBook>().WithMany()
            .HasForeignKey(asset => asset.FinancialBookId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Account>().WithMany()
            .HasForeignKey(asset => new { asset.FinancialBookId, asset.CostAccountId })
            .HasPrincipalKey(account => new { account.FinancialBookId, account.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Account>().WithMany()
            .HasForeignKey(asset => new { asset.FinancialBookId, asset.AccumulatedDepreciationAccountId })
            .HasPrincipalKey(account => new { account.FinancialBookId, account.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Account>().WithMany()
            .HasForeignKey(asset => new { asset.FinancialBookId, asset.DepreciationExpenseAccountId })
            .HasPrincipalKey(account => new { account.FinancialBookId, account.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Account>().WithMany()
            .HasForeignKey(asset => new { asset.FinancialBookId, asset.AccumulatedImpairmentAccountId })
            .HasPrincipalKey(account => new { account.FinancialBookId, account.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Account>().WithMany()
            .HasForeignKey(asset => new { asset.FinancialBookId, asset.ImpairmentExpenseAccountId })
            .HasPrincipalKey(account => new { account.FinancialBookId, account.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Account>().WithMany()
            .HasForeignKey(asset => new { asset.FinancialBookId, asset.DisposalGainLossAccountId })
            .HasPrincipalKey(account => new { account.FinancialBookId, account.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JournalEntry>().WithMany()
            .HasForeignKey(asset => new { asset.FinancialBookId, asset.CapitalizationJournalEntryId })
            .HasPrincipalKey(entry => new { entry.FinancialBookId, entry.Id }).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(asset => new { asset.FinancialBookId, asset.AssetNumber })
            .IsUnique().HasDatabaseName("UX_FixedAssets_Book_AssetNumber");
        builder.HasIndex(asset => new { asset.FinancialBookId, asset.Status, asset.InServiceDate })
            .HasDatabaseName("IX_FixedAssets_Book_Status_InServiceDate");
    }
}
