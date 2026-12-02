using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261202120000_EnforceSingleFixedAssetDisposalEvent")]
public sealed class EnforceSingleFixedAssetDisposalEvent : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "UX_FixedAssetEvents_Book_Asset_Disposal",
            table: "FixedAssetEvents",
            columns: new[] { "FinancialBookId", "FixedAssetId" },
            unique: true,
            filter: "[EventType] = 5");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "UX_FixedAssetEvents_Book_Asset_Disposal",
            table: "FixedAssetEvents");
    }
}
