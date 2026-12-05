using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.PostImpairment;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ArtaFin.UnitTests.Api;

public sealed class FixedAssetImpairmentApiTests
{
    private const string Issuer = "ArtaFin.FixedAssetImpairmentTests";
    private const string Audience = "ArtaFin.FixedAssetImpairmentTests.Client";
    private const string SigningKey = "fixed-asset-impairment-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task PostImpairment_WithoutToken_ReturnsUnauthorized()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/impairment",
            new { recoverableAmount = 50m });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task PostImpairment_WithNegativeRecoverableAmount_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/impairment",
            new { recoverableAmount = -1m });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task PostImpairment_WithValidRequest_ReturnsJournalReference()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/impairment",
            new { recoverableAmount = 70m, accountingDate = "2026-11-30" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ImpairmentResponse>();
        Assert.NotNull(payload);
        Assert.Equal(assetId, payload.FixedAssetId);
        Assert.Equal(70m, payload.RecoverableAmount);
        Assert.Equal(factory.Handler.JournalEntryId, payload.JournalEntryId);
        Assert.Equal(bookId, factory.Handler.LastCommand!.FinancialBookId);
        Assert.Equal(assetId, factory.Handler.LastCommand.FixedAssetId);
        Assert.Equal(70m, factory.Handler.LastCommand.RecoverableAmount);
        Assert.Equal(new DateOnly(2026, 11, 30), factory.Handler.LastCommand.AccountingDate);
    }

    [Fact]
    public async Task PostImpairment_WithInvalidAccountingDate_ReturnsBadRequest()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/impairment",
            new { recoverableAmount = 70m, accountingDate = "not-a-date" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task PostImpairment_WithZeroRecoverableAmount_ReturnsJournalReference()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/impairment",
            new { recoverableAmount = 0m, accountingDate = "2026-11-30" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ImpairmentResponse>();
        Assert.NotNull(payload);
        Assert.Equal(assetId, payload.FixedAssetId);
        Assert.Equal(0m, payload.RecoverableAmount);
        Assert.Equal(factory.Handler.JournalEntryId, payload.JournalEntryId);
        Assert.Equal(0m, factory.Handler.LastCommand!.RecoverableAmount);
    }

    [Fact]
    public async Task PostImpairment_WhenAssetDoesNotExist_ReturnsNotFound()
    {
        using var factory = new ApiFactory();
        factory.Handler.ReturnNotFound = true;
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/impairment",
            new { recoverableAmount = 70m, accountingDate = "2026-11-30" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotNull(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task PostImpairment_WithMalformedJsonBody_ReturnsBadRequest()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/impairment")
        {
            Content = new StringContent("{ \"recoverableAmount\": ", System.Text.Encoding.UTF8, "application/json")
        };

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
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
                        "Server=localhost;Database=ArtaFin_FixedAssetImpairmentApiTests;User ID=sa;Password=NotUsed_OnlyForHostStartup!;TrustServerCertificate=True"
                }));

            builder.ConfigureTestServices(services =>
            {
                services.UseTestPermissionAuthorization();
                services.RemoveAll<IRequestHandler<PostFixedAssetImpairmentCommand, Guid?>>();
                services.AddSingleton<IRequestHandler<PostFixedAssetImpairmentCommand, Guid?>>(Handler);
            });
        }

        public HttpClient CreateAuthenticatedClient()
        {
            var client = CreateClient();
            var token = Services.GetRequiredService<IAccessTokenGenerator>()
                .CreateToken(Guid.NewGuid(), "fixed-asset-impairment-api-test@artafin.local").Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }

    private sealed class StubHandler : IRequestHandler<PostFixedAssetImpairmentCommand, Guid?>
    {
        public Guid JournalEntryId { get; } = Guid.NewGuid();
        public PostFixedAssetImpairmentCommand? LastCommand { get; private set; }
        public bool ReturnNotFound { get; set; }
        public Task<Guid?> Handle(PostFixedAssetImpairmentCommand request, CancellationToken cancellationToken)
        {
            LastCommand = request;
            return Task.FromResult<Guid?>(ReturnNotFound ? null : JournalEntryId);
        }
    }

    private sealed record ImpairmentResponse(Guid FixedAssetId, decimal RecoverableAmount, Guid JournalEntryId);
}
