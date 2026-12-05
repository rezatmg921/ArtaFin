using ArtaFin.Domain.Finance;
using ArtaFin.Domain.Obligations;
using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace ArtaFin.UnitTests.Finance;

public sealed class BankLoanContractPersistenceModelTests
{
    [Fact]
    public void Model_MapsContractPrincipalAndBookScopedObligationRelationship()
    {
        var options = new DbContextOptionsBuilder<ArtaFinDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=ArtaFinBankLoanModelOnly;Trusted_Connection=True;")
            .Options;

        using var context = new ArtaFinDbContext(options);
        var entity = context.Model.FindEntityType(typeof(BankLoanContract));

        Assert.NotNull(entity);
        Assert.Equal("BankLoanContracts", entity!.GetTableName());

        var table = StoreObjectIdentifier.Table("BankLoanContracts", null);
        Assert.Equal("PrincipalAmount",
            entity.FindProperty(nameof(BankLoanContract.PrincipalAmount))!.GetColumnName(table));
        Assert.Equal("Currency",
            entity.FindProperty(nameof(BankLoanContract.PrincipalCurrency))!.GetColumnName(table));
        Assert.Equal(19, entity.FindProperty(nameof(BankLoanContract.PrincipalAmount))!.GetPrecision());
        Assert.Equal(4, entity.FindProperty(nameof(BankLoanContract.PrincipalAmount))!.GetScale());

        var obligationForeignKey = Assert.Single(
            entity.GetForeignKeys(),
            foreignKey => foreignKey.PrincipalEntityType.ClrType == typeof(FinancialObligation));
        Assert.Equal(
            new[] { nameof(BankLoanContract.FinancialBookId), nameof(BankLoanContract.FinancialObligationId) },
            obligationForeignKey.Properties.Select(property => property.Name));
        Assert.Equal(
            new[] { nameof(FinancialObligation.FinancialBookId), nameof(FinancialObligation.Id) },
            obligationForeignKey.PrincipalKey.Properties.Select(property => property.Name));
        Assert.Equal(DeleteBehavior.Restrict, obligationForeignKey.DeleteBehavior);

        Assert.Contains(entity.GetIndexes(), index =>
            index.IsUnique &&
            index.GetDatabaseName() == "UX_BankLoanContracts_Book_ContractNumber");
        Assert.Contains(entity.GetIndexes(), index =>
            index.IsUnique &&
            index.GetDatabaseName() == "UX_BankLoanContracts_Book_Obligation");
    }
}
