# Phase 6 — Landlord property management

Landlords can now create and maintain private property drafts, add rental units, set clear prices and availability, choose amenities, upload and manage photos, and submit listings for approval. The dashboard is available at `/Landlord`, with a seven-step property editor. Existing tenant accounts, public discovery and property details remain available.

This phase uses the existing schema: no duplicate listing tables, migration, project rename, payment handling, viewing-request workflow or administrator screens were added. Administrator management of locations, house details and photos remains planned in Phase 9, following the design in the [Phase 4 guide](phase-4-property-details.md).

## Use the feature

Start both existing applications with HTTPS enabled, in separate terminals:

```powershell
dotnet run --project KhayaMap.Api --no-build --launch-profile https
```

```powershell
dotnet run --project Accomodations --no-build --launch-profile https
```

Open `https://localhost:7290/Landlord`. Sign in with a landlord account. Tenant accounts receive an access-denied response. Both the `https` and retained `http` development launch profiles start the required HTTPS listeners so the previous HTTP-only account connection problem cannot recur from selecting that profile. A fresh database still needs the explicit initialization command in the Phase 2 guide to create reference data and Identity roles; normal startup does not migrate or seed data.

The wizard saves each submitted form independently:

| Step | Behavior |
| --- | --- |
| 1. Property | Name and public description; creates a private draft |
| 2. Location | Select a reference suburb or enter locality text, enter the private address, drag the private map pin and preview the public area |
| 3. Rental units | Add/edit rooms, cottages, flats or homes; update availability separately |
| 4. Prices | Review rent, once-off deposit, extra monthly charges and the total; edit through the unit form |
| 5. Amenities | Shared property amenities, plus links to each unit's own amenities |
| 6. Photos | Property/unit uploads, previews, description, ordering, cover selection and deletion |
| 7. Review | Completion checklist and explicit submission for approval |

Successful saves return the latest version. Leaving a form without saving discards those unsaved edits. A conflicting form returns 409 and asks the landlord to reload, instead of overwriting another session's changes. The dashboard is paginated at 12 properties per page. A property supports up to 50 units, 20 property photos and five photos per unit. Upload batches contain one to five files. The property creation guard limits an account to 200 properties; this is a development quota, not a billing or subscription feature.

## Ownership, state and privacy

MVC and API require the `Landlord` policy. MVC obtains the API token from its server ticket store and sends it on the individual request. The API revalidates the current Identity user, security stamp, lockout and roles before authorization, as established in Phase 5. No browser user ID, landlord ID, address ID, status, publication date, demonstration flag or verification status controls ownership or publication.

The service joins property ownership through `LandlordProfile.UserId` on every read and mutation. A unit must also belong to the identified property; an image must belong to that property or that unit. Unknown and foreign resources produce the same 404. Tenant requests to the management API receive 403, anonymous requests receive 401. Mutation DTOs expose only editable fields. MVC state-changing forms use anti-forgery validation; API mutation requests use bearer headers over HTTPS. JSON/form bodies have explicit limits. Management pages, images and business-error responses use no-store caching.

The property's rowversion acts as the version for the entire editable listing. Every unit, location, amenity, photo, price or availability mutation updates the property in the same SQL transaction, so an old form cannot silently overwrite a newer aggregate change. Database concurrency and uniqueness errors return 409. Unit names are unique within the property. Invalid references, inactive accommodation types/amenities, invalid prices and partial upload failures roll back their associated database changes.

State rules:

| Current state | Allowed landlord behavior |
| --- | --- |
| Draft / Rejected | Edit and submit when complete |
| PendingApproval | Read; withdraw to Draft before editing |
| Published | Availability-only changes retain approval; content, price, amenity, location or photo changes move the property to Draft and require resubmission |
| Suspended / Archived | Read only; landlord editing is blocked |

Submission requires a saved private address and South African bounding-box coordinates, at least one available eligible unit, active accommodation types and a readable property cover photo. Submission sets PendingApproval, not Published. Units are not self-published by a landlord. No verification badge is granted. Withdrawal, submission and changes to published content record status history; every successful management mutation also writes an audit action. Actual approval and landlord verification are Phase 9 work, so newly submitted listings remain private until that feature is implemented.

Private street lines and exact coordinates appear only in owner management DTOs. The public coordinates are derived by rounding the private pin to two decimal places; the user cannot replace them with separately posted coordinates. Public location visibility is always Approximate in this workflow. The location map shows the private draggable pin and an 800-metre public-area preview. Public discovery still uses only the separately stored public coordinates. A locality-text fallback supports areas absent from reference data. Reference responses are bounded to 100 types, 100 amenities and 1,000 suburb labels; extending area lookup for larger reference catalogs belongs with later location administration.

## Photos

`IFileStorageService` now supports save, thumbnail read and deletion in addition to protected public reads. The local provider uses the existing API `App_Data/listing-images` directory, outside `wwwroot`; `PublicImages:RootPath` can select another absolute directory. Only generated flat GUID keys are stored in SQL. Thumbnails use the same generated key under an internal `thumbnails` directory. No image binaries or original upload paths are stored in SQL.

The new dependency is **SkiaSharp 3.119.4**, used for actual image decoding and fresh pixel encoding. The package supplies the native Windows/macOS assets used here; a Linux deployment must supply the corresponding supported native Linux asset package and verify it on the deployment target. Native image-library updates and a replaceable object-storage implementation remain deployment responsibilities.

Upload processing:

- JPEG, PNG and WebP only; extension, declared media type and decoded format must agree. SVG, documents, executables, animation, malformed and incomplete images are rejected.
- Each file is limited to 6 MiB by default. `PublicImages:MaximumUploadBytes` can lower the limit; allowed configuration is 1,024–6,291,456 bytes. Transport limits remain at most five 6-MiB files plus multipart overhead (32 MiB total).
- Before pixel allocation, decoded dimensions must have at most 24 million pixels and no side longer than 10,000 pixels.
- EXIF orientation is applied. New JPEGs are encoded from the pixels, removing original EXIF/GPS/comments/container data and trailing bytes. Main images are resized to at most 1,920 pixels on the longest side; thumbnails to 480 pixels. Original uploads are not retained.
- API upload concurrency is capped at two with no queue; decoder concurrency is also capped at two. Saturation returns 429. Cancellation and streams are propagated/disposed through MVC and API.
- Storage rejects non-generated keys, symlink/reparse files and storage directories that traverse existing reparse ancestors. Files are created with new unique names and are never executed.
- A failed batch removes files created by that batch and rolls back its SQL work. Image reordering and cover swaps are staged inside the transaction to preserve unique constraints. Each nonempty photo scope retains one cover.
- Deletion first removes the SQL association, immediately revoking all public/owner image access, then removes main and thumbnail files. An I/O cleanup failure is logged and leaves an inaccessible orphan for operator cleanup. File storage and SQL are not a distributed transaction: process termination or an indeterminate commit can still require orphan reconciliation. Storage backup/recovery and cleanup procedures must be finalized before deployment.

Draft thumbnails use authenticated MVC/API routes; knowing a draft image ID does not make it publicly accessible. The existing public listing-image reader still verifies publication and image ownership on every read. Both image paths set nosniff and media types, and handle missing images without exposing storage paths. User-supplied filenames are used only to determine the accepted extension; generated names are used on disk. Browser previews use temporary object URLs and revoke them on replacement/navigation. Do not upload sensitive documents or photos containing private information: metadata removal does not remove information visible in the image itself.

## API routes

All routes below require HTTPS and the Landlord policy:

| Method and path | Purpose |
| --- | --- |
| `GET /api/v1/properties/mine?page=1` | Paged owned properties |
| `GET /api/v1/properties/options` | Bounded active reference choices |
| `POST /api/v1/properties` | Create draft; title, description and `version: "new"` |
| `GET /api/v1/properties/{id}` | Owned editor data and checklist |
| `PUT /api/v1/properties/{id}` | Edit property information |
| `PUT /api/v1/properties/{id}/location` | Save private location; derive public area |
| `POST /api/v1/properties/{id}/units` | Add a rental unit |
| `PUT /api/v1/properties/{id}/units/{unitId}` | Edit a unit and its amenities |
| `PUT /api/v1/properties/{id}/units/{unitId}/prices` | Update costs |
| `PATCH /api/v1/properties/{id}/units/{unitId}/availability` | Confirm availability without removing approval |
| `PUT /api/v1/properties/{id}/amenities` | Set shared amenities |
| `POST /api/v1/properties/{id}/images?unitId=...` | Multipart `version` and `files`; unitId optional |
| `GET /api/v1/properties/{id}/images/{imageId}?unitId=...&thumbnail=true` | Protected owner preview |
| `PUT /api/v1/properties/{id}/images/{imageId}?unitId=...` | Description, cover and order |
| `DELETE /api/v1/properties/{id}/images/{imageId}?unitId=...` | Delete association and files; version in JSON body |
| `POST /api/v1/properties/{id}/submit` | Validate and submit |
| `POST /api/v1/properties/{id}/withdraw` | Withdraw pending submission |

Existing mutations require the latest property `version` returned by GET; clients refresh it after each save. Read DTOs contain no EF entities or file storage keys. Business failures use ProblemDetails (400 invalid, 404 unavailable/foreign, 409 conflict/state). MVC references only Shared.Contracts and calls these routes through the dedicated typed client. Infrastructure implements `ILandlordService` with the scoped EF context and storage abstraction; controllers do not access entities or DbContext.

## Verification

```powershell
dotnet build Accomodations.sln --no-restore
dotnet test KhayaMap.Tests --no-build --no-restore
dotnet ef migrations has-pending-model-changes --project KhayaMap.Infrastructure --startup-project KhayaMap.Api --no-build
npm.cmd ci --prefix tools/browser-qa
./tools/browser-qa/verify-phase6.ps1
```

The combined xUnit suite has **82 cases**. Seven new SQL-backed landlord cases cover ownership, private drafts, unit scoping, references, persistence, prices, availability, stale writes, cover/order/delete behavior, failed-upload compensation, submission/withdrawal history and published-edit rules. Nine image-processing cases cover all three supported formats, metadata stripping and orientation, bounded derivatives, mismatched types, malformed and oversized files, excessive dimensions, configurable smaller limits and deletion. Existing account, discovery, public-image and relational tests remain in the suite. Real SQL Express databases are generated and removed for tests; EF InMemory is not used.

The browser wrapper creates `KhayaMap_Test_Landlord_<guid>` and a generated media directory under ignored `artifacts/phase-6/`. It uses trusted HTTPS listeners at MVC 5572/API 5581, creates isolated test accounts, runs the actual seven-step workflow with generated labeled raster fixtures, stops its owned servers, drops only its generated database and removes only its validated generated media directory. It restores process environment settings. No test listings, accounts or fake photos are added to `KhayaMap.Development`.

Browser checks cover anonymous/tenant/foreign-owner denial, MVC anti-forgery, location privacy, decimal cents under host regional settings, unit creation, amenities, availability, stale version rejection, property/unit uploads and previews, cover/reordering/deletion, malformed uploads, private/public isolation, submission/withdrawal, no browser script errors and desktop/mobile overflow. Screenshots are stored under ignored `artifacts/phase-6/` and were visually inspected.

The full 82-case run passed with zero skips and EF reported no pending model changes. The initial browser verification encountered SQL Express error 701 (insufficient system memory). Releasing idle build servers and running the browser test sequentially resolved it without changing SQL Server settings; the complete browser run then passed. On memory-constrained development machines, run the SQL suite and browser wrapper sequentially. The new form-value provider and invariant range validation ensure HTML numeric values use their required dot-decimal protocol while public prices can retain South African display formatting.

## File record and next phase

- Contracts: `Requests/LandlordRequests.cs`, `Responses/LandlordResponses.cs`.
- Application: `ILandlordService`, expanded `IFileStorageService`.
- Infrastructure: `Listings/LandlordService.cs`, image processing/storage, DI and SkiaSharp package.
- API: `LandlordPropertiesController`, business-error mapping and upload concurrency limit.
- MVC: `LandlordApiClient`, `LandlordController`, wizard/unit view models, dashboard/create/editor/unit/unavailable views, landlord CSS/JavaScript, invariant HTML form values, DI, navigation and profile/home/privacy text.
- Tests: landlord SQL cases, photo-processing cases and existing recording-storage adapter update; `verify-landlord.mjs`, `verify-phase6.ps1`.
- Documentation: this guide and root/test READMEs.

Phase 7 is viewing requests. Phase 9 will supply administrator approval, verification and management tools. This phase does not provide an approval bypass, delete properties with future viewing history, process payments, implement cloud storage, or introduce mobile application screens.

## References

- [ASP.NET Core file upload guidance](https://learn.microsoft.com/aspnet/core/mvc/models/file-uploads?view=aspnetcore-8.0)
- [SkiaSharp 3.119.4 package](https://www.nuget.org/packages/SkiaSharp/3.119.4)
- [SkiaSharp codec API](https://learn.microsoft.com/dotnet/api/skiasharp.skcodec)
