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

public sealed class BankLoanInstallmentPaymentApiTests
{
    private const string Issuer = "ArtaFin.BankLoanPaymentTests";
    private const string Audience = "ArtaFin.BankLoanPaymentTests.Client";
    private const string SigningKey = "bank-loan-payment-api-test-signing-key-at-least-32-bytes";

    [Fact]
    public async Task ListPayments_WithoutToken_ReturnsUnauthorized()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            $"/api/financial-books/{Guid.NewGuid()}/bank-loan-installment-lines/{Guid.NewGuid()}/payments");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreatePayment_WithoutIdempotencyKey_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/bank-loan-installment-lines/{Guid.NewGuid()}/payments",
            ValidRequest());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ValidationProblemResponse>();
        Assert.NotNull(payload);
        Assert.Contains("Idempotency-Key", payload.Errors.Keys);
    }

    [Fact]
    public async Task CreatePayment_WithZeroComponents_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        client.DefaultRequestHeaders.Add("Idempotency-Key", "bank-loan-payment-test-key");

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/bank-loan-installment-lines/{Guid.NewGuid()}/payments",
            ValidRequest() with { PrincipalAmount = 0m, InterestAmount = 0m });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ValidationProblemResponse>();
        Assert.NotNull(payload);
        Assert.Contains("amount", payload.Errors.Keys);
    }

    [Fact]
    public async Task ReversePayment_WithoutIdempotencyKey_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/bank-loan-installment-payments/{Guid.NewGuid()}/reverse",
            new ReverseRequest("Duplicate payment"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ValidationProblemResponse>();
        Assert.NotNull(payload);
        Assert.Contains("Idempotency-Key", payload.Errors.Keys);
    }

    [Fact]
    public async Task ReversePayment_WithoutReason_ReturnsValidationProblem()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateAuthenticatedClient();
        client.DefaultRequestHeaders.Add("Idempotency-Key", "bank-loan-reversal-api-key");

        using var response = await client.PostAsJsonAsync(
            $"/api/financial-books/{Guid.NewGuid()}/bank-loan-installment-payments/{Guid.NewGuid()}/reverse",
            new ReverseRequest(" "));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<ValidationProblemResponse>();
        Assert.NotNull(payload);
        Assert.Contains("reason", payload.Errors.Keys);
    }

    private static CreateRequest ValidRequest() => new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null,
        100m, 10m, "IRR", new DateOnly(2026, 12, 5), "Installment payment", null);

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
                        "Server=localhost;Database=ArtaFin_BankLoanPaymentApiTests;User ID=sa;Password=NotUsed_OnlyForHostStartup!;TrustServerCertificate=True"
                }));

            builder.ConfigureTestServices(services =>
                services.UseTestPermissionAuthorization());
        }

        public HttpClient CreateAuthenticatedClient()
        {
            var client = CreateClient();
            var token = Services.GetRequiredService<IAccessTokenGenerator>()
                .CreateToken(Guid.NewGuid(), "bank-loan-payment-api-test@artafin.local").Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }

    private sealed record CreateRequest(
        Guid ContractId,
        Guid ScheduleId,
        Guid CashAccountId,
        Guid? InterestExpenseAccountId,
        decimal PrincipalAmount,
        decimal InterestAmount,
        string Currency,
        DateOnly PaymentDate,
        string Description,
        string? Reference);

    private sealed record ReverseRequest(string Reason);

    private sealed record ValidationProblemResponse(Dictionary<string, string[]> Errors);
}
