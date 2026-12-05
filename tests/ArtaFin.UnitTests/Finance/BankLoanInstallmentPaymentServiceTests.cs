using ArtaFin.Application.Features.BankLoans;
using ArtaFin.Domain.Finance;
using Xunit;

namespace ArtaFin.UnitTests.Finance;

public sealed class BankLoanInstallmentPaymentServiceTests
{
    [Fact]
    public async Task CreateAsync_WhenIdempotencyKeyIsMissing_RejectsRequest()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), null, 100m, 10m, "IRR",
            new DateOnly(2026, 12, 10), "Installment payment", null,
            " ", CancellationToken.None));
    }

    [Fact]
    public async Task CreateAsync_WhenBothPaymentComponentsAreZero_RejectsRequest()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.CreateAsync(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), null, 0m, 0m, "IRR",
            new DateOnly(2026, 12, 10), "Installment payment", null,
            "loan-payment-001", CancellationToken.None));
    }

    [Fact]
    public async Task CreateAsync_WhenPrincipalIsNegative_RejectsRequest()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.CreateAsync(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), null, -1m, 10m, "IRR",
            new DateOnly(2026, 12, 10), "Installment payment", null,
            "loan-payment-002", CancellationToken.None));
    }

    [Fact]
    public async Task ReverseAsync_WhenReasonIsMissing_RejectsRequest()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(() => service.ReverseAsync(
            Guid.NewGuid(), Guid.NewGuid(), " ", "reversal-001",
            CancellationToken.None));
    }

    [Fact]
    public async Task ReverseAsync_WhenIdempotencyKeyIsMissing_RejectsRequest()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(() => service.ReverseAsync(
            Guid.NewGuid(), Guid.NewGuid(), "Duplicate payment", " ",
            CancellationToken.None));
    }

    [Fact]
    public async Task ReverseAsync_WhenReasonExceedsMaximumLength_RejectsRequest()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(() => service.ReverseAsync(
            Guid.NewGuid(), Guid.NewGuid(),
            new string('R', BankLoanInstallmentPayment.MaxDescriptionLength + 1),
            "reversal-002", CancellationToken.None));
    }

    private static BankLoanInstallmentPaymentService CreateService() =>
        new(null!, null!, null!, null!, null!, null!, null!, null!, null!,
            TimeProvider.System);
}
