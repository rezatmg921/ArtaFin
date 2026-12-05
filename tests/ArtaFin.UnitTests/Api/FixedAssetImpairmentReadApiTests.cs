using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.ReadFixedAssets;
using ArtaFin.Domain.Finance;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ArtaFin.UnitTests.Api;

public sealed class FixedAssetImpairmentReadApiTests
{
    private const string Issuer = "ArtaFin.FixedAssetImpairmentReadTests";
    private const string Audience = "ArtaFin.FixedAssetImpairmentReadTests.Client";
    private const string SigningKey = "fixed-asset-impairment-read-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task GetImpairmentStatus_ReturnsCumulativeLossReversalAndNetBalance()
    {
        var bookId = Guid.NewGuid();
        var asset = CreateAsset(bookId);
        using var factory = new ApiFactory(asset, CreateEvents(asset));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{asset.Id}/impairment");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ImpairmentStatusResponse>();
        Assert.NotNull(payload);
        Assert.Equal(asset.Id, payload.FixedAssetId);
        Assert.Equal("USD", payload.Currency);
        Assert.Equal(50m, payload.TotalImpairmentAmount);
        Assert.Equal(10m, payload.TotalReversalAmount);
        Assert.Equal(40m, payload.NetImpairmentAmount);
    }

    [Fact]
    public async Task ListImpairmentEvents_ReturnsOnlyImpairmentAndReversalEvents()
    {
        var bookId = Guid.NewGuid();
        var asset = CreateAsset(bookId);
        using var factory = new ApiFactory(asset, CreateEvents(asset));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{asset.Id}/impairment-events");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ImpairmentEventResponse[]>();
        Assert.NotNull(payload);
        Assert.Equal(2, payload.Length);
        Assert.Equal(
            new[] { nameof(FixedAssetEventType.ImpairmentPosted), nameof(FixedAssetEventType.ImpairmentReversed) },
            payload.Select(item => item.EventType).ToArray());
        Assert.Equal(new[] { 50m, 10m }, payload.Select(item => item.Amount).ToArray());
    }

    [Fact]
    public async Task GetImpairmentStatus_WhenAssetDoesNotExist_ReturnsNotFound()
    {
        var bookId = Guid.NewGuid();
        using var factory = new ApiFactory(null, []);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{Guid.NewGuid()}/impairment");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetImpairmentStatus_WhenNoImpairmentEvents_ReturnsZeroBalances()
    {
        var bookId = Guid.NewGuid();
        var asset = CreateAsset(bookId);
        using var factory = new ApiFactory(asset, []);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{asset.Id}/impairment");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ImpairmentStatusResponse>();
        Assert.NotNull(payload);
        Assert.Equal(0m, payload.TotalImpairmentAmount);
        Assert.Equal(0m, payload.TotalReversalAmount);
        Assert.Equal(0m, payload.NetImpairmentAmount);
    }

    [Fact]
    public async Task ListImpairmentEvents_WhenNoImpairmentEvents_ReturnsEmptyArray()
    {
        var bookId = Guid.NewGuid();
        var asset = CreateAsset(bookId);
        using var factory = new ApiFactory(asset, []);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{asset.Id}/impairment-events");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ImpairmentEventResponse[]>();
        Assert.NotNull(payload);
        Assert.Empty(payload);
    }

    [Fact]
    public async Task ListImpairmentEvents_WhenAssetDoesNotExist_ReturnsNotFound()
    {
        var bookId = Guid.NewGuid();
        using var factory = new ApiFactory(null, []);
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{Guid.NewGuid()}/impairment-events");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("impairment")]
    [InlineData("impairment-events")]
    public async Task ImpairmentReadEndpoints_WhenAssetBelongsToDifferentBook_ReturnNotFound(string endpoint)
    {
        var asset = CreateAsset(Guid.NewGuid());
        var requestedBookId = Guid.NewGuid();
        using var factory = new ApiFactory(asset, CreateEvents(asset));
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{requestedBookId}/fixed-assets/{asset.Id}/{endpoint}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("impairment")]
    [InlineData("impairment-events")]
    public async Task ImpairmentReadEndpoints_WithoutToken_ReturnUnauthorized(string endpoint)
    {
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        using var factory = new ApiFactory(null, []);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/{endpoint}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static FixedAsset CreateAsset(Guid bookId) =>
        FixedAsset.Create(
            Guid.NewGuid(), bookId, "FA-IMPAIR-01", "Test asset", "Equipment",
            new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), 1000m, 0m, 60, "USD",
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow,
            accumulatedImpairmentAccountId: Guid.NewGuid(),
            impairmentExpenseAccountId: Guid.NewGuid());

    private static IReadOnlyList<FixedAssetEvent> CreateEvents(FixedAsset asset)
    {
        var userId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow;
        return
        [
            FixedAssetEvent.Create(Guid.NewGuid(), asset, FixedAssetEventType.ImpairmentPosted,
                new DateOnly(2026, 11, 29), 50m, Guid.NewGuid(), userId, occurredAt),
            FixedAssetEvent.Create(Guid.NewGuid(), asset, FixedAssetEventType.ImpairmentReversed,
                new DateOnly(2026, 11, 30), 10m, Guid.NewGuid(), userId, occurredAt.AddMinutes(1)),
            FixedAssetEvent.Create(Guid.NewGuid(), asset, FixedAssetEventType.DepreciationPosted,
                new DateOnly(2026, 12, 1), 5m, Guid.NewGuid(), userId, occurredAt.AddMinutes(2))
        ];
    }

    private sealed class ApiFactory(FixedAsset? asset, IReadOnlyList<FixedAssetEvent> events)
        : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Authentication:Jwt:Issuer"] = Issuer,
                    ["Authentication:Jwt:Audience"] = Audience,
                    ["Authentication:Jwt:SigningKey"] = SigningKey,
                    ["Authentication:Jwt:AccessTokenMinutes"] = "15",
                    ["ConnectionStrings:ArtaFin"] =
                        "Server=localhost;Database=ArtaFin_FixedAssetImpairmentReadApiTests;User ID=sa;Password=NotUsed_OnlyForHostStartup!;TrustServerCertificate=True"
                }));

            builder.ConfigureTestServices(services =>
            {
                services.UseTestPermissionAuthorization();
                services.RemoveAll<IRequestHandler<GetFixedAssetQuery, FixedAsset?>>();
                services.AddSingleton<IRequestHandler<GetFixedAssetQuery, FixedAsset?>>(
                    new GetAssetHandler(asset));
                services.RemoveAll<IRequestHandler<ListFixedAssetEventsQuery, IReadOnlyList<FixedAssetEvent>>>();
                services.AddSingleton<IRequestHandler<ListFixedAssetEventsQuery, IReadOnlyList<FixedAssetEvent>>>(
                    new ListEventsHandler(events));
            });
        }

        public HttpClient CreateAuthenticatedClient()
        {
            var client = CreateClient();
            var token = Services.GetRequiredService<IAccessTokenGenerator>()
                .CreateToken(Guid.NewGuid(), "fixed-asset-impairment-read-api-test@artafin.local").Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }

    private sealed class GetAssetHandler(FixedAsset? asset)
        : IRequestHandler<GetFixedAssetQuery, FixedAsset?>
    {
        public Task<FixedAsset?> Handle(GetFixedAssetQuery request, CancellationToken cancellationToken) =>
            Task.FromResult(asset is not null &&
                asset.FinancialBookId == request.FinancialBookId &&
                asset.Id == request.FixedAssetId ? asset : null);
    }

    private sealed class ListEventsHandler(IReadOnlyList<FixedAssetEvent> events)
        : IRequestHandler<ListFixedAssetEventsQuery, IReadOnlyList<FixedAssetEvent>>
    {
        public Task<IReadOnlyList<FixedAssetEvent>> Handle(
            ListFixedAssetEventsQuery request, CancellationToken cancellationToken) =>
            Task.FromResult(events);
    }

    private sealed record ImpairmentStatusResponse(
        Guid FixedAssetId, string Currency, decimal TotalImpairmentAmount,
        decimal TotalReversalAmount, decimal NetImpairmentAmount);

    private sealed record ImpairmentEventResponse(
        Guid Id, string EventType, DateOnly AccountingDate, decimal Amount, string Currency,
        Guid JournalEntryId, Guid PerformedByUserId, DateTimeOffset OccurredAt, Guid? CorrectsEventId);
}
