using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261202100000_AddFixedAssetDepreciationPolicies")]
public sealed class AddFixedAssetDepreciationPolicies : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FixedAssetDepreciationPolicies",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialBookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Version = table.Column<int>(type: "int", nullable: false),
                EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                StartConvention = table.Column<byte>(type: "tinyint", nullable: false),
                Rounding = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FixedAssetDepreciationPolicies", x => x.Id);
                table.UniqueConstraint("AK_FixedAssetDepreciationPolicies_Book_Id", x => new { x.FinancialBookId, x.Id });
                table.ForeignKey(
                    name: "FK_FixedAssetDepreciationPolicies_FinancialBooks_FinancialBookId",
                    column: x => x.FinancialBookId,
                    principalTable: "FinancialBooks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_FixedAssetDepreciationPolicies_Version_Positive", "[Version] > 0");
                table.CheckConstraint("CK_FixedAssetDepreciationPolicies_StartConvention_Valid", "[StartConvention] IN (1, 2)");
                table.CheckConstraint("CK_FixedAssetDepreciationPolicies_Rounding_Valid", "[Rounding] BETWEEN 0 AND 4");
            });

        migrationBuilder.CreateIndex(
            name: "UX_FixedAssetDepreciationPolicies_Book_Version",
            table: "FixedAssetDepreciationPolicies",
            columns: new[] { "FinancialBookId", "Version" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_FixedAssetDepreciationPolicies_Book_EffectiveFrom",
            table: "FixedAssetDepreciationPolicies",
            columns: new[] { "FinancialBookId", "EffectiveFrom", "Version" });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "FixedAssetDepreciationPolicies");
}
