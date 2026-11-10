# Automated checks

Run from the solution root:

```powershell
dotnet test KhayaMap.Tests
```

The fixture uses SQL Server Express with Windows authentication by default. To select another SQL Server, set `KHAYAMAP_TEST_CONNECTION` in the test process environment. The fixture always replaces the configured database name with a unique `KhayaMap_Test_<guid>` name, applies the real migrations, seeds fixtures, runs relational checks, and removes only that exact database afterward. The SQL principal needs permission to create and drop its test database. Do not put passwords in source or test command arguments.

Tests fail if SQL Server is unavailable; they do not silently skip relational checks or substitute the EF in-memory provider. Normal completion removes the temporary database. If the test host is forcibly terminated, inspect the leftover database name before manually cleaning it up.

Coverage includes migrations/reference data, seeds, Identity admin hashing, connection policy, readiness, relational constraints and rowversion concurrency; discovery filters/grouping/privacy/pagination and the 200-pin cap; public details and images; accounts; landlord management and processed uploads; and Phase 7 viewing windows, lifecycle, participant privacy, simultaneous duplicates/confirmations, availability, notifications, expiry and pagination. The combined suite has 153 cases, including Phase 8 community submission/moderation and Phase 9 administrator/trust operations.

`LocalFileStorageTests` uses generated temporary directories and removes its own files. Gallery browser tests use the isolated database/media wrapper described in [Phase 4](../docs/phase-4-property-details.md); they never add fake photos to the development database.

Account browser verification uses `./tools/browser-qa/verify-phase5.ps1` with an isolated database and trusted HTTPS certificate. See [Phase 5](../docs/phase-5-authentication.md) for the routes, session design and checks. No test account is added to the development database.

Landlord browser verification uses `./tools/browser-qa/verify-phase6.ps1` with its own database and generated media directory. See [Phase 6](../docs/phase-6-landlord-management.md) for coverage and cleanup. Generated raster fixtures are explicitly labeled and never enter development listings. Run SQL tests and browser tests sequentially on memory-constrained machines; idle build servers can be released with `dotnet build-server shutdown`.

Viewing browser verification uses `./tools/browser-qa/verify-phase7.ps1`; see [Phase 7](../docs/phase-7-viewing-requests.md). It creates published fixtures only in its regex-validated generated database, exercises real tenant/landlord interactions over trusted HTTPS and cleans up its servers/database. There is no public approval bypass. Unit rules use explicit clock values; SQL concurrency tests use separate scoped contexts and transaction-owned participant locks.

Community browser verification uses `./tools/browser-qa/verify-phase8.ps1`; see [Phase 8](../docs/phase-8-community.md). Its moderator and synthetic listing exist only in its generated temporary database. Coverage includes real tenant/landlord/moderator forms, pending/public boundaries, reviews and ratings, questions/replies, private reports, CSRF, escaped text, Swagger authorization metadata and responsive layouts. The Phase 8 suite had 130 cases: the previous 106 plus 12 pure community-rule and 12 SQL-backed community cases.

Administrative browser verification uses `./tools/browser-qa/verify-phase9.ps1`; see [Phase 9](../docs/phase-9-admin-trust.md). The full suite now has **153 cases**: the previous 130 plus 13 administrative-rule and 10 SQL-backed administrative cases. The browser wrapper provisions an administrator only in its generated database and exercises real property submission/approval, shared editor details/location/photo changes, verification, report resolution, account suspension/session revocation, reference creation, authorization/CSRF and desktop/mobile layouts. Its owned servers, database and generated media are cleaned up afterward.
