using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using ArtaFin.Api.Security;
using ArtaFin.Application.Features.Accounts.GetAccountHierarchy;
using ArtaFin.Application.Features.Accounts.ChangeAccountParent;
using ArtaFin.Application.Features.Accounts.GetAccountHierarchyChanges;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Encodings.Web;
using Xunit;

namespace ArtaFin.UnitTests.Api;

public sealed class AccountHierarchyEndpointTests
{
    private static readonly Guid BookId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid RootId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ChildId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task GetTree_WithoutAuthentication_ReturnsUnauthorized()
    {
        await using var factory = new AccountHierarchyApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/financial-books/{BookId}/accounts/tree");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetTree_WithoutReadPermission_ReturnsForbidden()
    {
        await using var factory = new AccountHierarchyApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", "Test");

        var response = await client.GetAsync($"/api/financial-books/{BookId}/accounts/tree");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetTree_WithReadPermission_ReturnsNestedHierarchy()
    {
        await using var factory = new AccountHierarchyApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", "Test");
        client.DefaultRequestHeaders.Add("X-Test-Permission", "Accounts.Read");

        var response = await client.GetAsync($"/api/financial-books/{BookId}/accounts/tree");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        Assert.Equal(BookId, root.GetProperty("financialBookId").GetGuid());
        var rootNode = Assert.Single(root.GetProperty("roots").EnumerateArray());
        Assert.Equal(RootId, rootNode.GetProperty("id").GetGuid());
        Assert.Equal(0, rootNode.GetProperty("level").GetInt32());

        var childNode = Assert.Single(rootNode.GetProperty("children").EnumerateArray());
        Assert.Equal(ChildId, childNode.GetProperty("id").GetGuid());
        Assert.Equal(RootId, childNode.GetProperty("parentAccountId").GetGuid());
        Assert.Equal(1, childNode.GetProperty("level").GetInt32());
        Assert.Empty(childNode.GetProperty("children").EnumerateArray());
    }


    [Fact]
    public async Task GetHierarchyHistory_WithoutAuthentication_ReturnsUnauthorized()
    {
        await using var factory = new AccountHierarchyApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(
            $"/api/financial-books/{BookId}/accounts/{ChildId}/hierarchy-history");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetHierarchyHistory_WithoutReadPermission_ReturnsForbidden()
    {
        await using var factory = new AccountHierarchyApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", "Test");

        var response = await client.GetAsync(
            $"/api/financial-books/{BookId}/accounts/{ChildId}/hierarchy-history");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task GetHierarchyHistory_WithReadPermission_ReturnsAuditRecords()
    {
        await using var factory = new AccountHierarchyApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", "Test");
        client.DefaultRequestHeaders.Add("X-Test-Permission", "Accounts.Read");

        var response = await client.GetAsync(
            $"/api/financial-books/{BookId}/accounts/{ChildId}/hierarchy-history");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var change = Assert.Single(document.RootElement.EnumerateArray());
        Assert.Equal(ChildId, change.GetProperty("accountId").GetGuid());
        Assert.Equal(RootId, change.GetProperty("previousParentAccountId").GetGuid());
        Assert.True(change.GetProperty("newParentAccountId").ValueKind == JsonValueKind.Null);
        Assert.Equal("Detach account", change.GetProperty("reason").GetString());
    }


    [Fact]
    public async Task ChangeParent_WithoutAuthentication_ReturnsUnauthorized()
    {
        await using var factory = new AccountHierarchyApiFactory();
        using var client = factory.CreateClient();
        var response = await client.PutAsJsonAsync(
            $"/api/financial-books/{BookId}/accounts/{ChildId}/parent",
            new { parentAccountId = RootId, reason = "Reorganize accounts" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ChangeParent_WithoutUpdatePermission_ReturnsForbidden()
    {
        await using var factory = new AccountHierarchyApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", "Test");
        var response = await client.PutAsJsonAsync(
            $"/api/financial-books/{BookId}/accounts/{ChildId}/parent",
            new { parentAccountId = RootId, reason = "Reorganize accounts" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("00000000-0000-0000-0000-000000000000", "Valid reason")]
    [InlineData("22222222-2222-2222-2222-222222222222", " ")]
    public async Task ChangeParent_WithInvalidRequest_ReturnsBadRequest(string parentId, string reason)
    {
        await using var factory = new AccountHierarchyApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", "Test");
        client.DefaultRequestHeaders.Add("X-Test-Permission", "Accounts.Update");
        var response = await client.PutAsJsonAsync(
            $"/api/financial-books/{BookId}/accounts/{ChildId}/parent",
            new { parentAccountId = Guid.Parse(parentId), reason });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.NotEmpty(document.RootElement.GetProperty("errors").EnumerateObject());
    }

    [Fact]
    public async Task ChangeParent_WithUpdatePermission_ReturnsNoContent()
    {
        await using var factory = new AccountHierarchyApiFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", "Test");
        client.DefaultRequestHeaders.Add("X-Test-Permission", "Accounts.Update");
        var response = await client.PutAsJsonAsync(
            $"/api/financial-books/{BookId}/accounts/{ChildId}/parent",
            new { parentAccountId = RootId, reason = "Reorganize accounts" });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private sealed class AccountHierarchyApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Authentication:Jwt:Issuer"] = "ArtaFin.Tests",
                    ["Authentication:Jwt:Audience"] = "ArtaFin.Tests",
                    ["Authentication:Jwt:SigningKey"] = "test-signing-key-with-at-least-32-bytes",
                    ["Authentication:Jwt:AccessTokenMinutes"] = "15"
                });
            });

            builder.ConfigureTestServices(services =>
            {
                services.AddAuthentication(options =>
                    {
                        options.DefaultAuthenticateScheme = TestAuthenticationHandler.TestScheme;
                        options.DefaultChallengeScheme = TestAuthenticationHandler.TestScheme;
                        options.DefaultScheme = TestAuthenticationHandler.TestScheme;
                    })
                    .AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(
                        TestAuthenticationHandler.TestScheme, _ => { });

                services.RemoveAll<IAuthorizationService>();
                services.AddSingleton<IAuthorizationService, TestAuthorizationService>();

                services.RemoveAll<IRequestHandler<
                    GetAccountHierarchyQuery,
                    IReadOnlyList<AccountHierarchyNode>>>();
                services.AddTransient<IRequestHandler<
                    GetAccountHierarchyQuery,
                    IReadOnlyList<AccountHierarchyNode>>, StubGetAccountHierarchyHandler>();
                services.AddTransient<IRequestHandler<ChangeAccountParentCommand, bool>, StubChangeAccountParentHandler>();
                services.AddTransient<IRequestHandler<
                    GetAccountHierarchyChangesQuery,
                    IReadOnlyList<AccountHierarchyChangeResponse>?>, StubGetAccountHierarchyChangesHandler>();
            });
        }
    }

    private sealed class TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string TestScheme = "ArtaFinTest";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!string.Equals(Request.Headers["Authorization"].ToString(), "Test", StringComparison.Ordinal))
                return Task.FromResult(AuthenticateResult.NoResult());

            var claims = new List<Claim>
            {
                new("sub", "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")
            };

            var permission = Request.Headers["X-Test-Permission"].ToString();
            if (!string.IsNullOrWhiteSpace(permission))
                claims.Add(new Claim("permission", permission));

            var identity = new ClaimsIdentity(claims, TestScheme);
            var principal = new ClaimsPrincipal(identity);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(principal, TestScheme)));
        }
    }

    private sealed class TestAuthorizationService : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            IEnumerable<IAuthorizationRequirement> requirements)
        {
            if (user.Identity?.IsAuthenticated != true)
                return Task.FromResult(AuthorizationResult.Failed());

            foreach (var requirement in requirements)
            {
                if (requirement is PermissionRequirement permissionRequirement &&
                    !HasPermission(user, permissionRequirement.PermissionCode))
                {
                    return Task.FromResult(AuthorizationResult.Failed());
                }
            }

            return Task.FromResult(AuthorizationResult.Success());
        }

        public Task<AuthorizationResult> AuthorizeAsync(
            ClaimsPrincipal user,
            object? resource,
            string policyName)
        {
            if (user.Identity?.IsAuthenticated != true)
                return Task.FromResult(AuthorizationResult.Failed());

            if (!policyName.StartsWith(
                    PermissionPolicyProvider.PolicyPrefix,
                    StringComparison.Ordinal))
            {
                return Task.FromResult(AuthorizationResult.Failed());
            }

            var permissionCode = policyName[PermissionPolicyProvider.PolicyPrefix.Length..];
            return Task.FromResult(
                HasPermission(user, permissionCode)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());
        }

        private static bool HasPermission(ClaimsPrincipal user, string permissionCode) =>
            user.Claims.Any(claim =>
                string.Equals(claim.Type, "permission", StringComparison.Ordinal) &&
                string.Equals(claim.Value, permissionCode, StringComparison.Ordinal));
    }


    private sealed class StubChangeAccountParentHandler
        : IRequestHandler<ChangeAccountParentCommand, bool>
    {
        public Task<bool> Handle(ChangeAccountParentCommand request, CancellationToken cancellationToken) =>
            Task.FromResult(true);
    }

    private sealed class StubGetAccountHierarchyChangesHandler
        : IRequestHandler<GetAccountHierarchyChangesQuery, IReadOnlyList<AccountHierarchyChangeResponse>?>
    {
        public Task<IReadOnlyList<AccountHierarchyChangeResponse>?> Handle(
            GetAccountHierarchyChangesQuery request,
            CancellationToken cancellationToken)
        {
            IReadOnlyList<AccountHierarchyChangeResponse> result =
            [
                new AccountHierarchyChangeResponse(
                    Guid.Parse("44444444-4444-4444-4444-444444444444"),
                    ChildId,
                    RootId,
                    null,
                    Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                    new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
                    "Detach account")
            ];
            return Task.FromResult<IReadOnlyList<AccountHierarchyChangeResponse>?>(result);
        }
    }

    private sealed class StubGetAccountHierarchyHandler
        : IRequestHandler<GetAccountHierarchyQuery, IReadOnlyList<AccountHierarchyNode>>
    {
        public Task<IReadOnlyList<AccountHierarchyNode>> Handle(
            GetAccountHierarchyQuery request,
            CancellationToken cancellationToken)
        {
            IReadOnlyList<AccountHierarchyNode> result =
            [
                new AccountHierarchyNode(
                    RootId, null, "1000", "Cash", "Asset", "Active", 0,
                    [
                        new AccountHierarchyNode(
                            ChildId, RootId, "1001", "Bank", "Asset", "Active", 1, [])
                    ])
            ];

            return Task.FromResult(result);
        }
    }
}
