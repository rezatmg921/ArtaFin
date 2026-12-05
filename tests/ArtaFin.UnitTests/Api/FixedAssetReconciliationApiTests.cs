using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.ReconcileFixedAssets;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ArtaFin.UnitTests.Api;

public sealed class FixedAssetReconciliationApiTests
{
    private const string Issuer = "ArtaFin.FixedAssetReconciliationApiTests";
    private const string Audience = "ArtaFin.FixedAssetReconciliationApiTests.Client";
    private const string SigningKey = "fixed-asset-reconciliation-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task Reconcile_WithValidAsOfDate_ReturnsReport()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        var bookId = Guid.NewGuid();

        using var response = await client.GetAsync(
            $"/api/financial-books/{bookId}/fixed-assets/reconciliation?asOfDate=2026-11-30");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<FixedAssetReconciliationReport>();
        Assert.NotNull(payload);
        Assert.Equal(bookId, payload.FinancialBookId);
        Assert.Equal(new DateOnly(2026, 11, 30), payload.AsOfDate);
        Assert.Equal("USD", payload.Currency);
        Assert.Equal(100m, payload.TotalCost);
        Assert.Equal(20m, payload.TotalAccumulatedDepreciation);
        Assert.Equal(80m, payload.NetBookValue);
        Assert.Equal(5m, payload.TotalAccumulatedImpairment);
        Assert.Equal(bookId, factory.Handler.LastQuery!.FinancialBookId);
        Assert.Equal(new DateOnly(2026, 11, 30), factory.Handler.LastQuery.AsOfDate);
    }

    [Fact]
    public async Task Reconcile_WithoutToken_ReturnsUnauthorized()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/reconciliation?asOfDate=2026-11-30");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(factory.Handler.LastQuery);
    }

    [Fact]
    public async Task Reconcile_WithoutAsOfDate_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/reconciliation");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Handler.LastQuery);
    }

    private sealed class ApiFactory : WebApplicationFactory<Program>
    {
        public StubHandler Handler { get; } = new();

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
                        "Server=localhost;Database=ArtaFin_FixedAssetReconciliationApiTests;User ID=sa;Password=NotUsed_OnlyForHostStartup!;TrustServerCertificate=True"
                }));

            builder.ConfigureTestServices(services =>
            {
                services.UseTestPermissionAuthorization();
                services.RemoveAll<IRequestHandler<FixedAssetReconciliationQuery, FixedAssetReconciliationReport>>();
                services.AddSingleton<IRequestHandler<FixedAssetReconciliationQuery, FixedAssetReconciliationReport>>(Handler);
            });
        }

        public HttpClient CreateAuthenticatedClient()
        {
            var client = CreateClient();
            var token = Services.GetRequiredService<IAccessTokenGenerator>()
                .CreateToken(Guid.NewGuid(), "fixed-asset-reconciliation-api-test@artafin.local").Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }

    private sealed class StubHandler : IRequestHandler<FixedAssetReconciliationQuery, FixedAssetReconciliationReport>
    {
        public FixedAssetReconciliationQuery? LastQuery { get; private set; }

        public Task<FixedAssetReconciliationReport> Handle(
            FixedAssetReconciliationQuery request, CancellationToken cancellationToken)
        {
            LastQuery = request;
            return Task.FromResult(new FixedAssetReconciliationReport(
                request.FinancialBookId, request.AsOfDate, "USD",
                100m, 20m, 80m,
                [], [], 5m));
        }
    }
}
