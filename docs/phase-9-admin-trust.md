# Phase 9 — Admin and trust

Phase 8 was merged and pushed to `main` at `3c86216`. Phase 9 is implemented and merged into `main` from `feature/admin-trust`. Phase 10 remains the security, accessibility, performance, deployment and controlled-pilot review. No package, table or migration is added in Phase 9.

## Administrator setup

No administrator was created in the normal development database by this work. Use a separate, unused email address; the initializer deliberately refuses to elevate an existing ordinary account.

1. In Visual Studio, right-click **KhayaMap.Api → Manage User Secrets**. Add these settings to the local secrets file, preserving any existing settings and replacing the placeholders locally:

   ```json
   {
     "DevelopmentSeed": {
       "Admin": {
         "Enabled": true,
         "Email": "<separate unused administrator email>",
         "Password": "<your unique strong password>"
       }
     }
   }
   ```

   Use at least 12 characters with uppercase, lowercase, a number and a symbol. Never commit the password or paste it into chat or command arguments.

2. Stop running API/MVC instances before building. From the solution root, build, then run the explicit initializer:

   ```powershell
   dotnet build Accomodations.sln
   dotnet run --project KhayaMap.Api --no-build --launch-profile https -- --initialize-database
   ```

3. Set `DevelopmentSeed:Admin:Enabled` back to `false` in User Secrets after provisioning. Start API and MVC in separate terminals:

   ```powershell
   dotnet run --project KhayaMap.Api --no-build --launch-profile https
   ```

   ```powershell
   dotnet run --project Accomodations --no-build --launch-profile https
   ```

4. Sign in with the administrator account at `https://localhost:7290/Account/Login`, then open **Admin** or `https://localhost:7290/Admin`.

Normal application startup does not initialize or seed the database. No default password, public role-assignment endpoint or ordinary-account elevation is introduced.

## Approving and managing a property

A landlord creates a real property, adds its details, address, South African map pin, available unit/prices and a readable cover photo, then submits it. Submission keeps it private in **PendingApproval**.

Open **Admin → Listing approvals → Review**. Inspect the private address/pin, owner, photos, units, costs and submission checks. **Edit property** opens the shared editor for details, location, amenities, units, availability and processed photos. Content edits require returning a submitted listing to Draft first. The landlord can then submit it again. Administrators can also create a Draft for an existing landlord through **Create property**.

Choose **Approve** and provide a reason. Approval rechecks the current owner, unit availability, reference data and readable cover image before publishing. Listing decisions notify the owner; their reasons are shared privately with the landlord and recorded in the audit trail. Never include reporter identities or private investigation details in those reasons. Demo and self-owned listings cannot be approved.

Supported transitions are PendingApproval to Published, Rejected, Suspended or Draft; Published to Suspended or Draft; and Rejected/Suspended to Draft. Draft cannot be approved directly. Archived is terminal. All decisions use the displayed version; stale forms return a conflict instead of silently replacing another decision.

## Trust operations

- **Landlord verification:** landlords complete their public display name, description and contact phone, then request review at `/Landlord/Verification`. The administrator must explicitly confirm an independent check before approving. Self-verification is blocked. Rejection and revocation are supported. Changing the reviewed profile details resets Pending/Verified status and invalidates the old request. This is manual platform verification; no government identity integration or identity-document upload is claimed.
- **Reports:** administrators privately investigate, resolve or dismiss reports at `/Admin/Reports`. Reporter Identity IDs are excluded from response DTOs. Reporters see status updates, while investigation reasons remain in the private audit trail. A report decision does not automatically suspend a property; use its separate listing review when appropriate. Self-interested report decisions are blocked.
- **Accounts:** `/Admin/Users` suspends or restores ordinary users. Suspension revokes existing API/MVC sessions and suspends their Published/PendingApproval listings atomically. Restoration does not republish listings. Self-suspension and moderation of administrator accounts are blocked. Role grants, password resets and administrator recovery are outside this interface. Suspension does not cancel existing viewings or automatically moderate community content.
- **Reference data:** `/Admin/References/AccommodationType` and the other reference tabs manage accommodation types, amenities, municipalities and suburbs. Parents, uniqueness, categories and icon names are validated. Types/amenities referenced by published listings cannot be deactivated. There is no delete action; the nine provinces remain fixed. Owner/municipality selectors are bounded at 1,000 and need searchable selectors before growth beyond that scale.
- **Audit:** `/Admin/Audit` provides paginated, escaped, read-only history. Overview counts and queues use bounded projections. Existing community review/question/reply moderation remains at `/Community/Moderation`.

## Maintainable boundaries and safeguards

MVC references Contracts and uses typed HTTP clients. API controllers apply Administrator policy, HTTPS, no-store, request limits and a per-user write limiter. Application services validate requests; `AdminRules` centralizes pure transitions; Infrastructure owns persistence through `IAdminRepository`, split into listing/dashboard, trust and reference files.

`PropertyEditorController` shares the existing MVC wizard between landlord and administrator routes. `AdminListingService` reuses the existing upload processing, image compensation, price/location validation and version checks through an explicit administrator scope. Normal landlord routes retain ownership checks. Administrative edits record the actual administrator as actor; they never impersonate the landlord.

Administrative writes recheck the persisted role and active actor, use a repeatable-read transaction and transaction-owned resource locks, and commit mutation, audit and notifications together. Listings/trust resources use rowversions; user moderation uses Identity's concurrency stamp and rotates its security stamp. Reference entities use canonical fingerprints under serialized writes because their existing schema has no rowversion. Conflicts return 409; writes are not blindly retried.

API families are `/api/v1/admin/dashboard`, `/properties`, `/verifications`, `/reports`, `/users`, `/audit`, `/options` and `/references/{kind}`. Shared property editing is under `/api/v1/admin/properties`; landlord verification is `/api/v1/landlord/verification`. Swagger exposes these only in Development and requires an administrator bearer token for administrative operations.

## Verification

The solution builds with zero warnings/errors. The full suite contains **153 passing tests**: the previous 130 plus 13 pure administrative-rule cases and 10 SQL-backed administrative cases. Coverage includes concurrent approval, stale decisions, publication checks, reference conflicts, ownership/role guards, atomic notifications, verification reset, report privacy, suspension/session revocation and restoration boundaries. EF reports no pending model changes.

```powershell
dotnet test KhayaMap.Tests --no-build --no-restore
./tools/browser-qa/verify-phase9.ps1
```

Run SQL and browser checks sequentially on memory-constrained machines. The Phase 9 wrapper creates a uniquely named database and generated media, runs real landlord/admin/tenant forms over trusted HTTPS, then stops its owned servers and removes its generated database/media. It exercises shared-editor uploads, details/location changes, submission and approval, private reports, verification, account suspension, reference creation, CSRF, Swagger authorization metadata and desktop/mobile layouts. It does not create a development administrator or publish fake development listings. The existing Phase 6 landlord browser regression also passed after the shared editor extraction.

Phase 9 is a development implementation, not a production-readiness claim. Phase 10 must review operational verification criteria, administrator recovery/MFA, security/accessibility/performance, deployment configuration, retention/backups and controlled-pilot readiness.
