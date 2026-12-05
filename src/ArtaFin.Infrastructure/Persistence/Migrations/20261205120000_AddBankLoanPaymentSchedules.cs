using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261205120000_AddBankLoanPaymentSchedules")]
public sealed class AddBankLoanPaymentSchedules : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BankLoanPaymentSchedules",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialBookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BankLoanContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Version = table.Column<int>(type: "int", nullable: false),
                SupersedesScheduleId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false),
                FinalizedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                FinalizedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BankLoanPaymentSchedules", x => x.Id);
                table.ForeignKey(
                    name: "FK_BankLoanPaymentSchedules_FinancialBooks_FinancialBookId",
                    column: x => x.FinancialBookId,
                    principalTable: "FinancialBooks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BankLoanPaymentSchedules_BankLoanContracts_FinancialBookId_BankLoanContractId",
                    columns: x => new { x.FinancialBookId, x.BankLoanContractId },
                    principalTable: "BankLoanContracts",
                    principalColumns: new[] { "FinancialBookId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BankLoanPaymentSchedules_BankLoanPaymentSchedules_SupersedesScheduleId",
                    column: x => x.SupersedesScheduleId,
                    principalTable: "BankLoanPaymentSchedules",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_BankLoanPaymentSchedules_Finalization_Consistent",
                    "([Status] = 1 AND [FinalizedBy] IS NULL AND [FinalizedAt] IS NULL) OR ([Status] IN (2, 3) AND [FinalizedBy] IS NOT NULL AND [FinalizedAt] IS NOT NULL)");
                table.CheckConstraint("CK_BankLoanPaymentSchedules_Status_Valid", "[Status] IN (1, 2, 3)");
                table.CheckConstraint("CK_BankLoanPaymentSchedules_Version_Positive", "[Version] > 0");
                table.CheckConstraint("CK_BankLoanPaymentSchedules_Version_Supersedes",
                    "([Version] = 1 AND [SupersedesScheduleId] IS NULL) OR ([Version] > 1 AND [SupersedesScheduleId] IS NOT NULL)");
            });

        migrationBuilder.CreateTable(
            name: "BankLoanPaymentScheduleLines",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ScheduleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InstallmentNumber = table.Column<int>(type: "int", nullable: false),
                DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                OpeningPrincipalAmount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                TotalPaymentAmount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                PrincipalComponentAmount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                InterestComponentAmount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                ClosingPrincipalAmount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BankLoanPaymentScheduleLines", x => x.Id);
                table.ForeignKey(
                    name: "FK_BankLoanPaymentScheduleLines_BankLoanPaymentSchedules_ScheduleId",
                    column: x => x.ScheduleId,
                    principalTable: "BankLoanPaymentSchedules",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.CheckConstraint("CK_BankLoanPaymentScheduleLines_Amounts_NonNegative",
                    "[OpeningPrincipalAmount] >= 0 AND [TotalPaymentAmount] >= 0 AND [PrincipalComponentAmount] >= 0 AND [InterestComponentAmount] >= 0 AND [ClosingPrincipalAmount] >= 0");
                table.CheckConstraint("CK_BankLoanPaymentScheduleLines_Installment_Positive", "[InstallmentNumber] > 0");
                table.CheckConstraint("CK_BankLoanPaymentScheduleLines_Payment_Reconciles",
                    "[TotalPaymentAmount] = [PrincipalComponentAmount] + [InterestComponentAmount]");
            });

        migrationBuilder.CreateIndex(
            name: "IX_BankLoanPaymentSchedules_SupersedesScheduleId",
            table: "BankLoanPaymentSchedules",
            column: "SupersedesScheduleId");
        migrationBuilder.CreateIndex(
            name: "UX_BankLoanPaymentSchedules_Contract_Version",
            table: "BankLoanPaymentSchedules",
            columns: new[] { "BankLoanContractId", "Version" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_BankLoanPaymentSchedules_Book_Contract_Status",
            table: "BankLoanPaymentSchedules",
            columns: new[] { "FinancialBookId", "BankLoanContractId", "Status" });
        migrationBuilder.CreateIndex(
            name: "UX_BankLoanPaymentScheduleLines_Schedule_Installment",
            table: "BankLoanPaymentScheduleLines",
            columns: new[] { "ScheduleId", "InstallmentNumber" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "UX_BankLoanPaymentScheduleLines_Schedule_DueDate",
            table: "BankLoanPaymentScheduleLines",
            columns: new[] { "ScheduleId", "DueDate" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "BankLoanPaymentScheduleLines");
        migrationBuilder.DropTable(name: "BankLoanPaymentSchedules");
    }
}
