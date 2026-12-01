using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArtaFin.Infrastructure.Persistence.Configurations;

public sealed class FinancialPeriodConfiguration : IEntityTypeConfiguration<FinancialPeriod>
{
    public void Configure(EntityTypeBuilder<FinancialPeriod> builder)
    {
        builder.ToTable("FinancialPeriods", table =>
        {
            table.HasCheckConstraint("CK_FinancialPeriods_DateRange", "[EndDate] >= [StartDate]");
            table.HasCheckConstraint("CK_FinancialPeriods_Status_Valid", "[Status] IN (1, 2)");
        });
        builder.HasKey(period => period.Id);
        builder.HasAlternateKey(period => new { period.FinancialBookId, period.Id });
        builder.Property(period => period.FinancialBookId).IsRequired();
        builder.Property(period => period.Name).HasMaxLength(FinancialPeriod.MaxNameLength).IsRequired();
        builder.Property(period => period.StartDate).HasColumnType("date").IsRequired();
        builder.Property(period => period.EndDate).HasColumnType("date").IsRequired();
        builder.Property(period => period.Status).HasConversion<byte>().HasColumnType("tinyint").IsRequired();
        builder.Property(period => period.CreatedAt).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(period => period.ClosedAt).HasColumnType("datetimeoffset(7)");
        builder.Property(period => period.ReopenedAt).HasColumnType("datetimeoffset(7)");
        builder.Property(period => period.ReopenReason).HasMaxLength(500);
        builder.HasIndex(period => new { period.FinancialBookId, period.StartDate, period.EndDate })
            .HasDatabaseName("IX_FinancialPeriods_Book_DateRange");
        builder.HasOne<FinancialBook>().WithMany().HasForeignKey(period => period.FinancialBookId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
