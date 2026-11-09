# Phase 2 — Database and EF Core

## Result

The existing MVC application is preserved. SQL Server Express at `.\SQLEXPRESS` hosts `KhayaMap.Development`. The initial EF Core migration creates the normalized business tables and the supported Identity tables. The database contains nine provinces, ten accommodation types, fifteen amenities, four municipalities, seven example suburbs, the Tenant/Landlord/Administrator roles, and optional development demonstration listings.

Seven fictional demonstration properties and eight rental units were explicitly seeded into the local development database. They are marked `IsDemonstration`, have DEMO titles, and use approximate public coordinates. Their fictional landlord is Unverified, has no password, and is locked out. There is no default administrator or default password. No photographs, real owner contacts, or identity documents are seeded.

Read the [data design](phase-2-data-design.md) for the relationship review, schema improvements, normalization, delete rules, indexes, privacy boundaries, and concurrency approach.

## Initialize a new local database

From the solution directory:

```powershell
dotnet tool restore
dotnet restore Accomodations.sln
dotnet build Accomodations.sln
dotnet run --project KhayaMap.Api --no-build --launch-profile http -- --initialize-database
```

The explicit initialization command applies pending migrations, ensures Identity roles exist, and exits. Normal web startup never creates or migrates a database. Reference data is included in the migration, so `dotnet ef database update` applies it too; the application initializer additionally provisions roles and any requested development fixtures. Do not use EnsureCreated for this application.

To opt into fictional listings as well:

```powershell
dotnet run --project KhayaMap.Api --no-build --launch-profile http -- --initialize-database --DevelopmentSeed:IncludeDemoListings=true
```

The initializer is repeatable. Reference records and unchanged demo fixtures are not duplicated. The initialization transaction covers roles and optional account/listing fixtures; migration application is a separate operation. If seeding fails after migration, correct the configuration and rerun. Run only one initializer at a time.

Both development seeding options are false by default. Setting either option outside Development is rejected. Disabling demo seeding does not delete fixtures already inserted. Use a separate clean database for production; never promote a demo database into production.

## Connection configuration

`KhayaMap.Api/appsettings.Development.json` uses Windows authentication and explicit local shared memory (`Server=lpc:.\SQLEXPRESS`). This transport stays on the same Windows computer. Local optional encryption is permitted only in Development with an explicit `lpc:` data source. `TrustServerCertificate` remains false. SQL Server's transport was verified as `Shared memory`.

The local SQL instance has an untrusted self-signed certificate; a mandatory encrypted connection correctly failed validation. The application never bypasses that validation. Remote or non-Development connections must use mandatory/strict encryption and a valid trusted SQL certificate. Infrastructure rejects `TrustServerCertificate=true`, and it rejects optional encryption outside the explicit local Development case. The local shared-memory check does not claim to validate production SQL TLS.

Override connection settings with environment configuration or API user secrets, never committed credentials. For a remote SQL Server with a trusted certificate, an example without credentials is:

```powershell
$env:ConnectionStrings__KhayaMap = 'Server=tcp:your-sql-host,1433;Database=KhayaMap;Integrated Security=true;Encrypt=true;TrustServerCertificate=false;Connect Timeout=5'
```

This environment value applies to the current shell and its child processes. Remove it with `Remove-Item Env:ConnectionStrings__KhayaMap` when returning to local defaults. Production deployment should apply reviewed migrations through a controlled deployment step, using a principal with appropriate permissions; the runtime principal need not be able to create databases.

## Optional Development administrator

Admin seeding is disabled by default. The API has a UserSecretsId for per-user development secrets. Supply `DevelopmentSeed:Admin:Email` and `DevelopmentSeed:Admin:Password` through user secrets or environment configuration before explicitly enabling `DevelopmentSeed:Admin:Enabled`. Do not put credentials in command arguments, appsettings, documentation, or source control. Identity validates and hashes the supplied password; minimum length is twelve, with its standard complexity checks.

Once those two secret values are configured:

```powershell
dotnet run --project KhayaMap.Api --no-build --launch-profile http -- --initialize-database --DevelopmentSeed:Admin:Enabled=true
```

Missing credentials fail clearly. Repeating initialization for an already-provisioned administrator does not reset its password. The initializer refuses to elevate an existing ordinary account. It neither marks emails confirmed nor marks landlords verified. Login, account recovery, MFA, and authorization workflows remain Phase 5 work; this only provisions Identity storage and an optional local account. No actual admin account was created in the development database during this work. The integration test creates its own randomly credentialed admin only inside its disposable database.

## Run both applications

Start in separate terminals:

```powershell
dotnet run --project KhayaMap.Api --no-build --launch-profile http
```

```powershell
dotnet run --project Accomodations --no-build --launch-profile http
```

- MVC home: http://localhost:5072/
- Existing MVC diagnostics: http://localhost:5072/Diagnostics
- API liveness: http://localhost:5081/api/v1/health
- Database readiness: http://localhost:5081/api/v1/health/ready

The readiness request follows Controller → Application service → repository interface → Infrastructure repository → SQL Server. It returns a transport DTO, never entities, private address fields, SQL exceptions, or connection strings. It checks database access, pending migrations, and the province seed. Ready returns 200; database/schema unavailability returns 503. Liveness remains independent of the database. The existing MVC diagnostic page intentionally continues to check API liveness, not database readiness.

Development HTTP profiles remain available for local checks. The root README documents local HTTPS profiles and certificate trust. No HTTPS certificate callback is disabled. Browser HTTPS rendering has not been tested in this phase.

## Migrations and tests

```powershell
dotnet ef migrations list --project KhayaMap.Infrastructure --startup-project KhayaMap.Api -- --environment Development
dotnet ef migrations has-pending-model-changes --project KhayaMap.Infrastructure --startup-project KhayaMap.Api -- --environment Development
dotnet test KhayaMap.Tests --no-restore
```

To add a future reviewed model change:

```powershell
dotnet ef migrations add MeaningfulChangeName --project KhayaMap.Infrastructure --startup-project KhayaMap.Api --output-dir Migrations -- --environment Development
```

Tests run against actual SQL Server, not EF's in-memory provider. Each run creates a unique `KhayaMap_Test_<guid>` database, applies the real migration, and removes that exact database afterward. Override the server using `KHAYAMAP_TEST_CONNECTION`; its configured database name is replaced by the generated test name. See [test details](../KhayaMap.Tests/README.md). The test principal needs create/drop-database permission.

## Packages added

| Location | Package/tool | Version | Purpose |
| --- | --- | --- | --- |
| Domain | Microsoft.Extensions.Identity.Stores | 8.0.33 | Supported Identity user base, without EF Core |
| Infrastructure | Microsoft.EntityFrameworkCore.SqlServer | 8.0.33 | SQL Server context, relational mappings, provider |
| Infrastructure | Microsoft.AspNetCore.Identity.EntityFrameworkCore | 8.0.33 | Supported Identity schema and stores |
| Infrastructure | Microsoft.Extensions.Hosting.Abstractions | 8.0.1 | Development-environment seeding guard |
| API | Microsoft.EntityFrameworkCore.Design | 8.0.33 | Migration startup tooling; private dependency |
| Local tool manifest | dotnet-ef | 8.0.33 | Repeatable solution-local migration commands |
| Tests | Microsoft.NET.Test.Sdk | 17.14.1 | Test discovery and execution |
| Tests | xunit | 2.9.3 | Test framework |
| Tests | xunit.runner.visualstudio | 3.1.5 | VSTest adapter; private dependency |

The tests reference the ASP.NET Core shared framework for hosting/configuration test support. No EF package was added to MVC or Shared.Contracts. No test packages were added to production projects.

## Files created and modified

Created:

- `.config/dotnet-tools.json`: local EF CLI version.
- `KhayaMap.Domain/Entities/`: business entities and the supported ApplicationUser extension, grouped in fourteen files.
- `KhayaMap.Domain/Enums/ListingEnums.cs`: controlled states and categories.
- `KhayaMap.Infrastructure/Data/`: DbContext, migration-managed reference seeds, explicit initializer, and guarded demo seed.
- `KhayaMap.Infrastructure/Configurations/`: explicit IEntityTypeConfiguration implementations for every application entity, grouped by concern, with shared mapping helpers.
- `KhayaMap.Infrastructure/Migrations/20261108210033_InitialSchema.cs`, its designer, and `KhayaMapDbContextModelSnapshot.cs`.
- `KhayaMap.Infrastructure/DependencyInjection.cs` and `Repositories/DatabaseReadinessRepository.cs`.
- `KhayaMap.Application/Interfaces/Repositories/IDatabaseReadinessRepository.cs`, service interfaces for readiness and initialization, and `Services/DatabaseReadinessService.cs`.
- `KhayaMap.Shared.Contracts/Responses/DatabaseReadinessResponse.cs`.
- `KhayaMap.Api/Controllers/ReadinessController.cs` and `appsettings.Development.json`.
- `KhayaMap.Tests/Integration/SqlServerFixture.cs`, `DatabaseTests.cs`, and `Unit/ConnectionConfigurationTests.cs`.
- `docs/phase-2-data-design.md` and this guide.

Modified:

- Domain, Infrastructure, API, and Tests project files: package/framework/project references; API user-secret identifier.
- `KhayaMap.Api/Program.cs`: Infrastructure DI and explicit initialization switch.
- `KhayaMap.Api/appsettings.json`: SQL command logging threshold.
- `.gitignore`: test-output exclusion.
- Root and Tests READMEs: current state and run instructions.

MVC source and the existing solution/project names were preserved throughout Phase 2.

## Verification record

The build completed with zero warnings and zero errors. The generated migration applied to SQL Server Express, and `has-pending-model-changes` reported no model differences. SQL checks confirmed nine provinces, ten accommodation types, fifteen amenities, seven demonstration properties, eight units, one applied migration, zero verified landlords, and zero seeded development administrators.

HTTP smoke checks exercised API liveness/readiness and MVC Home/Privacy/Diagnostics. A separate API process pointed at a missing database returned liveness 200 and readiness 503 without creating the missing database. The test suite checks actual SQL Server constraints and concurrency, initialization guards, Identity hashing, and connection policy. All 28 tests passed with zero failures and zero skips.

Commands executed included SQL instance/service inspection, read-only `sqlcmd` checks, package additions and restore, tool-manifest creation/tool installation, the EF migration-add command, explicit database initialization, solution builds, model consistency checks, SQL Server tests, application run commands, and PowerShell HTTP probes. Network/package and Windows SQL/key access required the normal user permission path. Initial build issues were fixed. Two first-run uniqueness tests were corrected to avoid EF tracking fixup and directly test SQL constraints; no constraints were weakened.

No browser visual check, remote SQL TLS check, or production deployment is claimed. Authentication endpoints, ownership policies, listing approval workflows, scheduling overlap protection, and review eligibility are intentionally deferred to their specified phases. SQL constraints alone do not establish those business rules. No payment or mobile functionality was introduced. Phase 3 requires approval.

## References

- [Microsoft SQL Server provider documentation](https://learn.microsoft.com/en-us/ef/core/providers/sql-server/)
- [Identity model customization](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/customize-identity-model?view=aspnetcore-8.0)
- [EF Core delete behavior](https://learn.microsoft.com/en-us/ef/core/saving/cascade-delete)
- [SQL connection protocols](https://learn.microsoft.com/en-us/sql/sql-server/connect-to-database-engine)
- [SqlClient connection and certificate settings](https://learn.microsoft.com/sql/connect/ado-net/connection-string-syntax)
