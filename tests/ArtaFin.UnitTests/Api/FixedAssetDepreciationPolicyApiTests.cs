using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ArtaFin.Application.Abstractions.Security;
using ArtaFin.Application.Features.FixedAssets.CreateDepreciationPolicy;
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

public sealed class FixedAssetDepreciationPolicyApiTests
{
    private const string Issuer = "ArtaFin.FixedAssetPolicyTests";
    private const string Audience = "ArtaFin.FixedAssetPolicyTests.Client";
    private const string SigningKey = "fixed-asset-policy-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task CreatePolicy_WithoutToken_ReturnsUnauthorized()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/depreciation-policies",
            new { effectiveFrom = "2026-01-01", startConvention = "InServiceMonth", rounding = "ToEven" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task CreatePolicy_WhenEffectiveDateIsNotFirstOfMonth_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/fixed-assets/depreciation-policies",
            new { effectiveFrom = "2026-01-02", startConvention = "InServiceMonth", rounding = "ToEven" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(factory.Handler.LastCommand);
    }

    [Fact]
    public async Task CreatePolicy_WithValidRequest_ReturnsCreatedVersionedPolicy()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        var bookId = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{bookId}/fixed-assets/depreciation-policies",
            new { effectiveFrom = "2026-01-01", startConvention = "InServiceMonth", rounding = "ToEven" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<PolicyResponse>();
        Assert.NotNull(payload);
        Assert.Equal(factory.Policy.Id, payload.Id);
        Assert.Equal(bookId, payload.FinancialBookId);
        Assert.Equal(1, payload.Version);
        Assert.Equal(new DateOnly(2026, 1, 1), payload.EffectiveFrom);
        Assert.Equal(bookId, factory.Handler.LastCommand!.FinancialBookId);
    }

    private sealed class ApiFactory : WebApplicationFactory<Program>
    {
        public StubHandler Handler { get; } = new();
        public FixedAssetDepreciationPolicy Policy { get; } = FixedAssetDepreciationPolicy.Create(
            Guid.NewGuid(), Guid.NewGuid(), 1, new DateOnly(2026, 1, 1),
            DepreciationStartConvention.InServiceMonth, MidpointRounding.ToEven);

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
                        "Server=localhost;Database=ArtaFin_FixedAssetPolicyApiTests;User ID=sa;Password=NotUsed_OnlyForHostStartup!;TrustServerCertificate=True"
                }));

            builder.ConfigureTestServices(services =>
            {
                services.UseTestPermissionAuthorization();
                services.RemoveAll<IRequestHandler<CreateFixedAssetDepreciationPolicyCommand, FixedAssetDepreciationPolicy>>();
                services.AddSingleton<IRequestHandler<CreateFixedAssetDepreciationPolicyCommand, FixedAssetDepreciationPolicy>>(Handler);
            });
        }

        public HttpClient CreateAuthenticatedClient()
        {
            var client = CreateClient();
            var token = Services.GetRequiredService<IAccessTokenGenerator>()
                .CreateToken(Guid.NewGuid(), "fixed-asset-policy-api-test@artafin.local").Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }

    private sealed class StubHandler : IRequestHandler<CreateFixedAssetDepreciationPolicyCommand, FixedAssetDepreciationPolicy>
    {
        public CreateFixedAssetDepreciationPolicyCommand? LastCommand { get; private set; }
        public Task<FixedAssetDepreciationPolicy> Handle(CreateFixedAssetDepreciationPolicyCommand request, CancellationToken cancellationToken)
        {
            LastCommand = request;
            return Task.FromResult(FixedAssetDepreciationPolicy.Create(
                Guid.NewGuid(), request.FinancialBookId, 1, request.EffectiveFrom,
                request.StartConvention, request.Rounding));
        }
    }

    private sealed record PolicyResponse(
        Guid Id, Guid FinancialBookId, int Version, DateOnly EffectiveFrom,
        string StartConvention, string Rounding);
}
