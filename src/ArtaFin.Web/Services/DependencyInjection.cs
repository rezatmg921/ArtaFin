using ArtaFin.Web.Components.Features.Accounts.Services;
using ArtaFin.Web.Infrastructure;
using ArtaFin.Web.Services.Security;
using ArtaFin.Web.State;

namespace ArtaFin.Web.Services;

/// <summary>
/// Composition root for the ArtaFin UI. Registers infrastructure,
/// feature services and circuit-scoped UI state.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddArtaFinUi(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var configuredBaseUrl = configuration["Api:BaseUrl"];
        if (!Uri.TryCreate(configuredBaseUrl, UriKind.Absolute, out var apiBaseAddress) ||
            (apiBaseAddress.Scheme != Uri.UriSchemeHttps &&
             !(environment.IsDevelopment() && apiBaseAddress.Scheme == Uri.UriSchemeHttp)))
        {
            throw new InvalidOperationException(
                "Api:BaseUrl must be an absolute HTTPS URL outside Development.");
        }

        services.AddScoped<AppState>();
        services.AddScoped<PermissionState>();
        services.AddScoped<IPermissionService, PermissionService>();

        services.AddHttpClient("ArtaFin.Api", client =>
        {
            client.BaseAddress = apiBaseAddress;
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        // Typed client is circuit-scoped through AuthenticationStateProvider;
        // do not move token attachment into a factory DelegatingHandler.
        services.AddHttpClient<ArtaFinApiClient>(client =>
        {
            client.BaseAddress = apiBaseAddress;
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        services.AddScoped<IAccountService, AccountService>();

        return services;
    }
}
