# ArtaFin Web UI Architecture

## 1. Purpose and boundaries
ArtaFin.Web is the presentation host and API client, not a second business layer.
- The UI communicates with the backend only through documented API contracts.
- The UI must not reference Domain, Application, or Infrastructure projects or access the finance database directly.
- Business rules, financial calculations, data-scope enforcement, workflow transitions, and final authorization decisions belong to the backend.
- UI state and hidden controls improve user experience; they never replace backend validation.
- Prefer feature cohesion and explicit contracts over generic frameworks or premature abstractions.

## 2. Technology and hosting
- .NET 10 Blazor Web App using Interactive Server and MudBlazor 9.14.0.
- Responsive layout, accessibility, theme support, and RTL/LTR support.
- ASP.NET Core cookie authentication at the browser boundary and typed API clients.
- Circuit-scoped services are isolated per circuit, not shared across users. Never store user-specific state in a singleton. An IHttpClientFactory delegating-handler scope is not the Blazor circuit scope.

## 3. Target project organization
Organize primarily by feature. Shared components are reserved for genuinely cross-feature behavior.
```text
src/ArtaFin.Web/
├── Components/{Layout,Shared,Features}/
├── Services/
│   ├── Security/{IPermissionService,PermissionService}.cs
│   └── Features/{Accounts,FinancialBooks,JournalEntries,...}/
├── State/{Core,Application}/
├── Infrastructure/{Api,Authentication,Realtime,Caching}/
├── Localization/{Resources,Services,Formatting,Options}/
└── wwwroot/{css,fonts,js}/
```
This is the target organization, not a requirement to create every directory immediately. Move existing pages incrementally while preserving routes and behavior.

## 4. Feature and API service conventions
Each feature owns its UI-facing service contract, implementation, view models, and feature-specific state where needed.
- Razor pages/components render UI and coordinate interactions; they do not construct HTTP requests.
- A feature service calls the typed API client and maps transport/API responses into UI-facing models.
- Do not expose HttpClient or transport concerns to Razor components.
- Keep UI view models independent from backend DTOs when lifecycle or presentation needs differ; avoid duplicate models without value.
- Register services through focused DI extension methods; keep Program.cs concise.
- Shared services are for genuinely shared capabilities only.
```text
Page / Feature Component -> IFeatureService -> ArtaFinApiClient -> ArtaFin.Api
```

## 5. Reusable component library
MudBlazor is the foundation. ArtaFin components should compose or wrap MudBlazor only where they add consistent product behavior.
Shared candidates: data grids and pagination; form/validation wrappers; confirmation dialogs; search/date filters; feedback/loading states; permission-aware views and buttons; accounting selectors and money/date displays; notification center components.
Components remain focused and parameter-driven. They do not call APIs directly; data and callbacks come from the owning feature/service.

## 6. State management
- Component-local state: transient dialog, input, and tab state.
- Feature state: introduce only when multiple components coordinate a workflow.
- Application/circuit state: small cross-feature presentation context such as selected book, theme, culture, and notification summary.
- Server state: financial books, accounts, entries, balances, and permissions remain server-owned and are retrieved through services.
Expose read-only state, mutate through named methods, notify subscribers consistently, dispose subscriptions, and never register user-specific state as singleton.

## 7. Authentication and session boundary
The browser receives an ASP.NET Core protected Secure, HttpOnly, SameSite=Strict cookie. API access and refresh tokens are stored only in the encrypted authentication ticket. The typed API client reads the current circuit principal through AuthenticationStateProvider and attaches the access token to server-to-server requests. Do not resolve circuit authentication state from an IHttpClientFactory handler scope.
Production follow-up: implement refresh-token rotation and protected-cookie re-issuance with concurrency protection; persist Data Protection keys in shared secure storage for multi-instance deployment.

## 8. Authorization and permission-aware UI
The backend is the sole authority for authorization. UI permission checks tailor navigation and available actions only; every protected API operation must enforce authorization.
- GET /api/auth/permissions returns effective permission codes for the authenticated user.
- GET /api/admin/permissions returns the backend permission catalog for role-management UI.
- System roles and financial-book membership roles are separate; system permissions do not automatically grant access to every book.
- Razor components depend only on `IPermissionService`; they do not call the permission API or inject the state container.
- `PermissionService` owns permission retrieval, caching policy, retry behavior, and permission-expression evaluation.
- `PermissionState` is a circuit-scoped data holder only: permission snapshot, lifecycle status, error message, and change notifications.
- Register `IPermissionService` and `PermissionState` as scoped services, never singleton.
- Use `PermissionView`, `AuthorizedButton`, and navigation components for presentation only.
- Model loading explicitly (NotLoaded, Loading, Loaded, Failed); a failed request is not an empty successful result.
- Load once per authenticated circuit and invalidate after identity/role/permission changes.
- Default to hiding sensitive actions until permission loading succeeds.
- Backend evaluates data scope (book, branch, ownership, period, resource) and re-checks every protected operation.
- Consume actual backend permission codes; do not invent codes in the UI.

## 9. Localization, culture, and formatting
Localization is first-class. Persian is initial/default, but features must support multiple languages.
- fa-IR: Persian, RTL, Jalali date presentation and Persian digits by default.
- en-US: English, LTR, Gregorian calendar and Latin digits by default.
- ar-SA: Arabic, RTL, with explicit calendar and numbering preferences.
Language, direction, calendar, digit system, time zone, and currency display are separate preferences. Use .resx resources, logical CSS properties, Vazirmatn, centralized numeric/currency/date formatting, and normalize Persian/Arabic/Latin digits for input. Keep numeric values numeric. Date-only values use DateOnly semantics; instants use UTC and render in the selected time zone. Test Jalali leap years and boundaries. Do not assume CultureInfo makes every MudBlazor date picker Jalali-aware; choose a calendar implementation behind an ArtaFin component contract.

## 10. Notifications, realtime, and messaging UI
The UI consumes notification APIs and realtime events; delivery orchestration belongs to the backend. UI capabilities include notification center, unread count, grouping, filters, mark-read/archive, user preferences, SignalR reconnect, and API refresh after reconnect. Backend expectations include channel abstraction, background delivery, retry/backoff, rate limiting, idempotency, delivery status, dead-letter handling, transactional outbox, and audit history. Never send SMS/email directly from a Blazor component.

## 11. Error handling and observability
Localize validation, authorization, not-found, conflict, network, and unexpected errors. Log technical diagnostics server-side with correlation identifiers; never expose tokens or stack traces. Offer retries only when safe, confirm irreversible actions, and do not claim success until the API confirms it.

## 12. Testing strategy
Build and test the complete solution:
```powershell
dotnet restore ArtaFin.sln
dotnet build ArtaFin.sln --configuration Release
dotnet test ArtaFin.sln --configuration Release
```
Add unit tests for feature services, state transitions, localization/formatting, and fail-closed permission behavior; component tests for shared controls and RTL/LTR; integration and end-to-end tests for authentication and critical accounting workflows.

## 13. Incremental migration
Preserve routes and behavior, refactor one feature at a time, avoid empty abstractions, and keep backend contracts unchanged unless separately reviewed. After each increment, build/test, inspect the diff, and record backend dependencies as follow-ups.

## 14. Local development
Run the API with the ArtaFin.Api launch profile (default HTTPS URL: https://localhost:57796), then run `dotnet run --project src/ArtaFin.Web`. If the API URL differs, set Api:BaseUrl using User Secrets.
