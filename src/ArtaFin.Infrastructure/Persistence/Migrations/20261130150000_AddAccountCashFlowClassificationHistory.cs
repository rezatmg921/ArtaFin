using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261130150000_AddAccountCashFlowClassificationHistory")]
public sealed class AddAccountCashFlowClassificationHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AccountCashFlowClassifications",
            columns: table => new
            {
                FinancialBookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                CashFlowAccountType = table.Column<byte>(type: "tinyint", nullable: false),
                CashEquivalentMaturityDays = table.Column<int>(type: "int", nullable: true),
                CashEquivalentRiskInsignificant = table.Column<bool>(type: "bit", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AccountCashFlowClassifications", x => new { x.AccountId, x.EffectiveFrom });
                table.ForeignKey(
                    name: "FK_AccountCashFlowClassifications_Accounts_FinancialBookId_AccountId",
                    columns: x => new { x.FinancialBookId, x.AccountId },
                    principalTable: "Accounts",
                    principalColumns: new[] { "FinancialBookId", "Id" },
                    onDelete: ReferentialAction.Cascade);
                table.CheckConstraint("CK_AccountCashFlowClassifications_Type_Valid",
                    "[CashFlowAccountType] IN (0, 1, 2)");
                table.CheckConstraint("CK_AccountCashFlowClassifications_Assessment_Valid",
                    "([CashFlowAccountType] IN (0, 1) AND [CashEquivalentMaturityDays] IS NULL AND [CashEquivalentRiskInsignificant] IS NULL) OR ([CashFlowAccountType] = 2 AND [CashEquivalentMaturityDays] BETWEEN 0 AND 90 AND [CashEquivalentRiskInsignificant] = 1)");
            });

        migrationBuilder.CreateIndex(
            name: "IX_AccountCashFlowClassifications_Book_Account_EffectiveFrom",
            table: "AccountCashFlowClassifications",
            columns: new[] { "FinancialBookId", "AccountId", "EffectiveFrom" });

        migrationBuilder.Sql("""
            INSERT INTO [AccountCashFlowClassifications]
                ([FinancialBookId], [AccountId], [EffectiveFrom], [CashFlowAccountType],
                 [CashEquivalentMaturityDays], [CashEquivalentRiskInsignificant])
            SELECT [FinancialBookId], [Id], CONVERT(date, '0001-01-01'),
                   [CashFlowAccountType], [CashEquivalentMaturityDays],
                   [CashEquivalentRiskInsignificant]
            FROM [Accounts];
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "AccountCashFlowClassifications");
}
