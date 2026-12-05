using ArtaFin.Domain.Finance;
using ArtaFin.Domain.Obligations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArtaFin.Infrastructure.Persistence.Configurations;

public sealed class BankLoanContractConfiguration : IEntityTypeConfiguration<BankLoanContract>
{
    public void Configure(EntityTypeBuilder<BankLoanContract> builder)
    {
        builder.ToTable("BankLoanContracts", table =>
        {
            table.HasCheckConstraint("CK_BankLoanContracts_Principal_Positive", "[PrincipalAmount] > 0");
            table.HasCheckConstraint("CK_BankLoanContracts_AnnualRate_Valid", "[NominalAnnualRate] BETWEEN 0 AND 999999999.9999999999");
            table.HasCheckConstraint("CK_BankLoanContracts_InstallmentCount_Valid", "[InstallmentCount] BETWEEN 1 AND 1200");
            table.HasCheckConstraint("CK_BankLoanContracts_Dates_Valid", "[FirstInstallmentDate] > [DisbursementDate]");
            table.HasCheckConstraint("CK_BankLoanContracts_Convention_Valid", "[CalculationConvention] IN (1)");
            table.HasCheckConstraint("CK_BankLoanContracts_Status_Valid", "[Status] IN (1, 2, 3)");
        });

        builder.HasKey(contract => contract.Id);
        builder.HasAlternateKey(contract => new { contract.FinancialBookId, contract.Id })
            .HasName("AK_BankLoanContracts_Book_Id");

        builder.Property(contract => contract.FinancialBookId).IsRequired();
        builder.Property(contract => contract.FinancialObligationId).IsRequired();
        builder.Property(contract => contract.ContractNumber)
            .HasMaxLength(BankLoanContract.MaxContractNumberLength).IsRequired();
        builder.Property(contract => contract.DisbursementDate).HasColumnType("date").IsRequired();
        builder.Ignore(contract => contract.Principal);
        builder.Property(contract => contract.PrincipalAmount).HasPrecision(19, 4).IsRequired();
        builder.Property(contract => contract.PrincipalCurrency).HasColumnName("Currency")
            .HasColumnType("char(3)").HasMaxLength(3).IsUnicode(false).IsFixedLength().IsRequired();
        builder.Property(contract => contract.NominalAnnualRate).HasPrecision(19, 10).IsRequired();
        builder.Property(contract => contract.CalculationConvention).HasConversion<byte>()
            .HasColumnType("tinyint").IsRequired();
        builder.Property(contract => contract.FirstInstallmentDate).HasColumnType("date").IsRequired();
        builder.Property(contract => contract.InstallmentCount).IsRequired();
        builder.Property(contract => contract.Status).HasConversion<byte>().HasColumnType("tinyint").IsRequired();
        builder.Property(contract => contract.CreatedAt).HasColumnType("datetimeoffset(7)").IsRequired();

        builder.HasOne<FinancialBook>().WithMany()
            .HasForeignKey(contract => contract.FinancialBookId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<FinancialObligation>().WithMany()
            .HasForeignKey(contract => new { contract.FinancialBookId, contract.FinancialObligationId })
            .HasPrincipalKey(obligation => new { obligation.FinancialBookId, obligation.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(contract => new { contract.FinancialBookId, contract.ContractNumber })
            .IsUnique().HasDatabaseName("UX_BankLoanContracts_Book_ContractNumber");
        builder.HasIndex(contract => new { contract.FinancialBookId, contract.Status, contract.DisbursementDate })
            .HasDatabaseName("IX_BankLoanContracts_Book_Status_DisbursementDate");
        builder.HasIndex(contract => new { contract.FinancialBookId, contract.FinancialObligationId })
            .IsUnique().HasDatabaseName("UX_BankLoanContracts_Book_Obligation");
    }
}
