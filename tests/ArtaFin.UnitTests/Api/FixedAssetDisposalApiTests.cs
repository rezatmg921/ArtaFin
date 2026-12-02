using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.DisposeFixedAsset;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace ArtaFin.UnitTests.Api;

public sealed class FixedAssetDisposalApiTests
{
    private const string Issuer = "ArtaFin.FixedAssetDisposalTests";
    private const string Audience = "ArtaFin.FixedAssetDisposalTests.Client";
    private const string SigningKey = "fixed-asset-disposal-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task Dispose_WithoutAuthentication_ReturnsUnauthorized()
    {
        using var factory = new ApiFactory(Guid.NewGuid());
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/disposal",
            new { proceedsAmount = 0m });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task Dispose_WithPositiveProceedsAndNoAccount_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory(Guid.NewGuid());
        using var client = CreateAuthenticatedClient(factory);

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/{Guid.NewGuid()}/disposal",
            new { proceedsAmount = 100m });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task Dispose_WithValidRequest_ReturnsJournalReference()
    {
        var bookId = Guid.NewGuid();
        var assetId = Guid.NewGuid();
        var journalEntryId = Guid.NewGuid();
        var proceedsAccountId = Guid.NewGuid();
        using var factory = new ApiFactory(journalEntryId);
        using var client = CreateAuthenticatedClient(factory);

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/{assetId}/disposal",
            new { proceedsAmount = 100m, proceedsAccountId, accountingDate = "2026-11-30" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<DisposalResponse>();
        Assert.NotNull(payload);
        Assert.Equal(assetId, payload.FixedAssetId);
        Assert.Equal(journalEntryId, payload.JournalEntryId);
        Assert.Equal(bookId, factory.Handler.LastCommand!.FinancialBookId);
        Assert.Equal(assetId, factory.Handler.LastCommand.FixedAssetId);
        Assert.Equal(100m, factory.Handler.LastCommand.ProceedsAmount);
        Assert.Equal(proceedsAccountId, factory.Handler.LastCommand.ProceedsAccountId);
        Assert.Equal(new DateOnly(2026, 11, 30), factory.Handler.LastCommand.AccountingDate);
    }

    private static HttpClient CreateAuthenticatedClient(ApiFactory factory)
    {
        var client = factory.CreateClient();
        var token = factory.Services.GetRequiredService<IAccessTokenGenerator>()
            .CreateToken(Guid.NewGuid(), "fixed-asset-disposal-api-test@artafin.local").Token;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private sealed class ApiFactory(Guid journalEntryId) : WebApplicationFactory<Program>
    {
        public StubDisposeHandler Handler { get; } = new(journalEntryId);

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
                        "Server=localhost;Database=ArtaFin_FixedAssetDisposalApiTests;User ID=sa;Password=NotUsed_OnlyForHostStartup!;TrustServerCertificate=True"
                }));

            builder.ConfigureTestServices(services =>
            {
                services.UseTestPermissionAuthorization();
                services.RemoveAll<IRequestHandler<DisposeFixedAssetCommand, Guid?>>();
                services.AddSingleton<IRequestHandler<DisposeFixedAssetCommand, Guid?>>(Handler);
            });
        }
    }

    private sealed class StubDisposeHandler(Guid journalEntryId)
        : IRequestHandler<DisposeFixedAssetCommand, Guid?>
    {
        public DisposeFixedAssetCommand? LastCommand { get; private set; }
        public Task<Guid?> Handle(DisposeFixedAssetCommand request, CancellationToken cancellationToken)
        {
            LastCommand = request;
            return Task.FromResult<Guid?>(journalEntryId);
        }
    }

    private sealed record DisposalResponse(Guid FixedAssetId, Guid JournalEntryId);
}
