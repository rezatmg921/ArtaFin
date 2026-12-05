using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArtaFin.Infrastructure.Persistence.Configurations;

public sealed class FixedAssetDepreciationPolicyConfiguration
    : IEntityTypeConfiguration<FixedAssetDepreciationPolicy>
{
    public void Configure(EntityTypeBuilder<FixedAssetDepreciationPolicy> builder)
    {
        builder.ToTable("FixedAssetDepreciationPolicies", table =>
        {
            table.HasCheckConstraint("CK_FixedAssetDepreciationPolicies_Version_Positive", "[Version] > 0");
            table.HasCheckConstraint("CK_FixedAssetDepreciationPolicies_StartConvention_Valid", "[StartConvention] IN (1, 2)");
            table.HasCheckConstraint("CK_FixedAssetDepreciationPolicies_Rounding_Valid", "[Rounding] BETWEEN 0 AND 4");
        });

        builder.HasKey(policy => policy.Id);
        builder.HasAlternateKey(policy => new { policy.FinancialBookId, policy.Id })
            .HasName("AK_FixedAssetDepreciationPolicies_Book_Id");
        builder.Property(policy => policy.FinancialBookId).IsRequired();
        builder.Property(policy => policy.Version).IsRequired();
        builder.Property(policy => policy.EffectiveFrom).HasColumnType("date").IsRequired();
        builder.Property(policy => policy.StartConvention).HasConversion<byte>().HasColumnType("tinyint").IsRequired();
        builder.Property(policy => policy.Rounding).HasConversion<int>().HasColumnType("int").IsRequired();

        builder.HasOne<FinancialBook>().WithMany()
            .HasForeignKey(policy => policy.FinancialBookId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(policy => new { policy.FinancialBookId, policy.Version })
            .IsUnique().HasDatabaseName("UX_FixedAssetDepreciationPolicies_Book_Version");
        builder.HasIndex(policy => new { policy.FinancialBookId, policy.EffectiveFrom, policy.Version })
            .HasDatabaseName("IX_FixedAssetDepreciationPolicies_Book_EffectiveFrom");
    }
}
