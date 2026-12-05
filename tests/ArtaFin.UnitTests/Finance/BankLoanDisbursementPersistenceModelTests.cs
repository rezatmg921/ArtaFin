using ArtaFin.Domain.Finance;
using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ArtaFin.UnitTests.Finance;

public sealed class BankLoanDisbursementPersistenceModelTests
{
    [Fact]
    public void Model_MapsDisbursementWithUniqueIdempotencyAndRequiredRelationships()
    {
        var options = new DbContextOptionsBuilder<ArtaFinDbContext>()
            .UseSqlServer("Server=(local);Database=ArtaFinModelTest;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var context = new ArtaFinDbContext(options);
        var entity = context.Model.FindEntityType(typeof(BankLoanDisbursement));

        Assert.NotNull(entity);
        Assert.Equal("BankLoanDisbursements", entity!.GetTableName());
        Assert.Contains(entity.GetIndexes(), x => x.IsUnique && x.GetDatabaseName() == "UX_BankLoanDisbursements_Idempotency");
        Assert.Contains(entity.GetForeignKeys(), x => x.PrincipalEntityType.ClrType == typeof(BankLoanContract));
        Assert.Contains(entity.GetForeignKeys(), x => x.PrincipalEntityType.ClrType == typeof(Account));
        Assert.Contains(entity.GetForeignKeys(), x => x.PrincipalEntityType.ClrType == typeof(JournalEntry));
    }
}
