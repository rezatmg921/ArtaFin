using ArtaFin.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArtaFin.Infrastructure.Persistence.Configurations;

public sealed class AccountHierarchyChangeConfiguration : IEntityTypeConfiguration<AccountHierarchyChange>
{
    public void Configure(EntityTypeBuilder<AccountHierarchyChange> builder)
    {
        builder.ToTable("AccountHierarchyChanges", table =>
            table.HasCheckConstraint(
                "CK_AccountHierarchyChanges_Parent_Changed",
                "([PreviousParentAccountId] IS NULL AND [NewParentAccountId] IS NOT NULL) OR " +
                "([PreviousParentAccountId] IS NOT NULL AND ([NewParentAccountId] IS NULL OR [PreviousParentAccountId] <> [NewParentAccountId]))"));

        builder.HasKey(item => item.Id);
        builder.Property(item => item.FinancialBookId).IsRequired();
        builder.Property(item => item.AccountId).IsRequired();
        builder.Property(item => item.PreviousParentAccountId);
        builder.Property(item => item.NewParentAccountId);
        builder.Property(item => item.PerformedByUserId).IsRequired();
        builder.Property(item => item.OccurredAt).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(item => item.Reason).HasMaxLength(AccountHierarchyChange.MaxReasonLength).IsRequired();

        builder.HasIndex(item => new { item.FinancialBookId, item.AccountId, item.OccurredAt })
            .HasDatabaseName("IX_AccountHierarchyChanges_Book_Account_OccurredAt");
    }
}
