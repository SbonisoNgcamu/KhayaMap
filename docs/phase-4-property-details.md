# Phase 4 — Property details

## Delivered

Public property pages now show the description, available rental units, accommodation type, bedrooms/bathrooms/occupancy/furnishing, availability dates, rent, deposit, additional monthly charges, and monthly totals. Shared property amenities are separate from unit-specific amenities. Property creation/update dates and availability confirmations are displayed in South African time.

The page includes a public landlord presentation limited to display name, public description, and actual verification state. Ratings are calculated from approved reviews associated with completed viewings of published units. They are labelled as viewing feedback, never verified tenancy. Empty ratings are empty, not a fabricated score. Reviews and units use server-side pagination.

The existing home cards, Explore cards, map popups, and mobile previews now link to details while preserving the existing Show on map action. An approximate Leaflet map uses the configured provider, attribution and public coordinates. Private street addresses and exact address coordinates are never selected into the public DTO.

A native-dialog gallery supports thumbnails, previous/next, arrow keys, Escape, focus restoration, and explicit missing-image handling. Existing demo records have no real property photographs: their public pages honestly show a labelled illustration and a no-photos state. No real photographs, fake owners, ratings, or verification badges were added.

## Run

Build, then start API and MVC in separate terminals from the solution root:

```powershell
dotnet build Accomodations.sln
dotnet run --project KhayaMap.Api --no-build --launch-profile http
```

```powershell
dotnet run --project Accomodations --no-build --launch-profile http
```

Open http://localhost:5072/Explore and choose **View details** on a listing. A property URL has the form `http://localhost:5072/Properties/{propertyId}`. Swagger remains at http://localhost:5081/swagger in Development. The existing Phase 2 database initialization and optional demonstration-data instructions still apply. No schema migration or new package is needed for Phase 4.

## Routes and contracts

| Route | Behavior |
| --- | --- |
| `GET /api/v1/listings/{id}` | Public property details DTO; optional `unitPage` and `reviewPage` |
| `GET /api/v1/listings/{id}/images/{imageId}` | Public property image; optional `unitId` selects a unit image within this property |
| `GET /Properties/{id}` | MVC details page, loaded through a typed HttpClient |
| `GET /Properties/{id}/images/{imageId}` | Same-origin MVC image adapter, also using the API client |

Unit/review page numbers must be 1–10 000. Pages contain at most twelve available units and five reviews. Property photos are capped at twenty, and each visible unit supplies at most five photos, cover first then display order. The gallery combines the property images with images on the visible unit page. The API image URL is a stable relative URL usable by other clients; no storage key is sent to the browser.

Published properties are publicly readable, including an honest no-available-units state for old links. Only available, published units with active types appear in the available-unit list. Draft, pending, suspended, rejected and archived properties return the same 404 as a missing property. Development fixtures are excluded outside Development. Review visibility requires both approval and a completed viewing; aggregation and pagination use the same predicate.

Unknown properties receive a friendly MVC 404 page. Invalid pagination receives 400. API failure receives a generic 503 page rather than fabricated content or raw database exceptions. Details and image responses use no-store caching to avoid serving stale moderation or price state. Image requests recheck the parent property's publication and the image's ownership every time; unit images also require a currently public available unit of that property.

Business reads follow Controller → Application service → specific repository → SQL projections. MVC/API controllers never use entities or DbContext. DTOs contain no Identity IDs, email addresses, phone fields, national IDs, verification documents, private address lines, exact address coordinates, or storage keys. User-entered text is Razor-encoded; gallery captions are assigned as DOM text.

## Image storage

Application defines `IFileStorageService` with the read capability needed now. Infrastructure supplies `LocalFileStorageService`; another provider can replace it without changing controllers or public URLs. No upload or delete endpoint has been opened in this phase.

The default public-image directory is `KhayaMap.Api/App_Data/listing-images`, outside wwwroot and excluded from source control. It is not automatically populated. Configure a different dedicated absolute directory with `PublicImages__RootPath`. Future private verification documents must use a different, access-controlled store; they must never be placed in this public-listing directory.

Public image keys must be a generated lowercase 32-character hex value followed by `.jpg`, `.jpeg`, `.png` or `.webp`. Keys cannot contain subdirectories, URLs, alternate streams, or traversal components. The reader rejects reparse-point files, missing files, files over 6 MiB, and mismatches between the extension and JPEG/PNG/WebP signatures. It returns a stream whose ownership passes to the HTTP file result. MVC uses a bounded 6 MiB buffer for same-origin delivery and rejects unsupported media types. Both HTTP layers use `nosniff`; no physical file path is exposed and no arbitrary external image URL is fetched.

These are read-path checks, not a completed secure upload pipeline. Full decoding/re-encoding, EXIF/GPS metadata stripping, thumbnail generation, upload quotas, configurable upload limits and authorized writes remain part of the upload phase. Files admitted to the dedicated public store must be approved listing images, prepared for public display. Existing demo pages do not pretend that an illustration is a house photograph.

Images are cover-first and lazy-loaded where appropriate. Missing images show a labelled fallback; a missing file in the dialog has a visible error and remains navigable. A browser regression caught images failing before the deferred script started; the fallback now checks already-completed broken images as well as listening for later errors.

## Future admin section — locations, photos, and details

The user's requirement for administrative data entry is retained in the architecture and phase plan. This phase does not expose unauthenticated management controls.

| Data to manage | Existing source of truth | Required management behavior |
| --- | --- | --- |
| Provinces, municipalities, suburbs | Normalized reference tables | Authorized add/edit actions, parent validation and duplicate checks; retain manual locality entry |
| Private property address | Address record | Restricted access; never copied into public DTOs |
| Public map location | Property.PublicLatitude/PublicLongitude | Explicit approximate-location editing, coordinate validation and audit history |
| Property title/description/status | Property record with rowversion | Explicit edit DTOs, concurrency conflict handling, publication/moderation rules |
| Unit prices/details/availability | RentalUnit records with rowversion | Separate units per property; validated rent/deposit/charges and availability changes |
| Shared/unit amenities | Amenity reference and join tables | Authorized reference-data maintenance and normalized selection |
| Photos, cover and ordering | PropertyImages/RentalUnitImages metadata and file storage | Validated uploads, generated keys, ownership checks, cover/order constraints and safe deletion |
| Landlord verification | Verification workflow/status | Actual authorized review before any verified badge |

Authentication/roles and web security are Phase 5, landlord editing and validated uploads are Phase 6, and full admin reference-data/editing/moderation screens are Phase 9. Future admin actions must check Administrator permissions, use explicit request DTOs, preserve rowversion concurrency, and record audit/moderation changes. Landlord edits must remain restricted to owned resources and must not silently publish unreviewed content. The public detail/image readers already respect publication state, so a withdrawn listing cannot keep exposing its images through an old URL.

The supported admin edit paths will use these same normalized records and storage references. There is no separate copied "admin data" table or duplicate photo store to reconcile later.

## Verification

```powershell
dotnet test KhayaMap.Tests --no-restore
dotnet ef migrations has-pending-model-changes --project KhayaMap.Infrastructure --startup-project KhayaMap.Api -- --environment Development
```

The build passed with zero warnings/errors. The full suite passed **57 tests, zero failures, zero skips**. New coverage includes unit-cost details, private field exclusion, publication visibility, unit pagination, unavailable-unit behavior, approved/completed review aggregation and pagination, image limits/order, ownership/publication rechecks, valid PNG reads, unsafe keys, disguised content, missing files, and size limits.

The first full run passed 56 of 57 tests with a timeout in an existing discovery query. That test passed alone in 653 ms; the complete rerun passed all 57 in ten seconds. No database command timeout was increased to mask the failure.

Desktop/mobile Chrome checks verified navigation from home to details, unit costs, empty ratings, actual image endpoint/proxy delivery, image ownership 404, no-store/nosniff headers, gallery keyboard behavior and focus restoration, missing-photo behavior, loaded map tiles/attribution, mobile layout without horizontal overflow, and a friendly missing-property 404. No browser JavaScript errors occurred. Screenshots are in the ignored `artifacts/phase-4` directory.

The browser wrapper creates a unique `KhayaMap_Test_Browser_<guid>` database, applies the real migration, seeds fictional listings, and adds two tiny labelled PNG test fixtures. They are explicitly test pixels, not property photographs. It starts hidden servers on API 5381/MVC 5372 and installed Chrome, then stops those processes and removes only its generated database and files in `finally`. It does not add photos or reviews to `KhayaMap.Development`.

To repeat on this Windows/SQL Express development setup:

```powershell
npm.cmd ci --prefix tools/browser-qa
./tools/browser-qa/verify-phase4.ps1
```

The wrapper needs permission to create/drop its temporary SQL database and to launch local processes. Normal MVC/API startup needs no Node tooling. The standalone `verify-details.mjs` can use running servers via `KHAYAMAP_QA_URL`; gallery checks are conditional unless `KHAYAMAP_QA_REQUIRE_GALLERY=true` is set. Production deployment, real photo content, full image-upload validation, and complete legal/accessibility/security review are not claimed.

## File record

Created:

- Shared.Contracts: `Requests/PropertyDetailsRequest.cs`, `Responses/PropertyDetailsResponse.cs`.
- Application: `IPropertyDetailsRepository`, `IPropertyDetailsService`, `IFileStorageService`, `PropertyDetailsService`.
- Infrastructure: `Repositories/PropertyDetailsRepository.cs`, `Storage/LocalFileStorageService.cs`.
- API: `Controllers/PropertyDetailsController.cs`.
- MVC: `PropertiesController`, typed details/image client and interface, property view models/formatting, Details/Unavailable views, property CSS and JavaScript.
- Tests: `Integration/PropertyDetailsTests.cs`, `Unit/LocalFileStorageTests.cs`.
- Browser QA: `verify-details.mjs`, `verify-phase4.ps1`.
- This guide.

Modified:

- Infrastructure DI and MVC Program: new reader/repository/service/client registrations.
- Listing-card partial and Explore JavaScript: details links.
- Shared CSS: preserve both details and map actions in cards.
- `.gitignore`: excludes App_Data image storage.
- Root and test READMEs: current phase and checks.

No new NuGet/npm package, project rename, database table, migration, payment feature, mobile app, authentication endpoint, upload endpoint or admin screen was introduced in Phase 4. Phase 5 is next, after approval.

## Technical references

- [ASP.NET Core file results](https://learn.microsoft.com/dotnet/api/microsoft.aspnetcore.mvc.controllerbase.file)
- [Leaflet stable quick start](https://leafletjs.com/examples-v1/quick-start/)
- [Existing Phase 3 tile-provider policy and configuration](phase-3-discovery.md)
