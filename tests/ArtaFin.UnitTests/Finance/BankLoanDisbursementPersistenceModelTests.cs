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
    [Fact]
    public async Task SaveChangesAsync_WhenDisbursementIsModified_RejectsMutation()
    {
        await using var context = CreateContext();
        var disbursement = CreateDisbursement();
        context.Attach(disbursement);
        context.Entry(disbursement).Property(x => x.Description).CurrentValue = "Changed description";

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => context.SaveChangesAsync());

        Assert.Contains("immutable", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SaveChangesAsync_WhenDisbursementIsDeleted_RejectsDeletion()
    {
        await using var context = CreateContext();
        var disbursement = CreateDisbursement();
        context.Attach(disbursement);
        context.Remove(disbursement);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => context.SaveChangesAsync());

        Assert.Contains("immutable", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static ArtaFinDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ArtaFinDbContext>()
            .UseSqlServer("Server=(local);Database=ArtaFinModelTest;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        return new ArtaFinDbContext(options);
    }

    private static BankLoanDisbursement CreateDisbursement() =>
        BankLoanDisbursement.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            100_000m, "IRR", new DateOnly(2026, 12, 5), "Loan disbursement",
            null, Guid.NewGuid(), DateTimeOffset.UtcNow, "disbursement-test",
            new string('A', 64));

}
