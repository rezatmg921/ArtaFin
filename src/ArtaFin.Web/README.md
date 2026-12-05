# ArtaFin.Web

Persian RTL Blazor Web App (Interactive Server) using MudBlazor 9.14.0 and .NET 10.

## Run locally

1. Start the API using the `ArtaFin.Api` launch profile (HTTPS: `https://localhost:57796`).
2. Configure API URL when needed:

   ```powershell
   dotnet user-secrets init --project src/ArtaFin.Web
   dotnet user-secrets set "Api:BaseUrl" "https://localhost:57796" --project src/ArtaFin.Web
   ```

3. Run the UI:

   ```powershell
   dotnet run --project src/ArtaFin.Web
   ```

4. Open the URL printed by ASP.NET Core and sign in with an account registered in ArtaFin.

## Security model

- The browser receives only the ASP.NET Core protected, HttpOnly, Secure, SameSite=Strict session cookie.
- API access and refresh tokens are stored as claims inside the encrypted authentication ticket; they are not placed in browser storage or JavaScript.
- API requests use a server-side delegating handler to attach the access token.
- Sign-out revokes the refresh token through `POST /api/auth/logout` before clearing the local cookie.
- The API remains authoritative for permissions and financial-book membership. UI visibility is not an authorization boundary.

For multi-instance production hosting, persist ASP.NET Core Data Protection keys to a shared protected key store and use a distributed session strategy. Configure trusted forwarded headers and HTTPS at the reverse proxy. The access-token refresh/reissue flow and permission-aware feature pages are the next integration slice; until then, an expired access token requires signing in again.
