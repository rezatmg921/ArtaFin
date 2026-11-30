using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261130103000_AllowMembershipReinvitation")]
public sealed class AllowMembershipReinvitation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "UX_FinancialBookMembers_BookId_UserId",
            table: "FinancialBookMembers");

        migrationBuilder.CreateIndex(
            name: "UX_FinancialBookMembers_Active_BookId_UserId",
            table: "FinancialBookMembers",
            columns: new[] { "FinancialBookId", "UserId" },
            unique: true,
            filter: "[RevokedAt] IS NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "UX_FinancialBookMembers_Active_BookId_UserId",
            table: "FinancialBookMembers");

        migrationBuilder.CreateIndex(
            name: "UX_FinancialBookMembers_BookId_UserId",
            table: "FinancialBookMembers",
            columns: new[] { "FinancialBookId", "UserId" },
            unique: true);
    }
}
