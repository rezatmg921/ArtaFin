using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Domain.Finance;

public sealed class FixedAssetTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly Guid CostAccountId = Guid.NewGuid();
    private static readonly Guid DepreciationAccountId = Guid.NewGuid();
    private static readonly Guid ExpenseAccountId = Guid.NewGuid();
    private static readonly Guid ImpairmentReserveAccountId = Guid.NewGuid();
    private static readonly Guid ImpairmentExpenseAccountId = Guid.NewGuid();

    private static FixedAsset CreateAsset() => FixedAsset.Create(
        Guid.NewGuid(), BookId, " FA-001 ", " Laptop ", " IT Equipment ",
        new DateOnly(2026, 1, 10), new DateOnly(2026, 2, 1), 1200m, 0m, 36,
        "eur", CostAccountId, DepreciationAccountId, ExpenseAccountId, Now);

    [Fact]
    public void Create_NormalizesIdentityAndStartsAsDraft()
    {
        var asset = CreateAsset();
        Assert.Equal("FA-001", asset.AssetNumber);
        Assert.Equal("Laptop", asset.Name);
        Assert.Equal("EUR", asset.Currency);
        Assert.Equal(FixedAssetStatus.Draft, asset.Status);
    }

    [Fact]
    public void Create_RejectsResidualValueAboveCost()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FixedAsset.Create(
            Guid.NewGuid(), BookId, "FA-002", "Laptop", "IT",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), 100m, 101m, 12,
            "EUR", CostAccountId, DepreciationAccountId, ExpenseAccountId, Now));
    }

    [Fact]
    public void Create_RejectsInServiceDateBeforeAcquisition()
    {
        Assert.Throws<ArgumentException>(() => FixedAsset.Create(
            Guid.NewGuid(), BookId, "FA-003", "Laptop", "IT",
            new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 1), 100m, 0m, 12,
            "EUR", CostAccountId, DepreciationAccountId, ExpenseAccountId, Now));
    }


    [Fact]
    public void Create_StoresDedicatedImpairmentAccountsWhenBothAreProvided()
    {
        var asset = FixedAsset.Create(
            Guid.NewGuid(), BookId, "FA-IMP", "Machine", "Equipment",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), 100m, 5m, 24,
            "USD", CostAccountId, DepreciationAccountId, ExpenseAccountId, Now,
            accumulatedImpairmentAccountId: ImpairmentReserveAccountId,
            impairmentExpenseAccountId: ImpairmentExpenseAccountId);

        Assert.Equal(ImpairmentReserveAccountId, asset.AccumulatedImpairmentAccountId);
        Assert.Equal(ImpairmentExpenseAccountId, asset.ImpairmentExpenseAccountId);
    }

    [Fact]
    public void Create_RejectsOnlyOneDedicatedImpairmentAccount()
    {
        Assert.Throws<ArgumentException>(() => FixedAsset.Create(
            Guid.NewGuid(), BookId, "FA-IMP", "Machine", "Equipment",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), 100m, 5m, 24,
            "USD", CostAccountId, DepreciationAccountId, ExpenseAccountId, Now,
            accumulatedImpairmentAccountId: ImpairmentReserveAccountId));
    }

    [Fact]
    public void Create_RejectsImpairmentAccountReusedForDepreciation()
    {
        Assert.Throws<ArgumentException>(() => FixedAsset.Create(
            Guid.NewGuid(), BookId, "FA-IMP", "Machine", "Equipment",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), 100m, 5m, 24,
            "USD", CostAccountId, DepreciationAccountId, ExpenseAccountId, Now,
            accumulatedImpairmentAccountId: DepreciationAccountId,
            impairmentExpenseAccountId: ImpairmentExpenseAccountId));
    }


    [Fact]
    public void ConfigureImpairmentAccounts_AllowsExistingCapitalizedAssetWithoutImpairment()
    {
        var asset = CreateAsset();
        asset.Capitalize(Guid.NewGuid(), Now.AddMinutes(1));

        asset.ConfigureImpairmentAccounts(ImpairmentReserveAccountId, ImpairmentExpenseAccountId);

        Assert.Equal(ImpairmentReserveAccountId, asset.AccumulatedImpairmentAccountId);
        Assert.Equal(ImpairmentExpenseAccountId, asset.ImpairmentExpenseAccountId);
        Assert.Equal(FixedAssetStatus.Active, asset.Status);
    }

    [Fact]
    public void ConfigureImpairmentAccounts_RejectsAccountAlreadyUsedByAsset()
    {
        var asset = CreateAsset();

        Assert.Throws<ArgumentException>(() =>
            asset.ConfigureImpairmentAccounts(DepreciationAccountId, ImpairmentExpenseAccountId));
    }

    [Fact]
    public void ConfigureImpairmentAccounts_RejectsSameAccountForReserveAndExpense()
    {
        var asset = CreateAsset();
        var sharedAccountId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() =>
            asset.ConfigureImpairmentAccounts(sharedAccountId, sharedAccountId));
    }

    [Fact]
    public void ConfigureImpairmentAccounts_RejectsDisposedAsset()
    {
        var asset = CreateAsset();
        asset.Capitalize(Guid.NewGuid(), Now.AddMinutes(1));
        asset.MarkDisposed();

        Assert.Throws<DomainException>(() =>
            asset.ConfigureImpairmentAccounts(ImpairmentReserveAccountId, ImpairmentExpenseAccountId));
    }

    [Fact]
    public void UpdateDraftMetadata_ChangesOnlyDraftMetadata()
    {
        var asset = CreateAsset();
        asset.UpdateDraftMetadata(" Server ", " IT Hardware ", " New description ", " Floor 2 ", " Finance ");

        Assert.Equal("Server", asset.Name);
        Assert.Equal("IT Hardware", asset.AssetClass);
        Assert.Equal("New description", asset.Description);
        Assert.Equal("Floor 2", asset.Location);
        Assert.Equal("Finance", asset.Custodian);
        Assert.Equal("FA-001", asset.AssetNumber);
        Assert.Equal(1200m, asset.AcquisitionCost);
        Assert.Equal(FixedAssetStatus.Draft, asset.Status);
    }

    [Fact]
    public void UpdateDraftMetadata_RejectsCapitalizedAsset()
    {
        var asset = CreateAsset();
        asset.Capitalize(Guid.NewGuid(), Now.AddMinutes(1));
        Assert.Throws<DomainException>(() => asset.UpdateDraftMetadata("New name", "IT", null, null, null));
    }

    [Fact]
    public void Capitalize_RequiresJournalEntryAndTransitionsOnce()
    {
        var asset = CreateAsset();
        asset.Capitalize(Guid.NewGuid(), Now.AddMinutes(1));
        Assert.Equal(FixedAssetStatus.Active, asset.Status);
        Assert.Throws<DomainException>(() => asset.Capitalize(Guid.NewGuid(), Now.AddMinutes(2)));
    }

    [Fact]
    public void MarkDisposed_RequiresCapitalization()
    {
        var asset = CreateAsset();
        Assert.Throws<DomainException>(() => asset.MarkDisposed());
        asset.Capitalize(Guid.NewGuid(), Now.AddMinutes(1));
        asset.MarkDisposed();
        Assert.Equal(FixedAssetStatus.Disposed, asset.Status);
    }

    [Fact]
    public void Event_UsesAssetBookAndCurrency()
    {
        var asset = CreateAsset();
        var entryId = Guid.NewGuid();
        var item = FixedAssetEvent.Create(Guid.NewGuid(), asset, FixedAssetEventType.Capitalized,
            new DateOnly(2026, 2, 1), 1200m, entryId, Guid.NewGuid(), Now);
        Assert.Equal(BookId, item.FinancialBookId);
        Assert.Equal(asset.Id, item.FixedAssetId);
        Assert.Equal("EUR", item.Currency);
    }
}
