using ArtaFin.Domain.Finance;
using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ArtaFin.UnitTests;

public sealed class AccountPersistenceModelTests
{
    [Fact]
    public void AccountParentRelationship_IsScopedToSameFinancialBook_AndRestrictsDelete()
    {
        var options = new DbContextOptionsBuilder<ArtaFinDbContext>()
            .UseSqlServer("Server=(local);Database=ArtaFinModelOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var context = new ArtaFinDbContext(options);

        var accountType = context.Model.FindEntityType(typeof(Account));
        Assert.NotNull(accountType);
        var parentForeignKey = Assert.Single(accountType!.GetForeignKeys(),
            foreignKey => foreignKey.PrincipalEntityType.ClrType == typeof(Account));

        Assert.Equal(new[] { nameof(Account.FinancialBookId), nameof(Account.ParentAccountId) },
            parentForeignKey.Properties.Select(property => property.Name));
        Assert.Equal(new[] { nameof(Account.FinancialBookId), nameof(Account.Id) },
            parentForeignKey.PrincipalKey.Properties.Select(property => property.Name));
        Assert.Equal(DeleteBehavior.Restrict, parentForeignKey.DeleteBehavior);
        Assert.False(parentForeignKey.IsRequired);
    }
}