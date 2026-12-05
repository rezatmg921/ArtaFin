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

public sealed class FixedAssetReadApiTests
{
    private const string Issuer = "ArtaFin.FixedAssetReadTests";
    private const string Audience = "ArtaFin.FixedAssetReadTests.Client";
    private const string SigningKey = "fixed-asset-read-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task ListEvents_WithValidRequest_ReturnsAuditHistory()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        var bookId = factory.Asset.FinancialBookId;

        using var response = await client.GetAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{factory.Asset.Id}/events");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<EventResponse[]>();
        Assert.NotNull(payload);
        var item = Assert.Single(payload);
        Assert.Equal("Capitalized", item.EventType);
        Assert.Equal(factory.Asset.CapitalizationJournalEntryId!.Value, item.JournalEntryId);
        Assert.Equal(factory.Asset.Id, factory.EventsHandler.LastQuery!.FixedAssetId);
    }

    [Fact]
    public async Task ListAssets_WithValidQuery_ReturnsPageAndAssetSummary()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        var bookId = Guid.NewGuid();

        using var response = await client.GetAsync(
            $"/api/financial-books/{bookId}/fixed-assets?page=1&pageSize=10&status=Active");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ListResponse>();
        Assert.NotNull(payload);
        Assert.Equal(1, payload.Page);
        Assert.Equal(10, payload.PageSize);
        Assert.False(payload.HasMore);
        var item = Assert.Single(payload.Items);
        Assert.Equal(factory.Asset.Id, item.Id);
        Assert.Equal("FA-READ-001", item.AssetNumber);
        Assert.Equal("Active", item.Status);
        Assert.Equal(bookId, factory.ListHandler.LastQuery!.FinancialBookId);
        Assert.Equal(FixedAssetStatus.Active, factory.ListHandler.LastQuery.Status);
    }

    [Fact]
    public async Task GetAsset_WithExistingId_ReturnsDetail()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        var bookId = factory.Asset.FinancialBookId;

        using var response = await client.GetAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{factory.Asset.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<DetailResponse>();
        Assert.NotNull(payload);
        Assert.Equal(factory.Asset.Id, payload.Id);
        Assert.Equal(factory.Asset.AssetNumber, payload.AssetNumber);
        Assert.Equal(factory.Asset.AcquisitionCost, payload.AcquisitionCost);
        Assert.Equal("Active", payload.Status);
        Assert.Equal(factory.Asset.Id, factory.GetHandler.LastQuery!.FixedAssetId);
    }

    [Fact]
    public async Task GetAsset_WhenNotFound_ReturnsNotFound()
    {
        using var factory = new ApiFactory { ReturnNullForGet = true };
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{factory.Asset.FinancialBookId}/fixed-assets/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private sealed class ApiFactory : WebApplicationFactory<Program>
    {
        public FixedAsset Asset { get; } = CreateAsset();
        public bool ReturnNullForGet { get; set; }
        public StubListHandler ListHandler { get; }
        public StubGetHandler GetHandler { get; }
        public StubEventsHandler EventsHandler { get; }

        public ApiFactory()
        {
            ListHandler = new StubListHandler(Asset);
            GetHandler = new StubGetHandler(Asset, () => ReturnNullForGet);
            EventsHandler = new StubEventsHandler(Asset);
        }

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
                        "Server=localhost;Database=ArtaFin_FixedAssetReadApiTests;User ID=sa;Password=NotUsed_OnlyForHostStartup!;TrustServerCertificate=True"
                }));

            builder.ConfigureTestServices(services =>
            {
                services.UseTestPermissionAuthorization();
                services.RemoveAll<IRequestHandler<ListFixedAssetsQuery, FixedAssetPage>>();
                services.RemoveAll<IRequestHandler<GetFixedAssetQuery, FixedAsset?>>();
                services.RemoveAll<IRequestHandler<ListFixedAssetEventsQuery, IReadOnlyList<FixedAssetEvent>>>();
                services.AddSingleton<IRequestHandler<ListFixedAssetsQuery, FixedAssetPage>>(ListHandler);
                services.AddSingleton<IRequestHandler<GetFixedAssetQuery, FixedAsset?>>(GetHandler);
                services.AddSingleton<IRequestHandler<ListFixedAssetEventsQuery, IReadOnlyList<FixedAssetEvent>>>(EventsHandler);
            });
        }

        public HttpClient CreateAuthenticatedClient()
        {
            var client = CreateClient();
            var token = Services.GetRequiredService<IAccessTokenGenerator>()
                .CreateToken(Guid.NewGuid(), "fixed-asset-read-api-test@artafin.local").Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        private static FixedAsset CreateAsset()
        {
            var bookId = Guid.NewGuid();
            var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
            var asset = FixedAsset.Create(Guid.NewGuid(), bookId, "FA-READ-001", "Equipment",
                "Machinery", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
                100m, 10m, 36, "USD", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), now);
            asset.Capitalize(Guid.NewGuid(), now);
            return asset;
        }
    }

    private sealed class StubEventsHandler(FixedAsset asset) : IRequestHandler<ListFixedAssetEventsQuery, IReadOnlyList<FixedAssetEvent>>
    {
        public ListFixedAssetEventsQuery? LastQuery { get; private set; }
        public Task<IReadOnlyList<FixedAssetEvent>> Handle(
            ListFixedAssetEventsQuery request, CancellationToken cancellationToken)
        {
            LastQuery = request;
            var item = FixedAssetEvent.Create(Guid.NewGuid(), asset, FixedAssetEventType.Capitalized,
                new DateOnly(2026, 1, 1), asset.AcquisitionCost, asset.CapitalizationJournalEntryId!.Value,
                Guid.NewGuid(), new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            return Task.FromResult<IReadOnlyList<FixedAssetEvent>>([item]);
        }
    }

    private sealed class StubListHandler(FixedAsset asset) : IRequestHandler<ListFixedAssetsQuery, FixedAssetPage>
    {
        public ListFixedAssetsQuery? LastQuery { get; private set; }
        public Task<FixedAssetPage> Handle(ListFixedAssetsQuery request, CancellationToken cancellationToken)
        {
            LastQuery = request;
            return Task.FromResult(new FixedAssetPage([asset], false));
        }
    }

    private sealed class StubGetHandler(FixedAsset asset, Func<bool> returnNull)
        : IRequestHandler<GetFixedAssetQuery, FixedAsset?>
    {
        public GetFixedAssetQuery? LastQuery { get; private set; }
        public Task<FixedAsset?> Handle(GetFixedAssetQuery request, CancellationToken cancellationToken)
        {
            LastQuery = request;
            return Task.FromResult<FixedAsset?>(returnNull() ? null : asset);
        }
    }

    private sealed record ListResponse(int Page, int PageSize, bool HasMore, IReadOnlyList<ListItemResponse> Items);
    private sealed record ListItemResponse(Guid Id, string AssetNumber, string Name, string AssetClass,
        DateOnly AcquisitionDate, DateOnly InServiceDate, decimal AcquisitionCost, decimal ResidualValue,
        string Currency, string Status);
    private sealed record EventResponse(Guid Id, string EventType, DateOnly AccountingDate,
        decimal Amount, string Currency, Guid JournalEntryId, Guid PerformedByUserId,
        DateTimeOffset OccurredAt, Guid? CorrectsEventId);
    private sealed record DetailResponse(Guid Id, Guid FinancialBookId, string AssetNumber, string Name,
        string? Description, string? Location, string? Custodian, string AssetClass, DateOnly AcquisitionDate,
        DateOnly InServiceDate, decimal AcquisitionCost, decimal ResidualValue, int UsefulLifeMonths,
        string Currency, Guid CostAccountId, Guid AccumulatedDepreciationAccountId,
        Guid DepreciationExpenseAccountId, Guid? DisposalGainLossAccountId,
        Guid? AccumulatedImpairmentAccountId, Guid? ImpairmentExpenseAccountId, string Status,
        Guid? CapitalizationJournalEntryId, DateTimeOffset CreatedAt, DateTimeOffset? CapitalizedAt);
}
