using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArtaFin.Infrastructure.Persistence.Configurations;

public sealed class FinancialPeriodEventConfiguration : IEntityTypeConfiguration<FinancialPeriodEvent>
{
    public void Configure(EntityTypeBuilder<FinancialPeriodEvent> builder)
    {
        builder.ToTable("FinancialPeriodEvents", table =>
            table.HasCheckConstraint("CK_FinancialPeriodEvents_Type_Valid", "[EventType] IN (1, 2)"));
        builder.HasKey(item => item.Id);
        builder.Property(item => item.FinancialBookId).IsRequired();
        builder.Property(item => item.FinancialPeriodId).IsRequired();
        builder.Property(item => item.EventType).HasConversion<byte>().HasColumnType("tinyint").IsRequired();
        builder.Property(item => item.PerformedByUserId).IsRequired();
        builder.Property(item => item.OccurredAt).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(item => item.Reason).HasMaxLength(500);
        builder.HasIndex(item => new { item.FinancialBookId, item.FinancialPeriodId })
            .HasDatabaseName("IX_FinancialPeriodEvents_Book_Period");
        builder.HasIndex(item => new { item.FinancialPeriodId, item.OccurredAt })
            .HasDatabaseName("IX_FinancialPeriodEvents_Period_OccurredAt");
        builder.HasOne<FinancialPeriod>().WithMany().HasForeignKey(item => new { item.FinancialBookId, item.FinancialPeriodId })
            .HasPrincipalKey(period => new { period.FinancialBookId, period.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
