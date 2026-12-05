using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261130120000_AddAccountingDateAndBookTimeZone")]
public sealed class AddAccountingDateAndBookTimeZone : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "TimeZoneId",
            table: "FinancialBooks",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: false,
            defaultValue: "UTC");

        migrationBuilder.AddColumn<DateOnly>(
            name: "AccountingDate",
            table: "JournalEntries",
            type: "date",
            nullable: true);

        migrationBuilder.Sql("""
            UPDATE [JournalEntries]
            SET [AccountingDate] = CONVERT(date, SWITCHOFFSET([PostedAt], '+00:00'));
            """);

        migrationBuilder.AlterColumn<DateOnly>(
            name: "AccountingDate",
            table: "JournalEntries",
            type: "date",
            nullable: false,
            oldClrType: typeof(DateOnly),
            oldType: "date",
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_JournalEntries_FinancialBookId_AccountingDate",
            table: "JournalEntries",
            columns: new[] { "FinancialBookId", "AccountingDate" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_JournalEntries_FinancialBookId_AccountingDate",
            table: "JournalEntries");

        migrationBuilder.DropColumn(
            name: "AccountingDate",
            table: "JournalEntries");

        migrationBuilder.DropColumn(
            name: "TimeZoneId",
            table: "FinancialBooks");
    }
}
