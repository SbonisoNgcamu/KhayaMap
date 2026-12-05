# Eduze — Phase 9

Eduze (formerly KhayaMap) retains the existing technical project names and configuration keys for compatibility.

South African accommodation platform. Phase 9 adds the administrator dashboard, listing approval, landlord verification, private report resolution, account suspension, reference data management and administrative editing of house details, locations and photos.

See the [Phase 9 admin and trust guide](docs/phase-9-admin-trust.md) for administrator setup, approval steps, architecture, routes and verification. Open `/Admin` after signing in as an administrator. Phase 8 is merged and pushed to main at `3c86216`; Phase 9 is merged into `main`; its implementation branch is `feature/admin-trust`. Phase 10 is release and controlled-pilot preparation.

See the [Phase 8 guide](docs/phase-8-community.md) for favourites, completed-viewing reviews/ratings, questions/replies and community moderation.

See the [Phase 7 guide](docs/phase-7-viewing-requests.md) for the roadmap, maintainable layer boundaries, scheduling policy, privacy, routes and verification. Tenant viewings are at `/Viewings`, landlord management at `/Viewings/Landlord`, and notifications at `/Notifications`. Only published non-demo units accept requests; new listings can now be reviewed and approved through the Phase 9 administrator workspace.

See the [Phase 6 guide](docs/phase-6-landlord-management.md) for the workflow, API routes, storage, state rules, limits and verification. Landlords can open `/Landlord` after signing in. Submission keeps a listing private until approval; administrator approval is available through the Phase 9 workspace.

See the [Phase 5 guide](docs/phase-5-authentication.md) for account routes, security decisions, HTTPS setup, verification and deployment limits. Account pages require HTTPS; start both applications with their HTTPS profiles.

See the [Phase 4 guide](docs/phase-4-property-details.md) for the new pages, image storage, verification, and the plan for future admin management of locations, photos, and details.

See the [Phase 3 guide](docs/phase-3-discovery.md) for the new experience, routes, filters, dependencies, run commands, verification, and remaining work.

See the [Phase 2 run guide](docs/phase-2-run-guide.md) for setup, seeding, package versions, changed files, commands, and verification results. The [data design](docs/phase-2-data-design.md) explains the relationships and integrity decisions.

## Existing workspace

The original `Accomodations.sln` and `Accomodations/Accomodations.csproj` are preserved, including Home, Privacy, Bootstrap, static assets, and existing launch profiles. The MVC project remains named Accomodations to avoid an unnecessary rename. It fills the planned KhayaMap.Web role.

Inspection found SDKs 6.0.428 and 9.0.319 and ASP.NET Core runtime 8.0.32. All projects target the existing `net8.0`; SDK 9 builds them successfully. Phase 2 verified SQL Server Express and applied the schema to `KhayaMap.Development`. Git excludes local package caches, build output, uploaded images, database files and local secrets; database setup follows the run guides after cloning.

## Projects and dependency direction

```text
Accomodations (MVC) ---------> KhayaMap.Shared.Contracts
KhayaMap.Api ---------------> Application, Infrastructure, Shared.Contracts
KhayaMap.Infrastructure ----> Application
KhayaMap.Application -------> Domain, Shared.Contracts
KhayaMap.Domain ------------> no project dependencies
KhayaMap.Shared.Contracts --> no project dependencies
KhayaMap.Tests -------------> Application, Shared.Contracts, Infrastructure
```

The API is the composition root for Application services and Infrastructure implementations. Infrastructure registers the SQL Server DbContext, Identity stores, initializer, readiness repository, and Application readiness service. MVC still references only Contracts and calls the API through its typed client. No controllers access EF entities or DbContext.

The xUnit test project exercises actual SQL Server migrations and relational behavior against uniquely named temporary databases. See [test instructions](KhayaMap.Tests/README.md).

## Run locally

The API includes [Swagger UI and bearer-token testing](docs/api-explorer.md) at https://localhost:7081/swagger in Development. Sign in through `/api/v1/auth/login`, then paste the returned `accessToken` into **Authorize** to test protected endpoints.

From this directory, restore tools and build. On a fresh machine, follow the database initialization command in the Phase 2 guide before starting the API:

```powershell
dotnet tool restore
dotnet build Accomodations.sln
```

Start each application in a separate terminal:

```powershell
dotnet run --project KhayaMap.Api --no-build --launch-profile https
```

```powershell
dotnet run --project Accomodations --no-build --launch-profile https
```

- MVC home: https://localhost:7290/
- MVC registration/profile: https://localhost:7290/Account/Register
- MVC diagnostics: https://localhost:7290/Diagnostics
- API liveness: https://localhost:7081/api/v1/health
- Database readiness: https://localhost:7081/api/v1/health/ready

The diagnostic page makes a server-side request using `IHealthApiClient`, displays the shared response DTO, and handles connection failures/timeouts/malformed JSON with a friendly HTTP 503 page. Request cancellation is propagated. The client timeout is five seconds. Liveness does **not** assert database readiness.

Local HTTP is permitted only in Development for this foundation check. HTTPS redirection and HSTS remain enabled outside Development. To use local HTTPS, trust the development certificate with `dotnet dev-certs https --trust`, run both projects with `--launch-profile https`, and set the MVC terminal configuration before starting it:

```powershell
$env:KhayaMapApi__BaseUrl = 'https://localhost:7081/'
dotnet run --project Accomodations --no-build --launch-profile https
```

MVC HTTPS URL: https://localhost:7290/. API HTTPS URL: https://localhost:7081/. Certificate validation is never bypassed. Outside Development, configure `KhayaMapApi__BaseUrl` to the deployed HTTPS API origin. Do not commit credentials. No CORS configuration is needed for server-to-server HTTP calls.

## Phase 1 file record

Modified existing files:

- `Accomodations.sln`: includes six new projects.
- `Accomodations/Accomodations.csproj`: references only Shared.Contracts.
- `Accomodations/Program.cs`: typed client, validated options, Development HTTP support.
- `Accomodations/appsettings.json` and `appsettings.Development.json`: configurable API URL.
- `Accomodations/Views/Shared/_Layout.cshtml`: diagnostics navigation link.

Created files:

- `.gitignore` and this README.
- Six `KhayaMap.*/KhayaMap.*.csproj` files.
- `KhayaMap.Api/Program.cs`, `appsettings.json`, `Properties/launchSettings.json`, and `Controllers/HealthController.cs`.
- `KhayaMap.Shared.Contracts/Responses/HealthResponse.cs`.
- `Accomodations/Services/IHealthApiClient.cs`, `HealthApiClient.cs`, and `KhayaMapApiOptions.cs`.
- `Accomodations/Controllers/DiagnosticsController.cs`.
- `Accomodations/ViewModels/DiagnosticsViewModel.cs`.
- `Accomodations/Views/Diagnostics/Index.cshtml`.
- `KhayaMap.Tests/README.md`.

No NuGet packages were added during Phase 1. Phase 2 packages are listed in its run guide.

## Phase 1 validation record

Executed `dotnet --info`, file inspection, tooling discovery, `dotnet new list xunit`, `dotnet sln Accomodations.sln add` for the six projects, and `dotnet add ... reference ...` for the dependency graph above. The CLI required permission to initialize its per-user tooling files. The MVC smoke run required access to Windows-protected development keys; no security settings were weakened.

`dotnet build Accomodations.sln --nologo` succeeded with **0 warnings and 0 errors**. Both applications were started using the HTTP run commands above. PowerShell `Invoke-WebRequest` checks confirmed:

- API health: HTTP 200, `Healthy` and `KhayaMap.Api` in JSON.
- MVC home and Privacy: HTTP 200.
- MVC diagnostics: HTTP 200 with “API connection successful” and the API service name.
- After stopping the API, diagnostics: HTTP 503 with the friendly outage message.

An initial API launch preceded build completion and failed to find the executable; relaunch after the successful build worked. Both verification servers were stopped afterward. These are HTTP smoke checks; no browser rendering, HTTPS run, unit tests, or database tests are claimed.

## Phase 2

Phase 2 was approved and implemented. Its [run guide](docs/phase-2-run-guide.md) records the database deliverable. Phase 3 was subsequently approved and adds public discovery; see its guide above. No payments or mobile app have been added.
