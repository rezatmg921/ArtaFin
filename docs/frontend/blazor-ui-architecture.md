# ArtaFin Web UI Architecture

## 1. Purpose and boundaries

ArtaFin.Web is the presentation host and API client. It is not a second business layer.

- The UI communicates with the backend only through documented API contracts.
- The UI must not reference Domain, Application, or Infrastructure projects and must never access the finance database directly.
- Business rules, financial calculations, data-scope enforcement, workflow transitions, and final authorization decisions belong to the backend.
- UI state, permission checks, and hidden controls improve user experience; none replace backend validation.
- Prefer feature cohesion and explicit contracts over generic frameworks or premature abstractions.

## 2. Technology and hosting

- .NET 10 Blazor Web App using Interactive Server.
- MudBlazor 9.14.0 as the base component system.
- Responsive layout, accessibility, theme support, and RTL/LTR support.
- ASP.NET Core cookie authentication at the browser boundary.
- Typed API clients for backend communication.
- SignalR may deliver UI events such as notification updates; API endpoints remain the source of truth for persisted data.

Blazor Server lifetime rules matter: circuit-scoped services are isolated per circuit, not shared across users. Never store user-specific state in a singleton. An IHttpClientFactory delegating-handler scope is not the Blazor circuit scope.

## 3. Target project organization

Organize primarily by feature. Shared components are reserved for genuinely cross-feature behavior; feature-specific components stay with their feature.

```text
src/ArtaFin.Web/
├── Components/
│   ├── Layout/
│   ├── Shared/{DataGrid,Forms,Dialogs,Filters,Feedback,Security,Notifications}/
│   ├── Accounting/{DatePickers,Inputs,Selectors,Displays}/
│   └── Features/
│       ├── Accounts/{Pages,Components,Models,Services,State}/
│       ├── JournalEntries/
│       ├── FinancialBooks/
│       ├── Transactions/
│       ├── BankLoans/
│       ├── FixedAssets/
│       ├── Reports/
│       ├── Users/
│       ├── Roles/
│       └── Notifications/
├── Localization/{Resources,Services,Formatting,Options}/
├── State/{Core,Application}/
├── Infrastructure/{Api,Authentication,Realtime,Caching}/
├── Services/Common/
├── Extensions/
└── wwwroot/{css,fonts,js}/
```

This is the target organization, not a requirement to create every directory immediately. Move existing pages incrementally while preserving routes and behavior. Avoid a large-bang migration.

## 4. Feature and API service conventions

Each feature owns its UI-facing service contract, implementation, view models, and feature-specific state where needed.

- Razor pages/components render UI and coordinate interactions; they do not construct HTTP requests.
- A feature service calls the typed API client and maps transport/API responses into UI-facing models.
- Do not expose HttpClient or transport concerns to Razor components.
- Keep UI view models independent from backend DTOs when lifecycle or presentation needs differ; avoid duplicate models without value.
- Register services through focused DI extension methods; keep Program.cs concise.
- Shared services are for genuinely shared capabilities only.

Use a consistent result/error contract. Preserve structured API error codes and validation details; translate them at the presentation boundary. Distinguish validation, authorization, not-found, conflict, network, and unexpected failures. Do not swallow exceptions or turn every failure into an empty collection. Propagate cancellation where practical.

```text
Page / Feature Component -> IFeatureService -> ArtaFinApiClient -> ArtaFin.Api
```

## 5. Reusable component library

MudBlazor is the foundation. ArtaFin components should compose or wrap MudBlazor where they add consistent product behavior, not duplicate its entire API.

Shared candidates:
- Data: AppDataGrid, pagination, sorting, empty/loading/error states.
- Forms: consistent field wrappers, validation summary, number and money inputs.
- Dialogs: confirmation and form dialogs with consistent result handling.
- Filters: search, date range, reusable filter panels.
- Feedback: alerts, snackbar conventions, loading indicators, access-denied state.
- Security: PermissionView, AuthorizedButton, authorized navigation items.
- Accounting: account/book/cost-center selectors, money display, currency and quantity inputs, fiscal-period controls, debit/credit presentation.
- Notifications: notification bell, unread badge, notification item, notification center.

Components remain focused and parameter-driven. They do not call APIs directly; data and callbacks come from the owning feature/service. Support relevant loading, empty, error, disabled, validation, keyboard, and screen-reader states. Do not generalize one-off components until a second real use case demonstrates shared value.

## 6. State management

Use a deliberate hierarchy rather than one global state container.

### Component-local state
Use component fields and parameters for transient state used by one component: dialog visibility, temporary input, selected tab, and local form interaction.

### Feature state
Introduce a feature-scoped state container only when multiple components in that feature must coordinate state or preserve a meaningful workflow. Keep page filters local or in the URL when practical.

### Application/circuit state
Only keep small cross-feature presentation context here: current-user display context, selected financial-book identifier, theme, culture preferences, and notification summary. User-specific state must be circuit-scoped, never singleton.

### Server state
Financial books, accounts, journal entries, balances, permissions, and other backend-owned data remain server-owned. Retrieve them through feature services. Any client-side cache needs explicit expiry/invalidation and is never authoritative.

Conventions:
- Expose read-only state; mutate through named methods/actions.
- Notify subscribers consistently and dispose subscriptions with component lifecycle.
- Avoid retaining large result sets or sensitive data in long-lived state.
- Use URL query parameters for shareable list state such as search, filters, sorting, and page number where appropriate.
- On financial-book changes, invalidate/reload dependent feature data and re-check access through the API.
- Do not introduce Fluxor or another state library until real feature complexity justifies it; start with explicit circuit/feature state containers.

## 7. Authentication and session boundary

The browser receives an ASP.NET Core protected authentication cookie configured as Secure, HttpOnly, SameSite=Strict, host-only, and non-sliding. The web host calls POST /api/auth/login and GET /api/auth/me to establish the authenticated subject and role display claims. API access and refresh tokens are stored only in the encrypted authentication ticket, not in localStorage, sessionStorage, or JavaScript.

The typed API client reads the current circuit principal through AuthenticationStateProvider in the circuit's dependency-injection scope and attaches the access token to server-to-server API requests. It must not resolve circuit authentication state from an IHttpClientFactory delegating-handler scope. Sign-out calls POST /api/auth/logout with the refresh token and clears the local cookie even if the API is unavailable. Login/logout form endpoints validate the browser Origin against the request origin.

### Production follow-up

The current implementation expires the web cookie with the API access token. API refresh-token rotation exists, but the web host does not yet re-issue its protected cookie after refresh. Until refresh and cookie re-issuance are implemented with concurrency protection, users must sign in again after access-token expiry.

Before multi-instance production deployment:
- persist Data Protection keys in a shared, access-controlled key store;
- implement refresh-token rotation and cookie re-issuance with single-flight/concurrency protection;
- define a shared session/token strategy if immediate cross-node revocation is required;
- configure trusted forwarded headers and HTTPS termination explicitly;
- add end-to-end CSRF, cookie, lockout, refresh-reuse, and logout tests.

## 8. Authorization and permission-aware UI

The backend is the sole authority for authorization. The UI may tailor navigation and available actions using effective permission codes, but hidden controls, route metadata, client state, or JWT display claims do not secure an operation.

Current integration:
- GET /api/auth/permissions returns effective permission codes for the authenticated user.
- GET /api/admin/permissions returns the backend permission catalog for role-management UI.
- Existing role/user management endpoints remain the source of truth for assignments and account status.
- System roles and financial-book membership roles are separate. A system permission does not automatically grant access to every book.

UI conventions:
- Use named permission constants/catalog references where available; do not scatter arbitrary permission strings.
- Razor components depend only on `IPermissionService`; they do not call the permission API or inject the state container.
- `PermissionService` owns permission retrieval, caching policy, retry behavior, and permission-expression evaluation.
- `PermissionState` is a circuit-scoped data holder only: permission snapshot, lifecycle status, error message, and change notifications.
- Register `IPermissionService` and `PermissionState` as scoped services, never singleton.
- Use `PermissionView`/`AuthorizedButton`/navigation components for presentation only.
- Model permission loading explicitly (NotLoaded, Loading, Loaded, Failed); a failed request is not a successfully loaded empty set.
- Avoid refetching permissions on every route change. Load once per authenticated circuit/session as appropriate and define invalidation after identity, role, or permission changes.
- Default to hiding sensitive actions until permission loading succeeds.
- Backend re-checks authorization on every protected operation.
- Data scope (book, branch, ownership, period, or resource boundary) is evaluated by the backend and applied to data queries.
- Sensitive actions such as posting, approving, reversing, and exporting financial data need distinct permissions and backend audit records.

The UI consumes the actual backend permission catalog. Do not invent codes to make navigation labels look consistent; coordinate catalog changes with the backend contract.

## 9. Localization, culture, and formatting

Localization is first-class. Persian is the initial/default UI language, but no feature may assume Persian is the only language.

Initial UI cultures:
- fa-IR: Persian, RTL, Jalali calendar as default date presentation, Persian digits by default.
- en-US: English, LTR, Gregorian calendar by default, Latin digits.
- ar-SA: Arabic, RTL; calendar and numbering preferences remain explicit rather than assumed.

Language, direction, calendar system, digit system, time zone, and currency display are separate preferences.

Requirements:
- Use .resx resources and stable keys for all user-facing text, validation, empty states, and notifications.
- Fall back to the default resource culture for missing translations; never show raw keys.
- Support culture switching safely within the Blazor circuit and refresh culture-sensitive components.
- Set document language/direction correctly and use logical CSS properties for RTL/LTR.
- Use a Persian-capable font (Vazirmatn for Persian) with suitable fallbacks.
- Normalize Persian, Arabic, and Latin digits for numeric input and search where appropriate.
- Keep numeric values numeric; never persist formatted strings as financial values.
- Centralize number, currency, percentage, quantity, and date formatting.
- Date-only values use date-only API semantics (for example DateOnly and an agreed ISO date representation); instants use UTC and render in the user's selected time zone.
- Calendar conversion is presentation logic unless a backend business contract explicitly requires otherwise. Test leap years and boundary dates.
- PDF/Excel export separately defines font embedding, text direction, locale, calendar, and numeric formatting.

Do not assume CultureInfo alone makes every MudBlazor date picker Jalali-aware. Select and test a calendar implementation explicitly behind ArtaFin's localized date component contract.

## 10. Notifications, realtime, and messaging UI

The UI consumes notification APIs and realtime events; delivery orchestration and provider integrations belong to the backend, not Razor components.

UI capabilities:
- notification center, unread count, grouping, filters, mark-read/archive, and navigation to a related resource;
- per-user channel preferences and history where exposed by the API;
- real-time updates through SignalR, with reconnect behavior and API refresh after reconnect;
- localized notification titles and safe display of message content.

Backend integration expectations:
- channel abstraction for in-app, SMS, email, and future push;
- asynchronous background delivery, provider abstraction, retry with backoff, rate limiting, idempotency, delivery status, and dead-letter handling;
- transactional outbox for events that must not be lost between a business transaction and notification dispatch;
- secrets outside source control and delivery/audit history with sensitive content minimized.

Do not send SMS/email directly from a Blazor component. The UI calls authorized backend endpoints for preferences or administrative template management. Realtime events are hints to refresh server-owned notification data, not the authoritative record.

## 11. Error handling, observability, and audit UX

- Provide localized handling for validation, authorization, not-found, conflict, network, and unexpected errors.
- Log technical diagnostics server-side with correlation identifiers; never expose stack traces, tokens, or provider secrets.
- Offer retries only when safe; use idempotency for sensitive commands.
- Confirm destructive or irreversible actions.
- Display audit history for sensitive financial/security operations when exposed by the backend.
- Do not claim success until the API confirms it.

## 12. Testing strategy

Build and test the complete solution:

```powershell
dotnet restore ArtaFin.sln
dotnet build ArtaFin.sln --configuration Release
dotnet test ArtaFin.sln --configuration Release
```

As the UI grows, add unit tests for feature services, state transitions, localization/formatting, and permission presentation; component tests for shared controls and RTL/LTR; integration tests for authentication and API error mapping; fail-closed permission tests; and end-to-end tests for critical accounting workflows and circuit isolation.

## 13. Current implementation and incremental migration

Already present:
- Persian RTL shell, responsive navigation, and light/dark theme state;
- cookie-based login/logout integration and typed API client;
- circuit-scoped AppState and PermissionState;
- financial-book creation, accounts, journal entries, and trial balance screens;
- role and user management screens;
- API permission retrieval and permission catalog integration.

Known gaps:
- refresh-token rotation and protected-cookie re-issuance;
- explicit permission loading/failure states and cache invalidation;
- selected financial-book persistence/revalidation and dependent-data invalidation;
- feature-oriented service/component organization and shared component contracts;
- localization resources and configurable culture/calendar/number formatting;
- Jalali date and localized money/number controls;
- UI test coverage;
- notification center, SignalR presentation integration, and backend messaging contracts.

Migration rules:
1. Preserve existing routes and behavior unless a change is intended.
2. Refactor one feature at a time; Accounts is the first reference feature.
3. Do not create empty abstractions without a concrete first consumer.
4. Keep backend architecture/contracts unchanged unless a separately reviewed API change is required.
5. After each increment, build/test, inspect the diff, and record backend dependencies as follow-ups rather than simulating them in the UI.

## 14. Local development

Run the API with the ArtaFin.Api launch profile (default HTTPS URL: https://localhost:57796), then run:

```powershell
dotnet run --project src/ArtaFin.Web
```

If the API URL differs, set Api:BaseUrl using User Secrets for the Web project. The default local API URL is configured in appsettings.json.


### Permission UI components

The shared `PermissionView` accepts exactly one authorization expression: a single `Permission`, `AnyOf`, or `AllOf` collection. It renders protected content only after the circuit permission state is successfully loaded. Its default page behavior displays loading, failure, and access-denied feedback; navigation uses `HideWhenUnavailable` and `HideWhenUnauthorized` to avoid placeholder messages in the menu.

Use `AuthorizedButton` for actions that require one permission. It hides the action by default when permission is absent or not loaded; set `HideWhenUnauthorized=false` only when a disabled affordance is intentionally preferred. These components are presentation controls only: API endpoints must continue enforcing authorization for every request.
