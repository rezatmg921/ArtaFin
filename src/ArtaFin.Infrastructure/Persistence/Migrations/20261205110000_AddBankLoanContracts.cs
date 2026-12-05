using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArtaFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ArtaFinDbContext))]
[Migration("20261205110000_AddBankLoanContracts")]
public sealed class AddBankLoanContracts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BankLoanContracts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialBookId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FinancialObligationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ContractNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                DisbursementDate = table.Column<DateOnly>(type: "date", nullable: false),
                PrincipalAmount = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                Currency = table.Column<string>(type: "char(3)", unicode: false, fixedLength: true, maxLength: 3, nullable: false),
                NominalAnnualRate = table.Column<decimal>(type: "decimal(19,10)", precision: 19, scale: 10, nullable: false),
                CalculationConvention = table.Column<byte>(type: "tinyint", nullable: false),
                FirstInstallmentDate = table.Column<DateOnly>(type: "date", nullable: false),
                InstallmentCount = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<byte>(type: "tinyint", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(7)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BankLoanContracts", x => x.Id);
                table.UniqueConstraint("AK_BankLoanContracts_Book_Id", x => new { x.FinancialBookId, x.Id });
                table.ForeignKey(
                    name: "FK_BankLoanContracts_FinancialBooks_FinancialBookId",
                    column: x => x.FinancialBookId,
                    principalTable: "FinancialBooks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_BankLoanContracts_FinancialObligations_FinancialBookId_FinancialObligationId",
                    columns: x => new { x.FinancialBookId, x.FinancialObligationId },
                    principalTable: "FinancialObligations",
                    principalColumns: new[] { "FinancialBookId", "Id" },
                    onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_BankLoanContracts_Principal_Positive", "[PrincipalAmount] > 0");
                table.CheckConstraint("CK_BankLoanContracts_AnnualRate_Valid", "[NominalAnnualRate] BETWEEN 0 AND 999999999.9999999999");
                table.CheckConstraint("CK_BankLoanContracts_InstallmentCount_Valid", "[InstallmentCount] BETWEEN 1 AND 1200");
                table.CheckConstraint("CK_BankLoanContracts_Dates_Valid", "[FirstInstallmentDate] > [DisbursementDate]");
                table.CheckConstraint("CK_BankLoanContracts_Convention_Valid", "[CalculationConvention] IN (1)");
                table.CheckConstraint("CK_BankLoanContracts_Status_Valid", "[Status] IN (1, 2, 3)");
            });

        migrationBuilder.CreateIndex(
            name: "UX_BankLoanContracts_Book_ContractNumber",
            table: "BankLoanContracts",
            columns: new[] { "FinancialBookId", "ContractNumber" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_BankLoanContracts_Book_Status_DisbursementDate",
            table: "BankLoanContracts",
            columns: new[] { "FinancialBookId", "Status", "DisbursementDate" });
        migrationBuilder.CreateIndex(
            name: "UX_BankLoanContracts_Book_Obligation",
            table: "BankLoanContracts",
            columns: new[] { "FinancialBookId", "FinancialObligationId" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "BankLoanContracts");
    }
}
