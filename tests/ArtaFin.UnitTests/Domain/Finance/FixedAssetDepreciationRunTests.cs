using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Domain.Finance;

public sealed class FixedAssetDepreciationRunTests
{
    [Fact]
    public void Create_CapturesPolicyPeriodAndPostedJournalReference()
    {
        var now = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var bookId = Guid.NewGuid();
        var asset = FixedAsset.Create(
            Guid.NewGuid(), bookId, "FA-RUN-01", "Test asset", "Equipment",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1),
            120m, 0m, 12, "EUR", Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), now);
        asset.Capitalize(Guid.NewGuid(), now.AddMinutes(1));

        var policy = FixedAssetDepreciationPolicy.Create(
            Guid.NewGuid(), bookId, 3, new DateOnly(2026, 1, 1),
            DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven);
        var period = Assert.Single(FixedAssetDepreciationSchedule.Calculate(asset, policy));
        var journalEntryId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var run = FixedAssetDepreciationRun.Create(
            Guid.NewGuid(), asset, period, new DateOnly(2026, 2, 28),
            journalEntryId, userId, now.AddDays(1));

        Assert.Equal(bookId, run.FinancialBookId);
        Assert.Equal(asset.Id, run.FixedAssetId);
        Assert.Equal(new DateOnly(2026, 2, 1), run.PeriodStart);
        Assert.Equal(10m, run.Amount);
        Assert.Equal("EUR", run.Currency);
        Assert.Equal(policy.Id, run.PolicyId);
        Assert.Equal(3, run.PolicyVersion);
        Assert.Equal(journalEntryId, run.JournalEntryId);
        Assert.Equal(userId, run.PerformedByUserId);
    }

    [Fact]
    public void Create_RejectsPeriodAmountInAnotherCurrency()
    {
        var now = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var asset = FixedAsset.Create(
            Guid.NewGuid(), Guid.NewGuid(), "FA-RUN-02", "Test asset", "Equipment",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1),
            120m, 0m, 12, "EUR", Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), now);
        asset.Capitalize(Guid.NewGuid(), now.AddMinutes(1));
        var period = new FixedAssetDepreciationPeriod(
            1, new DateOnly(2026, 2, 1), new Money(10m, "USD"), Guid.NewGuid(), 1);

        Assert.Throws<DomainException>(() => FixedAssetDepreciationRun.Create(
            Guid.NewGuid(), asset, period, new DateOnly(2026, 2, 28),
            Guid.NewGuid(), Guid.NewGuid(), now.AddDays(1)));
    }
}
