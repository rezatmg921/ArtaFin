using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArtaFin.Infrastructure.Persistence.Configurations;

public sealed class AccountCashFlowClassificationConfiguration
    : IEntityTypeConfiguration<AccountCashFlowClassification>
{
    public void Configure(EntityTypeBuilder<AccountCashFlowClassification> builder)
    {
        builder.ToTable("AccountCashFlowClassifications", table =>
        {
            table.HasCheckConstraint("CK_AccountCashFlowClassifications_Type_Valid",
                "[CashFlowAccountType] IN (0, 1, 2)");
            table.HasCheckConstraint("CK_AccountCashFlowClassifications_Assessment_Valid",
                "([CashFlowAccountType] IN (0, 1) AND [CashEquivalentMaturityDays] IS NULL AND [CashEquivalentRiskInsignificant] IS NULL) OR ([CashFlowAccountType] = 2 AND [CashEquivalentMaturityDays] BETWEEN 0 AND 90 AND [CashEquivalentRiskInsignificant] = 1)");
        });
        builder.HasKey(item => new { item.AccountId, item.EffectiveFrom })
            .HasName("PK_AccountCashFlowClassifications");
        builder.Property(item => item.FinancialBookId).IsRequired();
        builder.Property(item => item.AccountId).IsRequired();
        builder.Property(item => item.EffectiveFrom).HasColumnType("date").IsRequired();
        builder.Property(item => item.CashFlowAccountType).HasConversion<byte>().HasColumnType("tinyint").IsRequired();
        builder.Property(item => item.CashEquivalentMaturityDays).HasColumnType("int");
        builder.Property(item => item.CashEquivalentRiskInsignificant).HasColumnType("bit");
        builder.HasIndex(item => new { item.FinancialBookId, item.AccountId, item.EffectiveFrom })
            .HasDatabaseName("IX_AccountCashFlowClassifications_Book_Account_EffectiveFrom");
        builder.HasOne<Account>().WithMany()
            .HasForeignKey(item => new { item.FinancialBookId, item.AccountId })
            .HasPrincipalKey(account => new { account.FinancialBookId, account.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
