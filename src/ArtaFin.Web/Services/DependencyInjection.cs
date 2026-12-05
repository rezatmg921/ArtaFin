using ArtaFin.Web.Components.Features.Accounts.Services;
using ArtaFin.Web.Infrastructure;
using ArtaFin.Web.State;
using ArtaFin.Web.Services.Security;
namespace ArtaFin.Web.Services;
public static class DependencyInjection
{
    public static IServiceCollection AddArtaFinWebServices(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var configuredBaseUrl = configuration["Api:BaseUrl"];
        if (!Uri.TryCreate(configuredBaseUrl, UriKind.Absolute, out var apiBaseAddress) ||
            (apiBaseAddress.Scheme != Uri.UriSchemeHttps && !(environment.IsDevelopment() && apiBaseAddress.Scheme == Uri.UriSchemeHttp)))
            throw new InvalidOperationException("Api:BaseUrl must be an absolute HTTPS URL outside Development.");
        services.AddScoped<AppState>();
        services.AddScoped<PermissionState>();
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddHttpClient("ArtaFin.Api", client => { client.BaseAddress = apiBaseAddress; client.Timeout = TimeSpan.FromSeconds(30); });
        // Token attachment uses the circuit AuthenticationStateProvider, not an IHttpClientFactory handler scope.
        services.AddHttpClient<ArtaFinApiClient>(client => { client.BaseAddress = apiBaseAddress; client.Timeout = TimeSpan.FromSeconds(30); });
        services.AddScoped<IAccountService, AccountService>();
        return services;
    }
}