using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261201120000_AddAccountParentHierarchy")]
public sealed class AddAccountParentHierarchy : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ParentAccountId", table: "Accounts",
            type: "uniqueidentifier", nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Accounts_FinancialBookId_ParentAccountId", table: "Accounts",
            columns: new[] { "FinancialBookId", "ParentAccountId" });

        migrationBuilder.AddForeignKey(
            name: "FK_Accounts_Accounts_FinancialBookId_ParentAccountId", table: "Accounts",
            columns: new[] { "FinancialBookId", "ParentAccountId" },
            principalTable: "Accounts", principalColumns: new[] { "FinancialBookId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddCheckConstraint(
            name: "CK_Accounts_Parent_NotSelf", table: "Accounts",
            sql: "[ParentAccountId] IS NULL OR [ParentAccountId] <> [Id]");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_Accounts_Parent_NotSelf", "Accounts");
        migrationBuilder.DropForeignKey("FK_Accounts_Accounts_FinancialBookId_ParentAccountId", "Accounts");
        migrationBuilder.DropIndex("IX_Accounts_FinancialBookId_ParentAccountId", "Accounts");
        migrationBuilder.DropColumn("ParentAccountId", "Accounts");
    }
}