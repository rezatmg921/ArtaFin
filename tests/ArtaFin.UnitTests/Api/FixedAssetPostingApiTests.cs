using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArtaFin.Application.Abstractions.Persistence;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.DisposeFixedAsset;
using ArtaFin.Application.Features.FixedAssets.PostDepreciation;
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

public sealed class FixedAssetPostingApiTests
{
    private const string Issuer = "ArtaFin.FixedAssetPostingTests";
    private const string Audience = "ArtaFin.FixedAssetPostingTests.Client";
    private const string SigningKey = "fixed-asset-posting-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task ListDepreciationRuns_WithValidRequest_ReturnsHistory()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();

        using var response = await client.GetAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/depreciation-runs");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<DepreciationRunResponse[]>();
        Assert.NotNull(payload);
        Assert.Empty(payload);
        Assert.Equal(bookId, factory.RunList.LastQuery!.FinancialBookId);
        Assert.Equal(assetId, factory.RunList.LastQuery.FixedAssetId);
    }

    [Fact]
    public async Task PostDepreciation_WithoutToken_ReturnsUnauthorized()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/depreciation-runs",
            new { periodStart = "2026-01-01" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(factory.Depreciation.LastCommand);
    }

    [Fact]
    public async Task PostDepreciation_WithNonFirstOfMonth_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/depreciation-runs",
            new { periodStart = "2026-01-02" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Depreciation.LastCommand);
    }

    [Fact]
    public async Task PostDepreciation_WithValidRequest_ReturnsJournalReference()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/depreciation-runs",
            new { periodStart = "2026-01-01", accountingDate = "2026-01-31" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<DepreciationResponse>();
        Assert.NotNull(payload);
        Assert.Equal(assetId, payload.FixedAssetId);
        Assert.Equal(new DateOnly(2026, 1, 1), payload.PeriodStart);
        Assert.Equal(factory.Depreciation.JournalEntryId, payload.JournalEntryId);
        Assert.Equal(bookId, factory.Depreciation.LastCommand!.FinancialBookId);
        Assert.Equal(assetId, factory.Depreciation.LastCommand.FixedAssetId);
    }

    [Fact]
    public async Task PostDepreciation_WhenNoDepreciationIsRequired_ReturnsNoContent()
    {
        using var factory = new ApiFactory();
        factory.Depreciation.ReturnNoContent = true;
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/depreciation-runs",
            new { periodStart = "2026-01-01", accountingDate = "2026-01-31" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.NotNull(factory.Depreciation.LastCommand);
    }

    [Fact]
    public async Task Dispose_WithPositiveProceedsAndNoProceedsAccount_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/disposal",
            new { proceedsAmount = 25m });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Disposal.LastCommand);
    }

    [Fact]
    public async Task Dispose_WithValidRequest_ReturnsJournalReference()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var proceedsAccountId = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/disposal",
            new { proceedsAmount = 25m, proceedsAccountId, accountingDate = "2026-11-30" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<DisposalResponse>();
        Assert.NotNull(payload);
        Assert.Equal(assetId, payload.FixedAssetId);
        Assert.Equal(factory.Disposal.JournalEntryId, payload.JournalEntryId);
        Assert.Equal(bookId, factory.Disposal.LastCommand!.FinancialBookId);
        Assert.Equal(assetId, factory.Disposal.LastCommand.FixedAssetId);
        Assert.Equal(25m, factory.Disposal.LastCommand.ProceedsAmount);
        Assert.Equal(proceedsAccountId, factory.Disposal.LastCommand.ProceedsAccountId);
    }

    private sealed class ApiFactory : WebApplicationFactory<Program>
    {
        public StubDepreciationHandler Depreciation { get; } = new();
        public StubDisposalHandler Disposal { get; } = new();
        public StubRunListHandler RunList { get; } = new();
        public StubGetAssetHandler GetAsset { get; } = new();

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
                        "Server=localhost;Database=ArtaFin_FixedAssetPostingApiTests;User ID=sa;Password=NotUsed_OnlyForHostStartup!;TrustServerCertificate=True"
                }));

            builder.ConfigureTestServices(services =>
            {
                services.UseTestPermissionAuthorization();
                services.RemoveAll<IRequestHandler<PostFixedAssetDepreciationCommand, Guid?>>();
                services.RemoveAll<IRequestHandler<DisposeFixedAssetCommand, Guid?>>();
                services.RemoveAll<IRequestHandler<ListFixedAssetDepreciationRunsQuery, IReadOnlyList<FixedAssetDepreciationRun>>>();
                services.RemoveAll<IRequestHandler<GetFixedAssetQuery, FixedAsset?>>();
                services.RemoveAll<IFixedAssetRepository>();
                services.AddSingleton<IFixedAssetRepository>(new StubFixedAssetRepository());
                services.AddSingleton<IRequestHandler<GetFixedAssetQuery, FixedAsset?>>(GetAsset);
                services.AddSingleton<IRequestHandler<PostFixedAssetDepreciationCommand, Guid?>>(Depreciation);
                services.AddSingleton<IRequestHandler<DisposeFixedAssetCommand, Guid?>>(Disposal);
                services.AddSingleton<IRequestHandler<ListFixedAssetDepreciationRunsQuery, IReadOnlyList<FixedAssetDepreciationRun>>>(RunList);
            });
        }

        public HttpClient CreateAuthenticatedClient()
        {
            var client = CreateClient();
            var token = Services.GetRequiredService<IAccessTokenGenerator>()
                .CreateToken(Guid.NewGuid(), "fixed-asset-posting-api-test@artafin.local").Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }

    private sealed class StubDepreciationHandler : IRequestHandler<PostFixedAssetDepreciationCommand, Guid?>
    {
        public Guid JournalEntryId { get; } = Guid.NewGuid();
        public PostFixedAssetDepreciationCommand? LastCommand { get; private set; }
        public bool ReturnNoContent { get; set; }
        public Task<Guid?> Handle(PostFixedAssetDepreciationCommand request, CancellationToken cancellationToken)
        {
            LastCommand = request;
            return Task.FromResult<Guid?>(ReturnNoContent ? null : JournalEntryId);
        }
    }

    private sealed class StubDisposalHandler : IRequestHandler<DisposeFixedAssetCommand, Guid?>
    {
        public Guid JournalEntryId { get; } = Guid.NewGuid();
        public DisposeFixedAssetCommand? LastCommand { get; private set; }
        public Task<Guid?> Handle(DisposeFixedAssetCommand request, CancellationToken cancellationToken)
        {
            LastCommand = request;
            return Task.FromResult<Guid?>(JournalEntryId);
        }
    }

    private sealed class StubFixedAssetRepository : IFixedAssetRepository
    {
        public Task<bool> ExistsByAssetNumberAsync(Guid financialBookId, string assetNumber, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task AddAsync(FixedAsset asset, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task AddEventAsync(FixedAssetEvent assetEvent, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<FixedAsset?> GetByIdAsync(Guid financialBookId, Guid assetId, CancellationToken cancellationToken) =>
            Task.FromResult<FixedAsset?>(CreateAsset());

        public Task<FixedAsset?> GetForUpdateAsync(Guid financialBookId, Guid assetId, CancellationToken cancellationToken) =>
            Task.FromResult<FixedAsset?>(CreateAsset());

        public Task<IReadOnlyList<FixedAsset>> ListAsync(
            Guid financialBookId, FixedAssetStatus? status, int skip, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FixedAsset>>([]);
        
        private static FixedAsset CreateAsset()
        {
            var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
            var asset = FixedAsset.Create(Guid.NewGuid(), Guid.NewGuid(), "FA-POST-API-REPO", "Equipment",
                "Machinery", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
                100m, 10m, 36, "USD", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), now);
            asset.Capitalize(Guid.NewGuid(), now);
            return asset;
        }
    }

    private sealed class StubGetAssetHandler : IRequestHandler<GetFixedAssetQuery, FixedAsset?>
    {
        private readonly FixedAsset _asset = CreateAsset();
        public Task<FixedAsset?> Handle(GetFixedAssetQuery request, CancellationToken cancellationToken) =>
            Task.FromResult<FixedAsset?>(_asset);

        private static FixedAsset CreateAsset()
        {
            var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
            var asset = FixedAsset.Create(Guid.NewGuid(), Guid.NewGuid(), "FA-POST-API", "Equipment",
                "Machinery", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1),
                100m, 10m, 36, "USD", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), now);
            asset.Capitalize(Guid.NewGuid(), now);
            return asset;
        }
    }

    private sealed class StubRunListHandler : IRequestHandler<ListFixedAssetDepreciationRunsQuery, IReadOnlyList<FixedAssetDepreciationRun>>
    {
        public ListFixedAssetDepreciationRunsQuery? LastQuery { get; private set; }
        public Task<IReadOnlyList<FixedAssetDepreciationRun>> Handle(
            ListFixedAssetDepreciationRunsQuery request, CancellationToken cancellationToken)
        {
            LastQuery = request;
            return Task.FromResult<IReadOnlyList<FixedAssetDepreciationRun>>([]);
        }
    }

    private sealed record DepreciationResponse(Guid FixedAssetId, DateOnly PeriodStart, Guid JournalEntryId);
    private sealed record DisposalResponse(Guid FixedAssetId, Guid JournalEntryId);
    private sealed record DepreciationRunResponse(Guid Id, Guid FixedAssetId, DateOnly PeriodStart,
        decimal Amount, string Currency, int PolicyVersion, DateOnly AccountingDate,
        Guid JournalEntryId, DateTimeOffset PostedAt);
}
