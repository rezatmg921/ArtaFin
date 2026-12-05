using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.ReverseImpairment;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ArtaFin.UnitTests.Api;

public sealed class FixedAssetImpairmentReversalApiTests
{
    private const string Issuer = "ArtaFin.FixedAssetReversalTests";
    private const string Audience = "ArtaFin.FixedAssetReversalTests.Client";
    private const string SigningKey = "fixed-asset-reversal-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task ReverseImpairment_WithoutAccessToken_ReturnsUnauthorized()
    {
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        using var factory = new ApiFactory(Guid.NewGuid());
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/impairment-reversal",
            new { recoverableAmount = 70m, accountingDate = "2026-11-30" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task ReverseImpairment_WithValidRequest_ReturnsJournalReference()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var journalEntryId = Guid.NewGuid();
        using var factory = new ApiFactory(journalEntryId);
        using var client = CreateAuthenticatedClient(factory, ownerId);

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/impairment-reversal",
            new { recoverableAmount = 70m, accountingDate = "2026-11-30" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ReversalResponse>();
        Assert.NotNull(payload);
        Assert.Equal(assetId, payload.FixedAssetId);
        Assert.Equal(70m, payload.RecoverableAmount);
        Assert.Equal(journalEntryId, payload.JournalEntryId);
        Assert.Equal(bookId, factory.Handler.LastCommand!.FinancialBookId);
        Assert.Equal(assetId, factory.Handler.LastCommand.FixedAssetId);
        Assert.Equal(70m, factory.Handler.LastCommand.RecoverableAmount);
        Assert.Equal(new DateOnly(2026, 11, 30), factory.Handler.LastCommand.AccountingDate);
    }

    [Fact]
    public async Task ReverseImpairment_WithNegativeRecoverableAmount_ReturnsValidationProblem()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        using var factory = new ApiFactory(Guid.NewGuid());
        using var client = CreateAuthenticatedClient(factory, ownerId);

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/impairment-reversal",
            new { recoverableAmount = -1m });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task ReverseImpairment_WithMalformedJsonBody_ReturnsBadRequest()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        using var factory = new ApiFactory(Guid.NewGuid());
        using var client = CreateAuthenticatedClient(factory, ownerId);
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/impairment-reversal")
        {
            Content = new StringContent("{ \"recoverableAmount\": ", System.Text.Encoding.UTF8, "application/json")
        };

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task ReverseImpairment_WithInvalidAccountingDate_ReturnsBadRequest()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        using var factory = new ApiFactory(Guid.NewGuid());
        using var client = CreateAuthenticatedClient(factory, ownerId);

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/impairment-reversal",
            new { recoverableAmount = 70m, accountingDate = "not-a-date" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task ReverseImpairment_WithZeroRecoverableAmount_ReturnsJournalReference()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var journalEntryId = Guid.NewGuid();
        using var factory = new ApiFactory(journalEntryId);
        using var client = CreateAuthenticatedClient(factory, ownerId);

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/impairment-reversal",
            new { recoverableAmount = 0m, accountingDate = "2026-11-30" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ReversalResponse>();
        Assert.NotNull(payload);
        Assert.Equal(assetId, payload.FixedAssetId);
        Assert.Equal(0m, payload.RecoverableAmount);
        Assert.Equal(journalEntryId, payload.JournalEntryId);
        Assert.Equal(0m, factory.Handler.LastCommand!.RecoverableAmount);
    }

    [Fact]
    public async Task ReverseImpairment_WhenAssetDoesNotExist_ReturnsNotFound()
    {
        var ownerId = Guid.NewGuid();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        using var factory = new ApiFactory(Guid.NewGuid()) { ReturnNotFound = true };
        using var client = CreateAuthenticatedClient(factory, ownerId);

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/impairment-reversal",
            new { recoverableAmount = 70m });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static HttpClient CreateAuthenticatedClient(ApiFactory factory, Guid userId)
    {
        var client = factory.CreateClient();
        var token = factory.Services.GetRequiredService<IAccessTokenGenerator>()
            .CreateToken(userId, "fixed-asset-reversal-api-test@artafin.local").Token;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private sealed class ApiFactory(Guid journalEntryId) : WebApplicationFactory<Program>
    {
        public StubReverseImpairmentHandler Handler { get; } = new(journalEntryId);
        public bool ReturnNotFound
        {
            get => Handler.ReturnNotFound;
            set => Handler.ReturnNotFound = value;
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
                        "Server=localhost;Database=ArtaFin_FixedAssetReversalApiTests;User ID=sa;Password=NotUsed_OnlyForHostStartup!;TrustServerCertificate=True"
                }));

            builder.ConfigureTestServices(services =>
            {
                services.UseTestPermissionAuthorization();
                services.RemoveAll<IRequestHandler<ReverseFixedAssetImpairmentCommand, Guid?>>();
                services.AddSingleton<IRequestHandler<ReverseFixedAssetImpairmentCommand, Guid?>>(Handler);
            });
        }
    }

    private sealed class StubReverseImpairmentHandler(Guid journalEntryId)
        : IRequestHandler<ReverseFixedAssetImpairmentCommand, Guid?>
    {
        public ReverseFixedAssetImpairmentCommand? LastCommand { get; private set; }
        public bool ReturnNotFound { get; set; }

        public Task<Guid?> Handle(ReverseFixedAssetImpairmentCommand request, CancellationToken cancellationToken)
        {
            LastCommand = request;
            return Task.FromResult<Guid?>(ReturnNotFound ? null : journalEntryId);
        }
    }

    private sealed record ReversalResponse(
        Guid FixedAssetId,
        decimal RecoverableAmount,
        Guid JournalEntryId);
}
