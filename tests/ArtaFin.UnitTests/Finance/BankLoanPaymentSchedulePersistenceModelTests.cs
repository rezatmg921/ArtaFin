using ArtaFin.Domain.Finance;
using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ArtaFin.UnitTests.Finance;

public sealed class BankLoanPaymentSchedulePersistenceModelTests
{
    [Fact]
    public void Model_MapsVersionedSchedulesAndPrincipalInterestInstallmentRows()
    {
        var options = new DbContextOptionsBuilder<ArtaFinDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=ArtaFinBankLoanScheduleModelOnly;Trusted_Connection=True;")
            .Options;

        using var context = new ArtaFinDbContext(options);
        var schedule = context.Model.FindEntityType(typeof(BankLoanPaymentSchedule));
        var installment = context.Model.FindEntityType(typeof(BankLoanPaymentScheduleLine));
        var contract = context.Model.FindEntityType(typeof(BankLoanContract));

        Assert.NotNull(schedule);
        Assert.NotNull(installment);
        Assert.NotNull(contract);
        Assert.Equal("BankLoanPaymentSchedules", schedule!.GetTableName());
        Assert.Equal("BankLoanPaymentScheduleLines", installment!.GetTableName());

        Assert.Contains(schedule.GetIndexes(), index =>
            index.IsUnique &&
            index.GetDatabaseName() == "UX_BankLoanPaymentSchedules_Contract_Version");
        Assert.Contains(installment.GetIndexes(), index =>
            index.IsUnique &&
            index.GetDatabaseName() == "UX_BankLoanPaymentScheduleLines_Schedule_Installment");

        var principalAmount = installment.FindProperty(nameof(BankLoanPaymentScheduleLine.PrincipalComponentAmount));
        var interestAmount = installment.FindProperty(nameof(BankLoanPaymentScheduleLine.InterestComponentAmount));
        Assert.Equal(19, principalAmount!.GetPrecision());
        Assert.Equal(4, principalAmount.GetScale());
        Assert.Equal(19, interestAmount!.GetPrecision());
        Assert.Equal(4, interestAmount.GetScale());

        var contractForeignKey = Assert.Single(
            schedule.GetForeignKeys(),
            foreignKey => foreignKey.PrincipalEntityType.ClrType == typeof(BankLoanContract));
        Assert.Equal(
            new[] { nameof(BankLoanPaymentSchedule.FinancialBookId), nameof(BankLoanPaymentSchedule.BankLoanContractId) },
            contractForeignKey.Properties.Select(property => property.Name));
        Assert.Equal(
            new[] { nameof(BankLoanContract.FinancialBookId), nameof(BankLoanContract.Id) },
            contractForeignKey.PrincipalKey.Properties.Select(property => property.Name));
        Assert.Equal(DeleteBehavior.Restrict, contractForeignKey.DeleteBehavior);

        var installmentsNavigation = schedule.FindNavigation(nameof(BankLoanPaymentSchedule.Installments));
        Assert.NotNull(installmentsNavigation);
        Assert.Equal(typeof(BankLoanPaymentScheduleLine), installmentsNavigation!.TargetEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Cascade, installmentsNavigation.ForeignKey.DeleteBehavior);
    }
}
