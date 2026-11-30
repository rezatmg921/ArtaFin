using ArtaFin.Domain.Common;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Domain.Finance;

public sealed class FinancialPeriodTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid BookId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public void Create_ValidRange_CreatesOpenPeriod()
    {
        var period = FinancialPeriod.Create(Guid.NewGuid(), BookId, " FY 2026 ",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), Now);
        Assert.Equal("FY 2026", period.Name);
        Assert.Equal(FinancialPeriodStatus.Open, period.Status);
        Assert.True(period.Contains(new DateOnly(2026, 6, 1)));
    }

    [Fact]
    public void Create_EndBeforeStart_Throws()
    {
        Assert.Throws<ArgumentException>(() => FinancialPeriod.Create(Guid.NewGuid(), BookId, "Invalid",
            new DateOnly(2026, 12, 31), new DateOnly(2026, 1, 1), Now));
    }

    [Fact]
    public void Close_ThenReopen_RequiresReasonAndRetainsAuditFields()
    {
        var period = FinancialPeriod.Create(Guid.NewGuid(), BookId, "FY 2026",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), Now);
        period.Close(UserId, Now);
        Assert.Equal(FinancialPeriodStatus.Closed, period.Status);
        Assert.Throws<ArgumentException>(() => period.Reopen(UserId, Now.AddMinutes(1), " "));
        period.Reopen(UserId, Now.AddMinutes(1), "Approved correction");
        Assert.Equal(FinancialPeriodStatus.Open, period.Status);
        Assert.Equal("Approved correction", period.ReopenReason);
        Assert.Equal(UserId, period.ClosedByUserId);
        Assert.Equal(UserId, period.ReopenedByUserId);
    }

    [Fact]
    public void Close_AlreadyClosed_ThrowsDomainException()
    {
        var period = FinancialPeriod.Create(Guid.NewGuid(), BookId, "FY 2026",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), Now);
        period.Close(UserId, Now);
        Assert.Throws<DomainException>(() => period.Close(UserId, Now.AddMinutes(1)));
    }

    [Fact]
    public void Overlaps_UsesInclusiveAccountingDates()
    {
        var period = FinancialPeriod.Create(Guid.NewGuid(), BookId, "Q1",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31), Now);
        Assert.True(period.Overlaps(new DateOnly(2026, 3, 31), new DateOnly(2026, 4, 30)));
        Assert.False(period.Overlaps(new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30)));
    }
}
