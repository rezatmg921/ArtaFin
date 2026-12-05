using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261205130000_AddBankLoanInstallmentPayments")]
public sealed class AddBankLoanInstallmentPayments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BankLoanInstallmentPayments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialBookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BankLoanContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PaymentScheduleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ScheduleLineId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CashAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InterestExpenseAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                JournalEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PrincipalAmount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                InterestAmount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                Amount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                IdempotencyKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                RequestHash = table.Column<string>(type: "char(64)", fixedLength: true, maxLength: 64, nullable: false)
                    .Annotation("SqlServer:IsFixedLength", true),
                ReversedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: true),
                ReversedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ReversalJournalEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ReversalReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                ReversalIdempotencyKey = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                ReversalRequestHash = table.Column<string>(type: "char(64)", fixedLength: true, maxLength: 64, nullable: true)
                    .Annotation("SqlServer:IsFixedLength", true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BankLoanInstallmentPayments", x => x.Id);
                table.UniqueConstraint("AK_BankLoanInstallmentPayments_Book_Id", x => new { x.FinancialBookId, x.Id });
                table.ForeignKey(
                    name: "FK_BankLoanInstallmentPayments_FinancialBooks_FinancialBookId",
                    column: x => x.FinancialBookId,
                    principalTable: "FinancialBooks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BankLoanInstallmentPayments_BankLoanContracts_FinancialBookId_BankLoanContractId",
                    columns: x => new { x.FinancialBookId, x.BankLoanContractId },
                    principalTable: "BankLoanContracts",
                    principalColumns: new[] { "FinancialBookId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BankLoanInstallmentPayments_BankLoanPaymentSchedules_PaymentScheduleId",
                    column: x => x.PaymentScheduleId,
                    principalTable: "BankLoanPaymentSchedules",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BankLoanInstallmentPayments_BankLoanPaymentScheduleLines_ScheduleLineId",
                    column: x => x.ScheduleLineId,
                    principalTable: "BankLoanPaymentScheduleLines",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BankLoanInstallmentPayments_Accounts_FinancialBookId_CashAccountId",
                    columns: x => new { x.FinancialBookId, x.CashAccountId },
                    principalTable: "Accounts",
                    principalColumns: new[] { "FinancialBookId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BankLoanInstallmentPayments_Accounts_FinancialBookId_InterestExpenseAccountId",
                    columns: x => new { x.FinancialBookId, x.InterestExpenseAccountId },
                    principalTable: "Accounts",
                    principalColumns: new[] { "FinancialBookId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BankLoanInstallmentPayments_JournalEntries_FinancialBookId_JournalEntryId",
                    columns: x => new { x.FinancialBookId, x.JournalEntryId },
                    principalTable: "JournalEntries",
                    principalColumns: new[] { "FinancialBookId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BankLoanInstallmentPayments_JournalEntries_FinancialBookId_ReversalJournalEntryId",
                    columns: x => new { x.FinancialBookId, x.ReversalJournalEntryId },
                    principalTable: "JournalEntries",
                    principalColumns: new[] { "FinancialBookId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_BankLoanInstallmentPayments_Amounts_Valid",
                    "[PrincipalAmount] >= 0 AND [InterestAmount] >= 0 AND [Amount] > 0 AND [Amount] = [PrincipalAmount] + [InterestAmount]");
                table.CheckConstraint("CK_BankLoanInstallmentPayments_InterestAccount_Required",
                    "[InterestAmount] = 0 OR [InterestExpenseAccountId] IS NOT NULL");
                table.CheckConstraint("CK_BankLoanInstallmentPayments_IdempotencyMetadata_Valid",
                    "LEN([IdempotencyKey]) BETWEEN 1 AND 128 AND LEN([RequestHash]) = 64");
                table.CheckConstraint("CK_BankLoanInstallmentPayments_ReversalMetadata_Consistent",
                    "([ReversedAt] IS NULL AND [ReversedBy] IS NULL AND [ReversalJournalEntryId] IS NULL AND [ReversalReason] IS NULL AND [ReversalIdempotencyKey] IS NULL AND [ReversalRequestHash] IS NULL) OR ([ReversedAt] IS NOT NULL AND [ReversedBy] IS NOT NULL AND [ReversalJournalEntryId] IS NOT NULL AND [ReversalReason] IS NOT NULL AND [ReversalIdempotencyKey] IS NOT NULL AND [ReversalRequestHash] IS NOT NULL)");
            });

        migrationBuilder.CreateIndex(
            name: "UX_BankLoanInstallmentPayments_Idempotency",
            table: "BankLoanInstallmentPayments",
            columns: new[] { "FinancialBookId", "CreatedBy", "IdempotencyKey" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "UX_BankLoanInstallmentPayments_ReversalIdempotency",
            table: "BankLoanInstallmentPayments",
            columns: new[] { "FinancialBookId", "ReversedBy", "ReversalIdempotencyKey" },
            unique: true,
            filter: "[ReversalIdempotencyKey] IS NOT NULL");
        migrationBuilder.CreateIndex(
            name: "UX_BankLoanInstallmentPayments_JournalEntry",
            table: "BankLoanInstallmentPayments",
            column: "JournalEntryId",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "UX_BankLoanInstallmentPayments_ReversalJournalEntry",
            table: "BankLoanInstallmentPayments",
            column: "ReversalJournalEntryId",
            unique: true,
            filter: "[ReversalJournalEntryId] IS NOT NULL");
        migrationBuilder.CreateIndex(
            name: "IX_BankLoanInstallmentPayments_Contract_Date",
            table: "BankLoanInstallmentPayments",
            columns: new[] { "FinancialBookId", "BankLoanContractId", "PaymentDate", "Id" });
        migrationBuilder.CreateIndex(
            name: "IX_BankLoanInstallmentPayments_Schedule_Line",
            table: "BankLoanInstallmentPayments",
            columns: new[] { "PaymentScheduleId", "ScheduleLineId" });
        migrationBuilder.CreateIndex(
            name: "IX_BankLoanInstallmentPayments_ScheduleLineId",
            table: "BankLoanInstallmentPayments",
            column: "ScheduleLineId");
        migrationBuilder.CreateIndex(
            name: "IX_BankLoanInstallmentPayments_Book_CashAccount",
            table: "BankLoanInstallmentPayments",
            columns: new[] { "FinancialBookId", "CashAccountId" });
        migrationBuilder.CreateIndex(
            name: "IX_BankLoanInstallmentPayments_Book_InterestExpenseAccount",
            table: "BankLoanInstallmentPayments",
            columns: new[] { "FinancialBookId", "InterestExpenseAccountId" });
        migrationBuilder.CreateIndex(
            name: "IX_BankLoanInstallmentPayments_Book_JournalEntry",
            table: "BankLoanInstallmentPayments",
            columns: new[] { "FinancialBookId", "JournalEntryId" });
        migrationBuilder.CreateIndex(
            name: "IX_BankLoanInstallmentPayments_Book_ReversalJournalEntry",
            table: "BankLoanInstallmentPayments",
            columns: new[] { "FinancialBookId", "ReversalJournalEntryId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "BankLoanInstallmentPayments");
    }
}
