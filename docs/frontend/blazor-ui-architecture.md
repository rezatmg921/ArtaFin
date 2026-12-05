# ArtaFin Web UI architecture

## Technology

- .NET 10 Blazor Web App with Interactive Server rendering (the current server-interactive Blazor hosting model).
- MudBlazor 9.14.0, the current stable NuGet release selected for this implementation.
- RTL Persian interface and Vazirmatn typography.
- ASP.NET Core cookie authentication at the web boundary.
- Typed API client that attaches the bearer token from the current Blazor circuit principal.

## Project boundaries

`ArtaFin.Web` is a presentation and API-client host. It must not reference Domain, Application, or Infrastructure projects and must not query the finance database directly. All financial operations and authorization decisions go through `ArtaFin.Api`.

Feature components own their view models and loading/error states. Cross-component state is limited to presentation context such as the active financial-book identifier and theme. The circuit-scoped `AppState` publishes a `Changed` event so layouts and feature components can react to shared context changes. It must never become a second source of truth for balances, postings, permissions, or other server-owned data.

## Authentication boundary

The browser receives an ASP.NET Core protected authentication cookie configured as Secure, HttpOnly, SameSite=Strict, host-only, and non-sliding. The web host calls `POST /api/auth/login`, then `GET /api/auth/me` to establish the authenticated subject and role display claims. The API access token and refresh token are stored only in the encrypted authentication ticket, not in localStorage, sessionStorage, or JavaScript.

The typed API client reads the current circuit principal through `AuthenticationStateProvider` in the circuit's dependency-injection scope and attaches the access token to server-to-server API requests. It does not resolve circuit authentication state from an `IHttpClientFactory` delegating-handler scope. Sign-out calls `POST /api/auth/logout` with the refresh token and clears the local cookie even if the API is temporarily unavailable. The login and logout form endpoints validate the browser Origin against the request origin.

### Important follow-up before production

The current first increment expires the web cookie with the API access token. Refresh-token rotation is supported by the API, but the web host does not yet re-issue its protected cookie after refresh. Until that flow is implemented and concurrency-safe, users must sign in again after access-token expiry. Do not treat this increment as a complete production authentication lifecycle.

Before multi-instance deployment:
- persist ASP.NET Core Data Protection keys in a shared, access-controlled key store;
- implement refresh-token rotation and cookie re-issuance with single-flight/concurrency protection;
- define a shared server-side session/token strategy if session revocation must be immediate across nodes;
- configure trusted forwarded headers and HTTPS termination explicitly;
- add end-to-end CSRF, cookie, lockout, refresh-reuse and logout tests.

## Authorization

The UI never treats hidden buttons, route metadata, or JWT role claims as authorization. The API remains authoritative for database-backed system permissions and financial-book membership. The UI loads the authenticated user's effective permission codes from `GET /api/auth/permissions` and uses them only to tailor navigation and available actions. Role-management screens retrieve the permission catalog from `GET /api/admin/permissions`; the UI does not invent permission codes. User role assignment and status changes use the existing management endpoints. Backend checks, including the last-active-administrator invariant, remain mandatory.

System roles (for example Administrator/User) are not the same as financial-book membership roles. A system permission does not grant access to every book.

## Current implementation slice

- Persian RTL application shell, responsive navigation and light/dark theme state.
- Secure cookie login/logout integration with the existing API.
- API bearer-token handler and typed API client.
- Shared circuit state for selected financial book and theme.
- Create financial book screen.
- Account list, journal-entry list and trial-balance screens.
- Database-backed role and user management screens.
- Remaining transaction, bank-loan, fixed-asset and other report pages are currently navigation scaffolds and must be completed against their exact endpoint contracts.

## Local development

Run the API with the `ArtaFin.Api` launch profile (default HTTPS URL: `https://localhost:57796`), then run:

```powershell
dotnet run --project src/ArtaFin.Web
```

If the API URL differs, set `Api:BaseUrl` using User Secrets for the Web project. The default local API URL is configured in `appsettings.json`.

Build and test the complete solution with:

```powershell
dotnet restore ArtaFin.sln
dotnet build ArtaFin.sln --configuration Release
dotnet test ArtaFin.sln --configuration Release
```
