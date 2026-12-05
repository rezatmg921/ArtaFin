using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261202110000_AddFixedAssetDepreciationRuns")]
public sealed class AddFixedAssetDepreciationRuns : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FixedAssetDepreciationRuns",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialBookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FixedAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                PolicyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PolicyVersion = table.Column<int>(type: "int", nullable: false),
                AccountingDate = table.Column<DateOnly>(type: "date", nullable: false),
                JournalEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PerformedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PostedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FixedAssetDepreciationRuns", x => x.Id);
                table.ForeignKey(
                    name: "FK_FixedAssetDepreciationRuns_FixedAssets_FinancialBookId_FixedAssetId",
                    columns: x => new { x.FinancialBookId, x.FixedAssetId },
                    principalTable: "FixedAssets",
                    principalColumns: new[] { "FinancialBookId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FixedAssetDepreciationRuns_FixedAssetDepreciationPolicies_FinancialBookId_PolicyId",
                    columns: x => new { x.FinancialBookId, x.PolicyId },
                    principalTable: "FixedAssetDepreciationPolicies",
                    principalColumns: new[] { "FinancialBookId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_FixedAssetDepreciationRuns_JournalEntries_FinancialBookId_JournalEntryId",
                    columns: x => new { x.FinancialBookId, x.JournalEntryId },
                    principalTable: "JournalEntries",
                    principalColumns: new[] { "FinancialBookId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_FixedAssetDepreciationRuns_Amount_Positive", "[Amount] > 0");
                table.CheckConstraint("CK_FixedAssetDepreciationRuns_PolicyVersion_Positive", "[PolicyVersion] > 0");
            });

        migrationBuilder.CreateIndex(
            name: "UX_FixedAssetDepreciationRuns_Book_Asset_Period",
            table: "FixedAssetDepreciationRuns",
            columns: new[] { "FinancialBookId", "FixedAssetId", "PeriodStart" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_FixedAssetDepreciationRuns_Book_JournalEntry",
            table: "FixedAssetDepreciationRuns",
            columns: new[] { "FinancialBookId", "JournalEntryId" });
        migrationBuilder.CreateIndex(
            name: "UX_FixedAssetDepreciationRuns_JournalEntry_Asset",
            table: "FixedAssetDepreciationRuns",
            columns: new[] { "JournalEntryId", "FixedAssetId" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_FixedAssetDepreciationRuns_FinancialBookId_PolicyId",
            table: "FixedAssetDepreciationRuns",
            columns: new[] { "FinancialBookId", "PolicyId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "FixedAssetDepreciationRuns");
}
