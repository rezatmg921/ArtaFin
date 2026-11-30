using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261130160000_AddFinancialPeriods")]
public sealed class AddFinancialPeriods : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FinancialPeriods",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialBookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                ClosedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: true),
                ClosedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ReopenedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: true),
                ReopenedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ReopenReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FinancialPeriods", x => x.Id);
                table.UniqueConstraint("AK_FinancialPeriods_FinancialBookId_Id", x => new { x.FinancialBookId, x.Id });
                table.ForeignKey("FK_FinancialPeriods_FinancialBooks_FinancialBookId", x => x.FinancialBookId, "FinancialBooks", "Id", onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_FinancialPeriods_DateRange", "[EndDate] >= [StartDate]");
                table.CheckConstraint("CK_FinancialPeriods_Status_Valid", "[Status] IN (1, 2)");
            });

        migrationBuilder.CreateTable(
            name: "FinancialPeriodEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialBookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialPeriodId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventType = table.Column<byte>(type: "tinyint", nullable: false),
                PerformedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FinancialPeriodEvents", x => x.Id);
                table.ForeignKey("FK_FinancialPeriodEvents_FinancialPeriods_FinancialBookId_FinancialPeriodId",
                    x => new { x.FinancialBookId, x.FinancialPeriodId }, "FinancialPeriods",
                    new[] { "FinancialBookId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_FinancialPeriodEvents_Type_Valid", "[EventType] IN (1, 2)");
            });

        migrationBuilder.CreateIndex("IX_FinancialPeriods_Book_DateRange", "FinancialPeriods",
            new[] { "FinancialBookId", "StartDate", "EndDate" });
        migrationBuilder.CreateIndex("IX_FinancialPeriodEvents_Book_Period", "FinancialPeriodEvents",
            new[] { "FinancialBookId", "FinancialPeriodId" });
        migrationBuilder.CreateIndex("IX_FinancialPeriodEvents_Period_OccurredAt", "FinancialPeriodEvents",
            new[] { "FinancialPeriodId", "OccurredAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("FinancialPeriodEvents");
        migrationBuilder.DropTable("FinancialPeriods");
    }
}
