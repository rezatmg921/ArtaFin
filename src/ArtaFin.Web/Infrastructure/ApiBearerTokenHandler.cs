using System.Net.Http.Headers;
using Microsoft.AspNetCore.Components.Authorization;

namespace ArtaFin.Web.Infrastructure;

public sealed class ApiBearerTokenHandler(AuthenticationStateProvider authenticationStateProvider)
    : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var state = await authenticationStateProvider.GetAuthenticationStateAsync();
        var token = state.User.FindFirst("arta:access_token")?.Value;

        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await base.SendAsync(request, cancellationToken);
    }
}
