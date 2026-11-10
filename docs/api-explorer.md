# KhayaMap API explorer

Swagger UI is available in Development at **https://localhost:7081/swagger**. The HTTPS API launch profile opens it automatically when the launcher supports opening a browser.

```powershell
dotnet run --project KhayaMap.Api --launch-profile https
```

Stop the running API with **Ctrl+C** before rebuilding. Start MVC separately when needed; Swagger works without MVC. The OpenAPI document is at `/swagger/v1/swagger.json`.

## Sign in and test protected endpoints

1. Expand **Accounts → POST /api/v1/auth/login**, select **Try it out**, and enter your registered email and password. Execute the request.
2. Copy only `accessToken` from the successful response. The API uses an opaque Identity bearer token, not a JWT.
3. Select **Authorize** at the top, paste the token without the `Bearer ` prefix, and select **Authorize**, then **Close**.
4. Try **GET /api/v1/auth/me**. A successful request returns your own profile. Tenant and landlord endpoints require the corresponding account role; their descriptions show the required policy.
5. Use **Authorize → Logout** to clear Swagger's token. Reloading the page also clears it. To revoke the API session itself, call **POST /api/v1/auth/logout**; this invalidates that user's existing tokens. Tokens otherwise expire after 30 minutes.

Public discovery and registration/login do not require authorization. HTTP 401 means sign-in is required or the token is invalid/expired/revoked; HTTP 403 means the signed-in account lacks permission. Ownership checks still apply, and foreign private resources can return 404.

**Try it out executes real requests against the selected API instance.** Creating accounts, changing listings and managing viewings changes that instance's database. Viewing creation still requires a published non-demo unit; Phase 9 administrator endpoints can approve eligible submitted listings when authorized; Swagger does not grant roles.

## Maintenance and verification

The existing Swashbuckle package is retained. `OpenApi/OpenApiConfiguration.cs` defines the document and bearer scheme. `AuthorizationOperationFilter` reads endpoint metadata to mark only protected operations, respecting anonymous access and controller/action policies. Login has an explicit token-response schema. These are documentation settings; runtime authentication and authorization remain enforced by the API.

Swagger UI and the OpenAPI document remain enabled only in Development. Authorization persistence is disabled. No tokens, passwords or default admin credentials are stored in source.

`./tools/browser-qa/verify-phase7.ps1` runs Swagger checks alongside the isolated viewing flow. `swagger-checks.mjs` checks document generation, public/protected metadata, the login schema, bearer authorization through the actual UI, authenticated **Try it out**, and token clearing after reload. All generated accounts live in the wrapper's temporary database, which it removes afterward.

Configuration follows [Swashbuckle's security documentation](https://github.com/domaindrivendev/Swashbuckle.AspNetCore/blob/v9.0.6/README.md#add-security-definitions-and-requirements).

Phase 8 adds the `Favourites` and `Community` groups. Public approved questions are anonymous; submission and private histories require Tenant, landlord replies require Landlord, and the community moderation queue/decisions require Administrator. See the [community guide](phase-8-community.md) for eligibility and moderation rules. Phase 9 adds separate Administrator-only report investigation/resolution endpoints.

Verified on 9 November 2026: solution build succeeded with zero warnings/errors; the Swagger document and actual UI authorization/HTTP execution checks passed, followed by the complete viewing browser flow. Verification servers and generated databases were cleaned up. The normal API was left stopped to avoid locking future builds.

Phase 9 adds the administrator dashboard, listing moderation and shared property editor, landlord verification, reports, users, audit and reference-data operations under `/api/v1/admin`. Landlords request and view verification under `/api/v1/landlord/verification`. See the [admin and trust guide](phase-9-admin-trust.md) for provisioning a separate administrator through local User Secrets, versioned decisions and privacy boundaries. The Phase 9 browser wrapper checks administrative OpenAPI security metadata and actual role enforcement.
