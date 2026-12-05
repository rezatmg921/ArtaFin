using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArtaFin.Infrastructure.Persistence.Configurations;

public sealed class BankLoanInstallmentPaymentConfiguration : IEntityTypeConfiguration<BankLoanInstallmentPayment>
{
    public void Configure(EntityTypeBuilder<BankLoanInstallmentPayment> builder)
    {
        builder.ToTable("BankLoanInstallmentPayments", table =>
        {
            table.HasCheckConstraint("CK_BankLoanInstallmentPayments_Amounts_Valid",
                "[PrincipalAmount] >= 0 AND [InterestAmount] >= 0 AND [Amount] > 0 AND [Amount] = [PrincipalAmount] + [InterestAmount]");
            table.HasCheckConstraint("CK_BankLoanInstallmentPayments_InterestAccount_Required",
                "[InterestAmount] = 0 OR [InterestExpenseAccountId] IS NOT NULL");
            table.HasCheckConstraint("CK_BankLoanInstallmentPayments_IdempotencyMetadata_Valid",
                "LEN([IdempotencyKey]) BETWEEN 1 AND 128 AND LEN([RequestHash]) = 64");
            table.HasCheckConstraint("CK_BankLoanInstallmentPayments_ReversalMetadata_Consistent",
                "([ReversedAt] IS NULL AND [ReversedBy] IS NULL AND [ReversalJournalEntryId] IS NULL AND [ReversalReason] IS NULL AND [ReversalIdempotencyKey] IS NULL AND [ReversalRequestHash] IS NULL) OR ([ReversedAt] IS NOT NULL AND [ReversedBy] IS NOT NULL AND [ReversalJournalEntryId] IS NOT NULL AND [ReversalReason] IS NOT NULL AND [ReversalIdempotencyKey] IS NOT NULL AND [ReversalRequestHash] IS NOT NULL)");
        });

        builder.HasKey(payment => payment.Id);
        builder.HasAlternateKey(payment => new { payment.FinancialBookId, payment.Id })
            .HasName("AK_BankLoanInstallmentPayments_Book_Id");

        builder.Property(payment => payment.FinancialBookId).IsRequired();
        builder.Property(payment => payment.BankLoanContractId).IsRequired();
        builder.Property(payment => payment.PaymentScheduleId).IsRequired();
        builder.Property(payment => payment.ScheduleLineId).IsRequired();
        builder.Property(payment => payment.CashAccountId).IsRequired();
        builder.Property(payment => payment.InterestExpenseAccountId);
        builder.Property(payment => payment.JournalEntryId).IsRequired();
        builder.Property(payment => payment.PrincipalAmount).HasPrecision(19, 4).IsRequired();
        builder.Property(payment => payment.InterestAmount).HasPrecision(19, 4).IsRequired();
        builder.Property(payment => payment.Amount).HasPrecision(19, 4).IsRequired();
        builder.Property(payment => payment.Currency).HasColumnType("char(3)")
            .HasMaxLength(3).IsUnicode(false).IsFixedLength().IsRequired();
        builder.Property(payment => payment.PaymentDate).HasColumnType("date").IsRequired();
        builder.Property(payment => payment.Description).HasMaxLength(BankLoanInstallmentPayment.MaxDescriptionLength).IsRequired();
        builder.Property(payment => payment.Reference).HasMaxLength(BankLoanInstallmentPayment.MaxReferenceLength);
        builder.Property(payment => payment.CreatedBy).IsRequired();
        builder.Property(payment => payment.CreatedAt).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(payment => payment.IdempotencyKey).HasMaxLength(128).IsRequired();
        builder.Property(payment => payment.RequestHash).HasColumnType("char(64)")
            .HasMaxLength(64).IsUnicode(false).IsFixedLength().IsRequired();
        builder.Property(payment => payment.ReversedAt).HasColumnType("datetimeoffset(7)");
        builder.Property(payment => payment.ReversedBy);
        builder.Property(payment => payment.ReversalJournalEntryId);
        builder.Property(payment => payment.ReversalReason).HasMaxLength(BankLoanInstallmentPayment.MaxDescriptionLength);
        builder.Property(payment => payment.ReversalIdempotencyKey).HasMaxLength(128);
        builder.Property(payment => payment.ReversalRequestHash).HasColumnType("char(64)")
            .HasMaxLength(64).IsUnicode(false).IsFixedLength();

        builder.HasOne<FinancialBook>().WithMany()
            .HasForeignKey(payment => payment.FinancialBookId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankLoanContract>().WithMany()
            .HasForeignKey(payment => new { payment.FinancialBookId, payment.BankLoanContractId })
            .HasPrincipalKey(contract => new { contract.FinancialBookId, contract.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankLoanPaymentSchedule>().WithMany()
            .HasForeignKey(payment => payment.PaymentScheduleId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BankLoanPaymentScheduleLine>().WithMany()
            .HasForeignKey(payment => payment.ScheduleLineId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Account>().WithMany()
            .HasForeignKey(payment => new { payment.FinancialBookId, payment.CashAccountId })
            .HasPrincipalKey(account => new { account.FinancialBookId, account.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Account>().WithMany()
            .HasForeignKey(payment => new { payment.FinancialBookId, payment.InterestExpenseAccountId })
            .HasPrincipalKey(account => new { account.FinancialBookId, account.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JournalEntry>().WithMany()
            .HasForeignKey(payment => new { payment.FinancialBookId, payment.JournalEntryId })
            .HasPrincipalKey(entry => new { entry.FinancialBookId, entry.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<JournalEntry>().WithMany()
            .HasForeignKey(payment => new { payment.FinancialBookId, payment.ReversalJournalEntryId })
            .HasPrincipalKey(entry => new { entry.FinancialBookId, entry.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(payment => new { payment.FinancialBookId, payment.CreatedBy, payment.IdempotencyKey })
            .IsUnique().HasDatabaseName("UX_BankLoanInstallmentPayments_Idempotency");
        builder.HasIndex(payment => new { payment.FinancialBookId, payment.ReversedBy, payment.ReversalIdempotencyKey })
            .IsUnique().HasFilter("[ReversalIdempotencyKey] IS NOT NULL")
            .HasDatabaseName("UX_BankLoanInstallmentPayments_ReversalIdempotency");
        builder.HasIndex(payment => payment.JournalEntryId)
            .IsUnique().HasDatabaseName("UX_BankLoanInstallmentPayments_JournalEntry");
        builder.HasIndex(payment => payment.ReversalJournalEntryId)
            .IsUnique().HasFilter("[ReversalJournalEntryId] IS NOT NULL")
            .HasDatabaseName("UX_BankLoanInstallmentPayments_ReversalJournalEntry");
        builder.HasIndex(payment => new { payment.FinancialBookId, payment.BankLoanContractId, payment.PaymentDate, payment.Id })
            .HasDatabaseName("IX_BankLoanInstallmentPayments_Contract_Date");
        builder.HasIndex(payment => new { payment.PaymentScheduleId, payment.ScheduleLineId })
            .HasDatabaseName("IX_BankLoanInstallmentPayments_Schedule_Line");
        builder.HasIndex(payment => payment.ScheduleLineId)
            .HasDatabaseName("IX_BankLoanInstallmentPayments_ScheduleLineId");
        builder.HasIndex(payment => new { payment.FinancialBookId, payment.CashAccountId })
            .HasDatabaseName("IX_BankLoanInstallmentPayments_Book_CashAccount");
        builder.HasIndex(payment => new { payment.FinancialBookId, payment.InterestExpenseAccountId })
            .HasDatabaseName("IX_BankLoanInstallmentPayments_Book_InterestExpenseAccount");
        builder.HasIndex(payment => new { payment.FinancialBookId, payment.JournalEntryId })
            .HasDatabaseName("IX_BankLoanInstallmentPayments_Book_JournalEntry");
        builder.HasIndex(payment => new { payment.FinancialBookId, payment.ReversalJournalEntryId })
            .HasDatabaseName("IX_BankLoanInstallmentPayments_Book_ReversalJournalEntry");
    }
}
