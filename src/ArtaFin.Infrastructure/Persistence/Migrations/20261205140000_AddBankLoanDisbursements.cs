using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261205140000_AddBankLoanDisbursements")]
public sealed class AddBankLoanDisbursements : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BankLoanDisbursements",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialBookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BankLoanContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CashAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                JournalEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                DisbursementDate = table.Column<DateOnly>(type: "date", nullable: false),
                Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                IdempotencyKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                RequestHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BankLoanDisbursements", x => x.Id);
                table.UniqueConstraint("AK_BankLoanDisbursements_Book_Id", x => new { x.FinancialBookId, x.Id });
                table.ForeignKey("FK_BankLoanDisbursements_FinancialBooks_FinancialBookId", x => x.FinancialBookId, "FinancialBooks", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_BankLoanDisbursements_BankLoanContracts_FinancialBookId_BankLoanContractId",
                    x => new { x.FinancialBookId, x.BankLoanContractId }, "BankLoanContracts", new[] { "FinancialBookId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_BankLoanDisbursements_Accounts_FinancialBookId_CashAccountId",
                    x => new { x.FinancialBookId, x.CashAccountId }, "Accounts", new[] { "FinancialBookId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_BankLoanDisbursements_JournalEntries_FinancialBookId_JournalEntryId",
                    x => new { x.FinancialBookId, x.JournalEntryId }, "JournalEntries", new[] { "FinancialBookId", "Id" }, onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_BankLoanDisbursements_Amount_Positive", "[Amount] > 0");
                table.CheckConstraint("CK_BankLoanDisbursements_Idempotency_Valid", "LEN([IdempotencyKey]) BETWEEN 1 AND 128 AND LEN([RequestHash]) = 64");
            });
        migrationBuilder.CreateIndex("UX_BankLoanDisbursements_Idempotency", "BankLoanDisbursements",
            new[] { "FinancialBookId", "CreatedBy", "IdempotencyKey" }, unique: true);
        migrationBuilder.CreateIndex("IX_BankLoanDisbursements_Book_Contract_Date", "BankLoanDisbursements",
            new[] { "FinancialBookId", "BankLoanContractId", "DisbursementDate" });
        migrationBuilder.CreateIndex("UX_BankLoanDisbursements_JournalEntry", "BankLoanDisbursements", "JournalEntryId", unique: true);
        migrationBuilder.CreateIndex("IX_BankLoanDisbursements_FinancialBookId_CashAccountId", "BankLoanDisbursements",
            new[] { "FinancialBookId", "CashAccountId" });
        migrationBuilder.CreateIndex("IX_BankLoanDisbursements_FinancialBookId_JournalEntryId", "BankLoanDisbursements",
            new[] { "FinancialBookId", "JournalEntryId" });
    }
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "BankLoanDisbursements");
}
