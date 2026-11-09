# Phase 5 — Authentication and profiles

Phase 5 adds tenant and landlord registration, Identity password sign-in, logout, private account profiles, landlord profile editing, authorization policies, and MVC-to-API authentication. Discovery and property details stay public. No new database tables, migration, NuGet/npm dependency, project rename, hosting deployment, property editor or administrator screen was needed.

## Account flow

```mermaid
sequenceDiagram
    participant Browser
    participant MVC
    participant API
    participant Identity as Identity / SQL Server
    Browser->>MVC: HTTPS form + anti-forgery token
    MVC->>API: HTTPS JSON credentials
    API->>Identity: Validate hash, lockout, roles
    API-->>MVC: Framework-protected opaque bearer token
    MVC-->>Browser: Secure HttpOnly cookie with session reference
    Browser->>MVC: Profile request + cookie
    MVC->>API: Bearer token from server ticket store
    API->>Identity: Recheck security stamp, lockout and current roles
    API-->>MVC: Private profile DTO
    MVC-->>Browser: Rendered profile
```

MVC references only Shared.Contracts. `AccountApiClient` makes per-request Authorization headers; it does not use pooled cookies, shared default bearer headers or browser token storage. MVC's `ITicketStore` stores serialized tickets and their API access tokens in a bounded in-process cache. The browser gets only a Data-Protection-protected random session reference. Browser cookies use `__Host-` names, HttpOnly, Secure, SameSite=Strict, Path=/, and no Domain attribute. MVC tickets are nonpersistent, do not slide or refresh, and expire shortly before the API's 30-minute access token.

The API uses ASP.NET Core's built-in `AddBearerToken` handler, not JWTs or custom token encryption. It emits the framework's token response, including a refresh token, but no refresh endpoint is mapped in this phase and MVC discards the refresh token. Reauthentication is required when the session expires. A future mobile client can call the same versioned HTTPS API and keep its access token in platform secure storage; this phase does not implement MAUI, OAuth/OIDC or a mobile refresh flow.

Each authenticated API call reloads the Identity user, checks lockout and the token's security stamp, and rebuilds the principal with current persisted roles before authorization. Logout changes the security stamp, invalidating all existing access tokens for that account. MVC also removes its server ticket and expires the cookie, preventing cookie replay. Other MVC sessions discover revocation on their next account/API operation. If the API is unreachable during logout, the current browser session is still removed and a message explains that other sessions may remain usable until their 30-minute expiry.

## Routes and authority

| Route | Access and behavior |
| --- | --- |
| `POST /api/v1/auth/register` | Anonymous JSON; 201 success, generic 400 failure; Tenant or Landlord only |
| `POST /api/v1/auth/login` | Anonymous JSON; framework bearer response or generic 401 |
| `GET /api/v1/auth/me` | Bearer; current user's private profile only |
| `PUT /api/v1/auth/me` | Bearer; current user's allowed profile fields, 204 success, 409 stale edit |
| `POST /api/v1/auth/logout` | Bearer; revoke account sessions, 204 |
| `/Account/Register`, `/Account/Login` | HTTPS MVC GET/POST forms |
| `/Account/Profile` | Authenticated HTTPS MVC GET/POST |
| `/Account/Logout` | Authenticated HTTPS POST with anti-forgery token; GET is 405 |
| `/Account/AccessDenied` | Friendly 403 page |

Registration atomically creates an Identity user, personal profile, one approved self-service role, and an unverified landlord profile when selected. An invalid enum cannot select Administrator. Unknown posted identifiers, role lists, verification statuses or Identity flags have no binding target. Duplicate addresses use the same public registration failure as other account creation failures. Passwords require 12–128 characters and Identity's uppercase, lowercase, digit and symbol rules. Password values are cleared on failed MVC redisplay. Failed sign-in uses a generic message; unknown accounts perform a dummy hash check. Identity locks an account for 15 minutes after five failed password attempts. The locked demonstration landlord remains passwordless, locked and unverified. Accounts with two-factor enabled fail closed because a two-factor sign-in flow is not yet implemented.

Both applications register `Tenant`, `Landlord` and `Administrator` policies requiring the corresponding persisted role. This phase uses `[Authorize]` for private account operations; feature-specific role policies will protect the landlord and admin endpoints when those features are implemented. Guest means anonymous and is not a stored role. No public role-assignment endpoint exists. Administrator provisioning remains the explicit, secret-based initializer documented in Phase 2; it refuses to elevate an existing ordinary account. Administrative role editing belongs in the later admin feature with auditing and appropriate authorization.

Profile ownership always comes from the authenticated NameIdentifier. The update DTO contains no user ID, role, email-change, verification or profile-image fields. Personal profiles contain first name, last name and optional private phone. Landlords can edit their public display name, description and optional listing contact number; this does not verify the account or publish accommodation. Existing rowversions protect profile and landlord updates, including phone-only changes, against stale forms. Seeded administrators can create their missing personal profile on first save. Razor escapes stored text. Email and phone ownership are not verified in this phase.

## Transport and abuse protection

Account controllers require HTTPS even in Development. Insecure account GETs redirect to HTTPS; insecure account POSTs are rejected. `AccountApi:BaseUrl` is validated as HTTPS in every environment and the dedicated HttpClient does not follow redirects or bypass certificate validation. Public discovery may continue to use local HTTP in Development. All MVC state-changing actions have automatic anti-forgery validation. The API accepts bearer Authorization headers and JSON bodies, does not issue authentication cookies, and enables no cross-origin browser access.

Account form bodies are capped at 16 KiB. MVC account POSTs share a 15-request/minute fixed window per directly connected IP. API registration, login and profile writes share 30 requests/minute per directly connected IP. Rejection is 429 with Retry-After. The API's per-IP bucket is shared by users of a single MVC instance, so these conservative development limits need capacity planning before a pilot; Identity lockout additionally applies per account. Responses for account actions are not stored by browser caches. Logs added by this phase contain only failure categories, never credential/token/profile payloads.

## Run locally

Use the existing SQL Express connection and initialize reference data/roles once on a fresh database:

```powershell
dotnet build Accomodations.sln
dotnet run --project KhayaMap.Api --no-build --launch-profile http -- --initialize-database
dotnet dev-certs https --check --trust
```

If no trusted development certificate is present, create/trust one with `dotnet dev-certs https --trust`. Start **both projects with their HTTPS profiles**, in separate terminals:

```powershell
dotnet run --project KhayaMap.Api --no-build --launch-profile https
```

```powershell
dotnet run --project Accomodations --no-build --launch-profile https
```

Open `https://localhost:7290/Account/Register`. Sign up as a tenant or landlord, sign in, edit your profile, and sign out. MVC's `AccountApi:BaseUrl` defaults to `https://localhost:7081/`; override it with `AccountApi__BaseUrl` when using another API HTTPS address. `KhayaMapApi:BaseUrl` independently controls public reads. HTTP account redirects use the development profile ports (MVC 7290, API 7081); set `HttpsPort` per process for custom ports. Keep HTTPS listeners running when using HTTP discovery links to account pages.

Both project launch profiles now list `https` first. The retained `http` profile also starts the HTTPS listener so an existing IDE selection cannot leave account requests without an HTTPS API. Restart running processes after changing launch profiles. If discovery works but registration says the account service is unavailable, check `https://localhost:7081/api/v1/health/ready`: HTTP readiness on port 5081 alone does not establish that the account transport is available.

## Verification

```powershell
dotnet build Accomodations.sln --no-restore
dotnet test KhayaMap.Tests --no-build --no-restore
dotnet ef migrations has-pending-model-changes --project KhayaMap.Infrastructure --startup-project KhayaMap.Api --no-build
npm.cmd ci --prefix tools/browser-qa
./tools/browser-qa/verify-phase5.ps1
```

The SQL tests use real migrations and temporary databases, not EF InMemory. Account coverage includes hashed passwords, tenant/landlord roles and profiles, invalid role and weak-password rejection, duplicate emails, lockout, reset of failed attempts, stamp revocation, current-role reload, isolation and stale versions, seeded administrator profiles, and the locked demo account. The combined suite has 66 cases.

The browser wrapper uses its own generated `KhayaMap_Test_Accounts_<guid>` database, existing trusted development certificate, HTTPS API/MVC listeners on 5481/5472, and HTTP listeners on 5480/5471 for redirect checks. It never creates test accounts in `KhayaMap.Development`. It restores its process environment, stops only its owned servers and drops only its generated test database in `finally`. Chrome is the existing Playwright Core browser channel; TLS validation stays enabled. Screenshots and server logs are under ignored `artifacts/phase-5/`.

Browser checks cover HTTPS redirects and insecure POST rejection, tenant/landlord registration/sign-in, anonymous and fabricated-token rejection, safe return URLs, cookie attributes and no browser token storage, CSRF rejection for login/profile/logout, GET logout rejection, persistence and stale edits, owner/role/verification tampering, escaped text, all-session revocation and cookie replay, blank password redisplay, rate limiting, and mobile overflow.

Verified on 9 November 2026: solution build succeeded with zero warnings/errors; all 66 xUnit cases passed with zero skips; EF reported no pending model changes; the final trusted-HTTPS browser run passed. Desktop and mobile screenshots were visually inspected. Earlier browser attempts exposed a Node-only certificate-trust issue and an assertion expecting 400 where the framework correctly returns 403 for insecure POSTs; the final harness uses Chrome's trusted certificate handling and checks 403. No TLS bypass was introduced.

## Deployment limits and next phase

This is a single-MVC-instance session store: restart or cache eviction signs users out; it is not a distributed or durable session service. Before scaling out, replace it with a protected shared ticket store, persist and protect appropriate Data Protection key rings for each application, and configure trusted reverse proxies, HTTPS forwarding, allowed hosts and rate limits. No forwarded client-IP header is blindly trusted. API restarts retain token validity only when their Data Protection keys remain available.

Account recovery, email confirmation, verified phone ownership, password/email changes, two-factor flows, account deletion and operational retention/support procedures remain launch work. The implementation is not a claim of public-launch readiness.

Phase 6 is landlord property management: dashboard, property/unit creation, locations, amenities, image uploads, price/availability editing and submission. The [Phase 4 admin design](phase-4-property-details.md) still applies: later administrators will manage locations, house details and photos with role checks, ownership/resource checks where appropriate, concurrency, moderation and audit records. No public profile form can perform those operations.

## Changed files

- Contracts: `Requests/AccountRequests.cs`, `Responses/AccountResponse.cs`.
- Application: `Interfaces/Services/IAccountService.cs`.
- Infrastructure: `Identity/AccountService.cs` and its DI registration.
- API: `Controllers/AccountsController.cs`, Program authentication, authorization, stamp/role validation and rate limits.
- MVC: Program, `AccountApiOptions`, `AccountApiClient`, `ServerTicketStore`, `AccountController`, account view models, account views/CSS, navigation, home landlord call to action, privacy notice, API configuration.
- Tests: `Integration/AccountTests.cs`, `tools/browser-qa/verify-accounts.mjs`, `verify-phase5.ps1`.
- Documentation: this guide and the root/test READMEs.

## Framework references

- [ASP.NET Core Identity API authentication and opaque bearer tokens](https://learn.microsoft.com/aspnet/core/security/authentication/identity-api-authorization?view=aspnetcore-8.0)
- [Cookie authentication and server ticket stores](https://learn.microsoft.com/dotnet/api/microsoft.aspnetcore.authentication.cookies.cookieauthenticationoptions.sessionstore?view=aspnetcore-8.0)
- [ASP.NET Core anti-forgery](https://learn.microsoft.com/aspnet/core/security/anti-request-forgery?view=aspnetcore-8.0)
