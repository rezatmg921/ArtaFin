using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261201160000_AddAccountHierarchyChanges")]
public sealed class AddAccountHierarchyChanges : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AccountHierarchyChanges",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialBookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PreviousParentAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                NewParentAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                PerformedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AccountHierarchyChanges", x => x.Id);
                table.CheckConstraint(
                    "CK_AccountHierarchyChanges_Parent_Changed",
                    "([PreviousParentAccountId] IS NULL AND [NewParentAccountId] IS NOT NULL) OR " +
                    "([PreviousParentAccountId] IS NOT NULL AND ([NewParentAccountId] IS NULL OR [PreviousParentAccountId] <> [NewParentAccountId]))");
            });

        migrationBuilder.CreateIndex(
            name: "IX_AccountHierarchyChanges_Book_Account_OccurredAt",
            table: "AccountHierarchyChanges",
            columns: new[] { "FinancialBookId", "AccountId", "OccurredAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "AccountHierarchyChanges");
    }
}
