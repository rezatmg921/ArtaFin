using System.Security.Claims;
using System.Net.Http.Json;
using ArtaFin.Web.Components;
using ArtaFin.Web.Infrastructure;
using ArtaFin.Web.State;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "__Host-ArtaFin.Session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Path = "/";
        options.SlidingExpiration = false;
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/forbidden";
    });
builder.Services.AddAuthorization();
builder.Services.AddScoped<AppState>();
builder.Services.AddScoped<PermissionState>();
builder.Services.AddHttpClient("ArtaFin.Api", client =>
{
    var baseUrl = builder.Configuration["Api:BaseUrl"]
        ?? throw new InvalidOperationException("Api:BaseUrl must be configured.");
    client.BaseAddress = new Uri(baseUrl, UriKind.Absolute);
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddHttpClient<ArtaFinApiClient>((provider, client) =>
{
    var baseUrl = builder.Configuration["Api:BaseUrl"]
        ?? throw new InvalidOperationException("Api:BaseUrl must be configured.");
    client.BaseAddress = new Uri(baseUrl, UriKind.Absolute);
    client.Timeout = TimeSpan.FromSeconds(30);
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();
app.UseAuthentication();
app.UseAuthorization();

app.MapPost("/session/login", async (
    HttpContext context,
    IHttpClientFactory clients) =>
{
    if (!IsSameOrigin(context))
        return Results.BadRequest();

    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    var email = form["email"].ToString().Trim();
    var password = form["password"].ToString();
    if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        return Results.Redirect(LoginErrorUrl("invalid", form["returnUrl"].ToString()));

    try
    {
        var client = clients.CreateClient("ArtaFin.Api");
        using var loginResponse = await client.PostAsJsonAsync(
            "/api/auth/login",
            new { Email = email, Password = password },
            context.RequestAborted);

        if (!loginResponse.IsSuccessStatusCode)
            return Results.Redirect(LoginErrorUrl("invalid", form["returnUrl"].ToString()));

        var session = await loginResponse.Content.ReadFromJsonAsync<AuthenticationResponse>(
            cancellationToken: context.RequestAborted);

        if (session is null || string.IsNullOrWhiteSpace(session.AccessToken) ||
            string.IsNullOrWhiteSpace(session.RefreshToken))
            return Results.Redirect(LoginErrorUrl("invalid", form["returnUrl"].ToString()));

        using var profileRequest = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        profileRequest.Headers.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session.AccessToken);
        using var profileResponse = await client.SendAsync(profileRequest, context.RequestAborted);
        if (!profileResponse.IsSuccessStatusCode)
            return Results.Redirect(LoginErrorUrl("invalid", form["returnUrl"].ToString()));

        var profile = await profileResponse.Content.ReadFromJsonAsync<CurrentUserResponse>(
            cancellationToken: context.RequestAborted);
        if (profile is null || !Guid.TryParse(profile.UserId, out var userId))
            return Results.Redirect(LoginErrorUrl("invalid", form["returnUrl"].ToString()));

        var claims = new List<Claim>
        {
            new("sub", userId.ToString()),
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, profile.Email ?? email),
            new("email", profile.Email ?? email),
            new("arta:access_token", session.AccessToken),
            new("arta:refresh_token", session.RefreshToken)
        };
        claims.AddRange((profile.Roles ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(role => new Claim(ClaimTypes.Role, role)));

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme);
        await context.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties
            {
                IsPersistent = form["rememberMe"] == "true",
                ExpiresUtc = session.ExpiresAtUtc
            });

        var returnUrl = form["returnUrl"].ToString();
        if (!IsLocalReturnUrl(returnUrl))
            returnUrl = "/";

        return Results.LocalRedirect(returnUrl);
    }
    catch (HttpRequestException)
    {
        return Results.Redirect(LoginErrorUrl("unavailable", form["returnUrl"].ToString()));
    }
})
.AllowAnonymous();

app.MapPost("/session/logout", async (
    HttpContext context,
    IHttpClientFactory clients) =>
{
    if (!IsSameOrigin(context))
        return Results.BadRequest();

    var refreshToken = context.User.FindFirstValue("arta:refresh_token");
    if (!string.IsNullOrWhiteSpace(refreshToken))
    {
        try
        {
            await clients.CreateClient("ArtaFin.Api").PostAsJsonAsync(
                "/api/auth/logout",
                new { RefreshToken = refreshToken },
                context.RequestAborted);
        }
        catch (HttpRequestException)
        {
            // Local sign-out must still complete if the API is unavailable.
        }
    }

    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
})
.RequireAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "Healthy", service = "ArtaFin.Web" }))
    .AllowAnonymous();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

static string LoginErrorUrl(string error, string? returnUrl)
{
    var safeReturnUrl = IsLocalReturnUrl(returnUrl) ? returnUrl! : "/";
    return $"/login?error={Uri.EscapeDataString(error)}&returnUrl={Uri.EscapeDataString(safeReturnUrl)}";
}

static bool IsLocalReturnUrl(string? returnUrl)
{
    return !string.IsNullOrWhiteSpace(returnUrl) &&
           returnUrl.StartsWith("/", StringComparison.Ordinal) &&
           !returnUrl.StartsWith("//", StringComparison.Ordinal) &&
           !returnUrl.StartsWith("/\\", StringComparison.Ordinal) &&
           !returnUrl.Contains('\\');
}

static bool IsSameOrigin(HttpContext context)
{
    var origin = context.Request.Headers.Origin.ToString();
    if (string.IsNullOrWhiteSpace(origin))
        return false;

    return Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
           string.Equals(uri.Host, context.Request.Host.Host, StringComparison.OrdinalIgnoreCase) &&
           uri.Port == context.Request.Host.Port &&
           string.Equals(uri.Scheme, context.Request.Scheme, StringComparison.OrdinalIgnoreCase);
}

internal sealed record AuthenticationResponse(
    string AccessToken,
    DateTimeOffset ExpiresAtUtc,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAtUtc);

internal sealed record CurrentUserResponse(
    string? UserId,
    string? Email,
    IReadOnlyList<string>? Roles);
