using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArtaFin.Infrastructure.Persistence.Configurations;

public sealed class BankLoanPaymentScheduleConfiguration : IEntityTypeConfiguration<BankLoanPaymentSchedule>
{
    public void Configure(EntityTypeBuilder<BankLoanPaymentSchedule> builder)
    {
        builder.ToTable("BankLoanPaymentSchedules", table =>
        {
            table.HasCheckConstraint("CK_BankLoanPaymentSchedules_Version_Positive", "[Version] > 0");
            table.HasCheckConstraint("CK_BankLoanPaymentSchedules_Status_Valid", "[Status] IN (1, 2, 3)");
            table.HasCheckConstraint("CK_BankLoanPaymentSchedules_Version_Supersedes",
                "([Version] = 1 AND [SupersedesScheduleId] IS NULL) OR ([Version] > 1 AND [SupersedesScheduleId] IS NOT NULL)");
            table.HasCheckConstraint("CK_BankLoanPaymentSchedules_Finalization_Consistent",
                "([Status] = 1 AND [FinalizedBy] IS NULL AND [FinalizedAt] IS NULL) OR ([Status] IN (2, 3) AND [FinalizedBy] IS NOT NULL AND [FinalizedAt] IS NOT NULL)");
        });

        builder.HasKey(schedule => schedule.Id);
        builder.Property(schedule => schedule.FinancialBookId).IsRequired();
        builder.Property(schedule => schedule.BankLoanContractId).IsRequired();
        builder.Property(schedule => schedule.Version).IsRequired();
        builder.Property(schedule => schedule.SupersedesScheduleId);
        builder.Property(schedule => schedule.Status).HasConversion<byte>().HasColumnType("tinyint").IsRequired();
        builder.Property(schedule => schedule.CreatedBy).IsRequired();
        builder.Property(schedule => schedule.CreatedAt).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(schedule => schedule.FinalizedBy);
        builder.Property(schedule => schedule.FinalizedAt).HasColumnType("datetimeoffset(7)");

        builder.HasOne<FinancialBook>().WithMany()
            .HasForeignKey(schedule => schedule.FinancialBookId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<BankLoanContract>().WithMany()
            .HasForeignKey(schedule => new { schedule.FinancialBookId, schedule.BankLoanContractId })
            .HasPrincipalKey(contract => new { contract.FinancialBookId, contract.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<BankLoanPaymentSchedule>().WithMany()
            .HasForeignKey(schedule => schedule.SupersedesScheduleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(schedule => schedule.Installments)
            .WithOne().HasForeignKey(installment => installment.ScheduleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(schedule => schedule.Installments)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(schedule => new { schedule.BankLoanContractId, schedule.Version })
            .IsUnique().HasDatabaseName("UX_BankLoanPaymentSchedules_Contract_Version");
        builder.HasIndex(schedule => new { schedule.FinancialBookId, schedule.BankLoanContractId, schedule.Status })
            .HasDatabaseName("IX_BankLoanPaymentSchedules_Book_Contract_Status");
    }
}

public sealed class BankLoanPaymentScheduleLineConfiguration : IEntityTypeConfiguration<BankLoanPaymentScheduleLine>
{
    public void Configure(EntityTypeBuilder<BankLoanPaymentScheduleLine> builder)
    {
        builder.ToTable("BankLoanPaymentScheduleLines", table =>
        {
            table.HasCheckConstraint("CK_BankLoanPaymentScheduleLines_Installment_Positive", "[InstallmentNumber] > 0");
            table.HasCheckConstraint("CK_BankLoanPaymentScheduleLines_Amounts_NonNegative",
                "[OpeningPrincipalAmount] >= 0 AND [TotalPaymentAmount] >= 0 AND [PrincipalComponentAmount] >= 0 AND [InterestComponentAmount] >= 0 AND [ClosingPrincipalAmount] >= 0");
            table.HasCheckConstraint("CK_BankLoanPaymentScheduleLines_Payment_Reconciles",
                "[TotalPaymentAmount] = [PrincipalComponentAmount] + [InterestComponentAmount]");
        });

        builder.HasKey(installment => installment.Id);
        builder.Property(installment => installment.ScheduleId).IsRequired();
        builder.Property(installment => installment.InstallmentNumber).IsRequired();
        builder.Property(installment => installment.DueDate).HasColumnType("date").IsRequired();
        builder.Property(installment => installment.OpeningPrincipalAmount).HasPrecision(19, 4).IsRequired();
        builder.Property(installment => installment.TotalPaymentAmount).HasPrecision(19, 4).IsRequired();
        builder.Property(installment => installment.PrincipalComponentAmount).HasPrecision(19, 4).IsRequired();
        builder.Property(installment => installment.InterestComponentAmount).HasPrecision(19, 4).IsRequired();
        builder.Property(installment => installment.ClosingPrincipalAmount).HasPrecision(19, 4).IsRequired();

        builder.HasIndex(installment => new { installment.ScheduleId, installment.InstallmentNumber })
            .IsUnique().HasDatabaseName("UX_BankLoanPaymentScheduleLines_Schedule_Installment");
        builder.HasIndex(installment => new { installment.ScheduleId, installment.DueDate })
            .IsUnique().HasDatabaseName("UX_BankLoanPaymentScheduleLines_Schedule_DueDate");
    }
}
