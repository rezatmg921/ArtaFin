using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using ArtaFin.Web.Infrastructure;
using ArtaFin.Web.Services.Security;
using ArtaFin.Web.State;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ArtaFin.UnitTests.Web.Security;

public sealed class PermissionServiceTests
{
    [Fact]
    public async Task LoadAsync_LoadsPermissionsAndCachesSnapshot()
    {
        var handler = new StubHandler(_ => JsonResponse(HttpStatusCode.OK, new[] { "Accounts.Read", "Users.Read" }));
        var service = CreateService(handler);
        await service.LoadAsync();
        await service.LoadAsync();
        Assert.Equal(PermissionLoadStatus.Loaded, service.Status);
        Assert.True(service.Has("Accounts.Read"));
        Assert.False(service.Has("Accounts.Delete"));
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task LoadAsync_WhenApiFails_FailsClosedAndRequiresExplicitRetry()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        var service = CreateService(handler);
        await service.LoadAsync();
        Assert.Equal(PermissionLoadStatus.Failed, service.Status);
        Assert.False(service.Has("Accounts.Read"));
        Assert.False(service.IsAuthorized(permission: "Accounts.Read"));
        await service.LoadAsync();
        Assert.Equal(1, handler.RequestCount);
    }

    [Fact]
    public async Task LoadAsync_ForceRefreshRetriesFailedRequest()
    {
        var count = 0;
        var handler = new StubHandler(_ => ++count == 1
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : JsonResponse(HttpStatusCode.OK, new[] { "Accounts.Read" }));
        var service = CreateService(handler);
        await service.LoadAsync();
        await service.LoadAsync(forceRefresh: true);
        Assert.Equal(PermissionLoadStatus.Loaded, service.Status);
        Assert.True(service.Has("Accounts.Read"));
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task IsAuthorized_RequiresExactlyOneExpression()
    {
        var service = CreateService(new StubHandler(_ =>
            JsonResponse(HttpStatusCode.OK, new[] { "Accounts.Read", "Users.Read" })));
        await service.LoadAsync();
        Assert.True(service.IsAuthorized(permission: "Accounts.Read"));
        Assert.True(service.IsAuthorized(anyOf: ["Accounts.Delete", "Users.Read"]));
        Assert.True(service.IsAuthorized(allOf: ["Accounts.Read", "Users.Read"]));
        Assert.False(service.IsAuthorized(anyOf: ["Accounts.Read", "Users.Delete"]));
        Assert.False(service.IsAuthorized());
        Assert.False(service.IsAuthorized(permission: "Accounts.Read", anyOf: ["Users.Read"]));
    }

    [Fact]
    public async Task Invalidate_ClearsSnapshotAndRequiresReload()
    {
        var service = CreateService(new StubHandler(_ =>
            JsonResponse(HttpStatusCode.OK, new[] { "Accounts.Read" })));
        await service.LoadAsync();
        service.Invalidate();
        Assert.Equal(PermissionLoadStatus.NotLoaded, service.Status);
        Assert.False(service.Has("Accounts.Read"));
    }

    private static PermissionService CreateService(StubHandler handler)
    {
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
        var api = new ArtaFinApiClient(http, new TestAuthenticationStateProvider());
        return new PermissionService(api, new PermissionState(), NullLogger<PermissionService>.Instance);
    }

    private static HttpResponseMessage JsonResponse<T>(HttpStatusCode status, T value) =>
        new(status) { Content = JsonContent.Create(value) };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(responseFactory(request));
        }
    }

    private sealed class TestAuthenticationStateProvider : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));
    }
}
