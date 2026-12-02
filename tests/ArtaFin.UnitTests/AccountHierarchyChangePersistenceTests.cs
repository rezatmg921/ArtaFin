using ArtaFin.Domain.Finance;
using ArtaFin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ArtaFin.UnitTests;

public sealed class AccountHierarchyChangePersistenceTests
{
    private static readonly DateTimeOffset OccurredAt =
        new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Model_MapsAuditRecordAsAppendOnlyHistoryWithoutForeignKeys()
    {
        using var context = CreateContext();

        var entityType = context.Model.FindEntityType(typeof(AccountHierarchyChange));

        Assert.NotNull(entityType);
        Assert.Equal("AccountHierarchyChanges", entityType!.GetTableName());
        Assert.Empty(entityType.GetForeignKeys());
        Assert.Equal(AccountHierarchyChange.MaxReasonLength,
            entityType.FindProperty(nameof(AccountHierarchyChange.Reason))!.GetMaxLength());

        var index = Assert.Single(entityType.GetIndexes(), candidate =>
            candidate.Properties.Select(property => property.Name).SequenceEqual(
            [
                nameof(AccountHierarchyChange.FinancialBookId),
                nameof(AccountHierarchyChange.AccountId),
                nameof(AccountHierarchyChange.OccurredAt)
            ]));
        Assert.False(index.IsUnique);
    }

    [Fact]
    public void SaveChanges_RejectsModifiedAuditRecord()
    {
        using var context = CreateContext();
        var change = CreateChange();
        context.AccountHierarchyChanges.Attach(change);
        context.Entry(change).State = EntityState.Modified;

        var exception = Assert.Throws<InvalidOperationException>(() => context.SaveChanges());

        Assert.Contains("append-only", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SaveChanges_RejectsDeletedAuditRecord()
    {
        using var context = CreateContext();
        var change = CreateChange();
        context.AccountHierarchyChanges.Attach(change);
        context.AccountHierarchyChanges.Remove(change);

        var exception = Assert.Throws<InvalidOperationException>(() => context.SaveChanges());

        Assert.Contains("append-only", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsModifiedAuditRecord()
    {
        await using var context = CreateContext();
        var change = CreateChange();
        context.AccountHierarchyChanges.Attach(change);
        context.Entry(change).State = EntityState.Modified;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => context.SaveChangesAsync());

        Assert.Contains("append-only", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsDeletedAuditRecord()
    {
        await using var context = CreateContext();
        var change = CreateChange();
        context.AccountHierarchyChanges.Attach(change);
        context.AccountHierarchyChanges.Remove(change);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => context.SaveChangesAsync());

        Assert.Contains("append-only", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static ArtaFinDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ArtaFinDbContext>()
            .UseSqlServer(
                "Server=(local);Database=ArtaFinModelOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        return new ArtaFinDbContext(options);
    }

    private static AccountHierarchyChange CreateChange() =>
        AccountHierarchyChange.Record(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            Guid.NewGuid(),
            OccurredAt,
            "Test hierarchy change");
}
