using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.CapitalizeFixedAsset;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ArtaFin.UnitTests.Api;

public sealed class FixedAssetCapitalizationApiTests
{
    private const string Issuer = "ArtaFin.FixedAssetCapitalizationTests";
    private const string Audience = "ArtaFin.FixedAssetCapitalizationTests.Client";
    private const string SigningKey = "fixed-asset-capitalization-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task Capitalize_WithoutToken_ReturnsUnauthorized()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/capitalization",
            new { creditAccountId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task Capitalize_WithoutCreditAccount_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/capitalization",
            new { creditAccountId = Guid.Empty });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task Capitalize_WithValidRequest_ReturnsCreatedJournalReference()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var creditAccountId = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/capitalization",
            new { creditAccountId, accountingDate = "2026-01-31" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<CapitalizationResponse>();
        Assert.NotNull(payload);
        Assert.Equal(assetId, payload.FixedAssetId);
        Assert.Equal(factory.Handler.JournalEntryId, payload.JournalEntryId);
        Assert.Equal(bookId, factory.Handler.LastCommand!.FinancialBookId);
        Assert.Equal(assetId, factory.Handler.LastCommand.FixedAssetId);
        Assert.Equal(creditAccountId, factory.Handler.LastCommand.CreditAccountId);
        Assert.Equal(new DateOnly(2026, 1, 31), factory.Handler.LastCommand.AccountingDate);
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
                        "Server=localhost;Database=ArtaFin_FixedAssetCapitalizationApiTests;User ID=sa;Password=NotUsed_OnlyForHostStartup!;TrustServerCertificate=True"
                }));

            builder.ConfigureTestServices(services =>
            {
                services.UseTestPermissionAuthorization();
                services.RemoveAll<IRequestHandler<CapitalizeFixedAssetCommand, Guid?>>();
                services.AddSingleton<IRequestHandler<CapitalizeFixedAssetCommand, Guid?>>(Handler);
            });
        }

        public HttpClient CreateAuthenticatedClient()
        {
            var client = CreateClient();
            var token = Services.GetRequiredService<IAccessTokenGenerator>()
                .CreateToken(Guid.NewGuid(), "fixed-asset-capitalization-api-test@artafin.local").Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }

    private sealed class StubHandler : IRequestHandler<CapitalizeFixedAssetCommand, Guid?>
    {
        public Guid JournalEntryId { get; } = Guid.NewGuid();
        public CapitalizeFixedAssetCommand? LastCommand { get; private set; }
        public Task<Guid?> Handle(CapitalizeFixedAssetCommand request, CancellationToken cancellationToken)
        {
            LastCommand = request;
            return Task.FromResult<Guid?>(JournalEntryId);
        }
    }

    private sealed record CapitalizationResponse(Guid FixedAssetId, Guid JournalEntryId);
}
