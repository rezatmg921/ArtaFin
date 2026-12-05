using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261202130000_AddFixedAssetImpairmentAccounts")]
public sealed class AddFixedAssetImpairmentAccounts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_FixedAssets_Accounts_Distinct",
            table: "FixedAssets");

        migrationBuilder.AddColumn<Guid>(
            name: "AccumulatedImpairmentAccountId",
            table: "FixedAssets",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ImpairmentExpenseAccountId",
            table: "FixedAssets",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_FixedAssets_FinancialBookId_AccumulatedImpairmentAccountId",
            table: "FixedAssets",
            columns: new[] { "FinancialBookId", "AccumulatedImpairmentAccountId" });

        migrationBuilder.CreateIndex(
            name: "IX_FixedAssets_FinancialBookId_ImpairmentExpenseAccountId",
            table: "FixedAssets",
            columns: new[] { "FinancialBookId", "ImpairmentExpenseAccountId" });

        migrationBuilder.AddForeignKey(
            name: "FK_FixedAssets_Accounts_FinancialBookId_AccumulatedImpairmentAccountId",
            table: "FixedAssets",
            columns: new[] { "FinancialBookId", "AccumulatedImpairmentAccountId" },
            principalTable: "Accounts",
            principalColumns: new[] { "FinancialBookId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_FixedAssets_Accounts_FinancialBookId_ImpairmentExpenseAccountId",
            table: "FixedAssets",
            columns: new[] { "FinancialBookId", "ImpairmentExpenseAccountId" },
            principalTable: "Accounts",
            principalColumns: new[] { "FinancialBookId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddCheckConstraint(
            name: "CK_FixedAssets_Accounts_Distinct",
            table: "FixedAssets",
            sql: "[CostAccountId] <> [AccumulatedDepreciationAccountId] AND [CostAccountId] <> [DepreciationExpenseAccountId] AND [AccumulatedDepreciationAccountId] <> [DepreciationExpenseAccountId] AND ([AccumulatedImpairmentAccountId] IS NULL OR ([AccumulatedImpairmentAccountId] <> [CostAccountId] AND [AccumulatedImpairmentAccountId] <> [AccumulatedDepreciationAccountId] AND [AccumulatedImpairmentAccountId] <> [DepreciationExpenseAccountId])) AND ([ImpairmentExpenseAccountId] IS NULL OR ([ImpairmentExpenseAccountId] <> [CostAccountId] AND [ImpairmentExpenseAccountId] <> [AccumulatedDepreciationAccountId] AND [ImpairmentExpenseAccountId] <> [DepreciationExpenseAccountId] AND [ImpairmentExpenseAccountId] <> [AccumulatedImpairmentAccountId])) AND ([DisposalGainLossAccountId] IS NULL OR ([DisposalGainLossAccountId] <> [CostAccountId] AND [DisposalGainLossAccountId] <> [AccumulatedDepreciationAccountId] AND [DisposalGainLossAccountId] <> [DepreciationExpenseAccountId] AND [DisposalGainLossAccountId] <> [AccumulatedImpairmentAccountId] AND [DisposalGainLossAccountId] <> [ImpairmentExpenseAccountId]))");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_FixedAssets_Accounts_Distinct",
            table: "FixedAssets");

        migrationBuilder.DropForeignKey(
            name: "FK_FixedAssets_Accounts_FinancialBookId_AccumulatedImpairmentAccountId",
            table: "FixedAssets");

        migrationBuilder.DropForeignKey(
            name: "FK_FixedAssets_Accounts_FinancialBookId_ImpairmentExpenseAccountId",
            table: "FixedAssets");

        migrationBuilder.AddCheckConstraint(
            name: "CK_FixedAssets_Accounts_Distinct",
            table: "FixedAssets",
            sql: "[CostAccountId] <> [AccumulatedDepreciationAccountId] AND [CostAccountId] <> [DepreciationExpenseAccountId] AND [AccumulatedDepreciationAccountId] <> [DepreciationExpenseAccountId] AND ([DisposalGainLossAccountId] IS NULL OR ([DisposalGainLossAccountId] <> [CostAccountId] AND [DisposalGainLossAccountId] <> [AccumulatedDepreciationAccountId] AND [DisposalGainLossAccountId] <> [DepreciationExpenseAccountId]))");

        migrationBuilder.DropIndex(
            name: "IX_FixedAssets_FinancialBookId_AccumulatedImpairmentAccountId",
            table: "FixedAssets");
        migrationBuilder.DropIndex(
            name: "IX_FixedAssets_FinancialBookId_ImpairmentExpenseAccountId",
            table: "FixedAssets");

        migrationBuilder.DropColumn(name: "AccumulatedImpairmentAccountId", table: "FixedAssets");
        migrationBuilder.DropColumn(name: "ImpairmentExpenseAccountId", table: "FixedAssets");
    }
}
