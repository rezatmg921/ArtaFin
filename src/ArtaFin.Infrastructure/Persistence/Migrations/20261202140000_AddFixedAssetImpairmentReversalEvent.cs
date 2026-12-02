using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261202140000_AddFixedAssetImpairmentReversalEvent")]
public sealed class AddFixedAssetImpairmentReversalEvent : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_FixedAssetEvents_Type_Valid",
            table: "FixedAssetEvents");
        migrationBuilder.AddCheckConstraint(
            name: "CK_FixedAssetEvents_Type_Valid",
            table: "FixedAssetEvents",
            sql: "[EventType] IN (1, 2, 3, 4, 5, 6, 7)");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_FixedAssetEvents_Type_Valid",
            table: "FixedAssetEvents");
        migrationBuilder.AddCheckConstraint(
            name: "CK_FixedAssetEvents_Type_Valid",
            table: "FixedAssetEvents",
            sql: "[EventType] IN (1, 2, 3, 4, 5, 6)");
    }
}
