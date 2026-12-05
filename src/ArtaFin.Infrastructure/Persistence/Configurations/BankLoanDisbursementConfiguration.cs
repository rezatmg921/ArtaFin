using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArtaFin.Infrastructure.Persistence.Configurations;

public sealed class BankLoanDisbursementConfiguration : IEntityTypeConfiguration<BankLoanDisbursement>
{
    public void Configure(EntityTypeBuilder<BankLoanDisbursement> builder)
    {
        builder.ToTable("BankLoanDisbursements", table =>
        {
            table.HasCheckConstraint("CK_BankLoanDisbursements_Amount_Positive", "[Amount] > 0");
            table.HasCheckConstraint("CK_BankLoanDisbursements_Idempotency_Valid",
                "LEN([IdempotencyKey]) BETWEEN 1 AND 128 AND LEN([RequestHash]) = 64");
        });
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.FinancialBookId, x.Id }).HasName("AK_BankLoanDisbursements_Book_Id");
        builder.Property(x => x.Amount).HasPrecision(19, 4).IsRequired();
        builder.Property(x => x.Currency).HasColumnType("char(3)").HasMaxLength(3).IsUnicode(false).IsFixedLength().IsRequired();
        builder.Property(x => x.DisbursementDate).HasColumnType("date").IsRequired();
        builder.Property(x => x.Description).HasMaxLength(BankLoanDisbursement.MaxDescriptionLength).IsRequired();
        builder.Property(x => x.Reference).HasMaxLength(BankLoanDisbursement.MaxReferenceLength);
        builder.Property(x => x.CreatedAt).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
        builder.Property(x => x.RequestHash).HasColumnType("char(64)").HasMaxLength(64).IsUnicode(false).IsFixedLength().IsRequired();
        builder.HasOne<FinancialBook>().WithMany().HasForeignKey(x => x.FinancialBookId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankLoanContract>().WithMany()
            .HasForeignKey(x => new { x.FinancialBookId, x.BankLoanContractId })
            .HasPrincipalKey(x => new { x.FinancialBookId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Account>().WithMany()
            .HasForeignKey(x => new { x.FinancialBookId, x.CashAccountId })
            .HasPrincipalKey(x => new { x.FinancialBookId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JournalEntry>().WithMany()
            .HasForeignKey(x => new { x.FinancialBookId, x.JournalEntryId })
            .HasPrincipalKey(x => new { x.FinancialBookId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.FinancialBookId, x.CreatedBy, x.IdempotencyKey })
            .IsUnique().HasDatabaseName("UX_BankLoanDisbursements_Idempotency");
        builder.HasIndex(x => new { x.FinancialBookId, x.BankLoanContractId, x.DisbursementDate })
            .HasDatabaseName("IX_BankLoanDisbursements_Book_Contract_Date");
        builder.HasIndex(x => x.JournalEntryId).IsUnique().HasDatabaseName("UX_BankLoanDisbursements_JournalEntry");
    }
}
