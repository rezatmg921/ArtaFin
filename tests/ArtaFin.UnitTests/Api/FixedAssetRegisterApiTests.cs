using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArtaFin.Application.Abstractions.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ArtaFin.UnitTests.Api;

public sealed class FixedAssetRegisterApiTests
{
    private const string Issuer = "ArtaFin.FixedAssetRegisterTests";
    private const string Audience = "ArtaFin.FixedAssetRegisterTests.Client";
    private const string SigningKey = "fixed-asset-register-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task CreateAsset_WithoutAuthentication_ReturnsUnauthorized()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets",
            ValidRequest());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreateAsset_WithInvalidRequiredFields_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets",
            new
            {
                assetNumber = "",
                name = "",
                assetClass = "",
                acquisitionDate = "2026-01-01",
                inServiceDate = "2026-01-01",
                acquisitionCost = 0m,
                residualValue = 0m,
                usefulLifeMonths = 0,
                currency = "USD",
                costAccountId = Guid.NewGuid(),
                accumulatedDepreciationAccountId = Guid.NewGuid(),
                depreciationExpenseAccountId = Guid.NewGuid()
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemResponse>();
        Assert.NotNull(problem);
        Assert.Contains("assetNumber", problem.Errors.Keys);
        Assert.Contains("acquisitionCost", problem.Errors.Keys);
        Assert.Contains("usefulLifeMonths", problem.Errors.Keys);
    }

    [Fact]
    public async Task ConfigureImpairmentAccounts_WhenAccountIdsAreMissing_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PutAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/impairment-accounts",
            new { accumulatedImpairmentAccountId = Guid.Empty, impairmentExpenseAccountId = Guid.Empty });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpdateDraft_WithMissingName_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PutAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}",
            new { name = "", assetClass = "Machinery" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Reconciliation_WithDefaultAsOfDate_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/reconciliation?asOfDate=0001-01-01");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ListAssets_WithInvalidPageSize_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets?page=1&pageSize=101");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static object ValidRequest() => new
    {
        assetNumber = "FA-001",
        name = "Equipment",
        assetClass = "Machinery",
        acquisitionDate = "2026-01-01",
        inServiceDate = "2026-01-01",
        acquisitionCost = 100m,
        residualValue = 10m,
        usefulLifeMonths = 36,
        currency = "USD",
        costAccountId = Guid.NewGuid(),
        accumulatedDepreciationAccountId = Guid.NewGuid(),
        depreciationExpenseAccountId = Guid.NewGuid()
    };

    private sealed class ApiFactory : WebApplicationFactory<Program>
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
                        "Server=localhost;Database=ArtaFin_FixedAssetRegisterApiTests;User ID=sa;Password=NotUsed_OnlyForHostStartup!;TrustServerCertificate=True"
                }));
            builder.ConfigureTestServices(services => services.UseTestPermissionAuthorization());
        }

        public HttpClient CreateAuthenticatedClient()
        {
            var client = CreateClient();
            var token = Services.GetRequiredService<IAccessTokenGenerator>()
                .CreateToken(Guid.NewGuid(), "fixed-asset-register-api-test@artafin.local").Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }

    private sealed record ValidationProblemResponse(Dictionary<string, string[]> Errors);
}
