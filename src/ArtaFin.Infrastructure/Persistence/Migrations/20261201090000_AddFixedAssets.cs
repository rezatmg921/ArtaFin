using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261201090000_AddFixedAssets")]
public sealed class AddFixedAssets : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FixedAssets",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialBookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AssetNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                Location = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                Custodian = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                AssetClass = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                AcquisitionDate = table.Column<DateOnly>(type: "date", nullable: false),
                InServiceDate = table.Column<DateOnly>(type: "date", nullable: false),
                AcquisitionCost = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                ResidualValue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                UsefulLifeMonths = table.Column<int>(type: "int", nullable: false),
                Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                CostAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AccumulatedDepreciationAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                DepreciationExpenseAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                DisposalGainLossAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                CapitalizationJournalEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                CapitalizedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FixedAssets", x => x.Id);
                table.UniqueConstraint("AK_FixedAssets_FinancialBookId_Id", x => new { x.FinancialBookId, x.Id });
                table.ForeignKey("FK_FixedAssets_FinancialBooks_FinancialBookId", x => x.FinancialBookId,
                    "FinancialBooks", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_FixedAssets_Accounts_FinancialBookId_CostAccountId",
                    x => new { x.FinancialBookId, x.CostAccountId }, "Accounts",
                    new[] { "FinancialBookId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_FixedAssets_Accounts_FinancialBookId_AccumulatedDepreciationAccountId",
                    x => new { x.FinancialBookId, x.AccumulatedDepreciationAccountId }, "Accounts",
                    new[] { "FinancialBookId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_FixedAssets_Accounts_FinancialBookId_DepreciationExpenseAccountId",
                    x => new { x.FinancialBookId, x.DepreciationExpenseAccountId }, "Accounts",
                    new[] { "FinancialBookId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_FixedAssets_Accounts_FinancialBookId_DisposalGainLossAccountId",
                    x => new { x.FinancialBookId, x.DisposalGainLossAccountId }, "Accounts",
                    new[] { "FinancialBookId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_FixedAssets_JournalEntries_FinancialBookId_CapitalizationJournalEntryId",
                    x => new { x.FinancialBookId, x.CapitalizationJournalEntryId }, "JournalEntries",
                    new[] { "FinancialBookId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_FixedAssets_Dates_Valid", "[InServiceDate] >= [AcquisitionDate]");
                table.CheckConstraint("CK_FixedAssets_Cost_Positive", "[AcquisitionCost] > 0");
                table.CheckConstraint("CK_FixedAssets_ResidualValue_Valid", "[ResidualValue] >= 0 AND [ResidualValue] <= [AcquisitionCost]");
                table.CheckConstraint("CK_FixedAssets_UsefulLifeMonths_Valid", "[UsefulLifeMonths] BETWEEN 1 AND 12000");
                table.CheckConstraint("CK_FixedAssets_Status_Valid", "[Status] IN (1, 2, 3, 4)");
                table.CheckConstraint("CK_FixedAssets_Accounts_Distinct",
                    "[CostAccountId] <> [AccumulatedDepreciationAccountId] AND [CostAccountId] <> [DepreciationExpenseAccountId] AND [AccumulatedDepreciationAccountId] <> [DepreciationExpenseAccountId] AND ([DisposalGainLossAccountId] IS NULL OR ([DisposalGainLossAccountId] <> [CostAccountId] AND [DisposalGainLossAccountId] <> [AccumulatedDepreciationAccountId] AND [DisposalGainLossAccountId] <> [DepreciationExpenseAccountId]))");
            });

        migrationBuilder.CreateTable(
            name: "FixedAssetEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialBookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FixedAssetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventType = table.Column<byte>(type: "tinyint", nullable: false),
                AccountingDate = table.Column<DateOnly>(type: "date", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                JournalEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PerformedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                CorrectsEventId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FixedAssetEvents", x => x.Id);
                table.ForeignKey("FK_FixedAssetEvents_FixedAssets_FinancialBookId_FixedAssetId",
                    x => new { x.FinancialBookId, x.FixedAssetId }, "FixedAssets",
                    new[] { "FinancialBookId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_FixedAssetEvents_JournalEntries_FinancialBookId_JournalEntryId",
                    x => new { x.FinancialBookId, x.JournalEntryId }, "JournalEntries",
                    new[] { "FinancialBookId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_FixedAssetEvents_FixedAssetEvents_CorrectsEventId",
                    x => x.CorrectsEventId, "FixedAssetEvents", "Id", onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_FixedAssetEvents_Type_Valid", "[EventType] IN (1, 2, 3, 4, 5, 6)");
                table.CheckConstraint("CK_FixedAssetEvents_Amount_Positive", "[Amount] > 0");
            });

        migrationBuilder.CreateIndex("UX_FixedAssets_Book_AssetNumber", "FixedAssets",
            new[] { "FinancialBookId", "AssetNumber" }, unique: true);
        migrationBuilder.CreateIndex("IX_FixedAssets_Book_Status_InServiceDate", "FixedAssets",
            new[] { "FinancialBookId", "Status", "InServiceDate" });
        migrationBuilder.CreateIndex("IX_FixedAssets_FinancialBookId_CostAccountId", "FixedAssets",
            new[] { "FinancialBookId", "CostAccountId" });
        migrationBuilder.CreateIndex("IX_FixedAssets_FinancialBookId_AccumulatedDepreciationAccountId", "FixedAssets",
            new[] { "FinancialBookId", "AccumulatedDepreciationAccountId" });
        migrationBuilder.CreateIndex("IX_FixedAssets_FinancialBookId_DepreciationExpenseAccountId", "FixedAssets",
            new[] { "FinancialBookId", "DepreciationExpenseAccountId" });
        migrationBuilder.CreateIndex("IX_FixedAssets_FinancialBookId_DisposalGainLossAccountId", "FixedAssets",
            new[] { "FinancialBookId", "DisposalGainLossAccountId" });
        migrationBuilder.CreateIndex("IX_FixedAssets_FinancialBookId_CapitalizationJournalEntryId", "FixedAssets",
            new[] { "FinancialBookId", "CapitalizationJournalEntryId" });
        migrationBuilder.CreateIndex("IX_FixedAssetEvents_FinancialBookId_JournalEntryId", "FixedAssetEvents",
            new[] { "FinancialBookId", "JournalEntryId" });
        migrationBuilder.CreateIndex("IX_FixedAssetEvents_CorrectsEventId", "FixedAssetEvents", "CorrectsEventId");
        migrationBuilder.CreateIndex("IX_FixedAssetEvents_Book_Asset_AccountingDate", "FixedAssetEvents",
            new[] { "FinancialBookId", "FixedAssetId", "AccountingDate" });
        migrationBuilder.CreateIndex("UX_FixedAssetEvents_JournalEntry_Asset", "FixedAssetEvents",
            new[] { "JournalEntryId", "FixedAssetId" }, unique: true);
        migrationBuilder.CreateIndex("UX_FixedAssetEvents_Book_Asset_Disposal", "FixedAssetEvents",
            new[] { "FinancialBookId", "FixedAssetId" }, unique: true, filter: "[EventType] = 5");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("FixedAssetEvents");
        migrationBuilder.DropTable("FixedAssets");
    }
}
