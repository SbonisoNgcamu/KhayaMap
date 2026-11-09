# Phase 3 — Public UI and Map

## What changed

KhayaMap now has a custom navy, teal and warm-yellow visual system, a responsive public home page, and a map-first Explore experience built in the original MVC project. The home page introduces discovery, serves three real API-backed previews, provides a search form and accommodation-type links, explains safe searching, and clearly identifies future landlord tools.

Explore uses local Leaflet 1.9.4 and markercluster 1.5.3 assets. Desktop has a scrollable card panel and a large map. Mobile starts with the map, provides a floating map/list switch, a filter disclosure styled as a bottom sheet, and a selected-listing preview. Custom pins show ZAR rent, group units by property, and cluster at lower zoom levels. The same search response provides the matching card page and map markers. Filtering and panning use Fetch without a full-page reload.

Original SVG neighbourhood and house illustrations are included. They are explicitly labelled illustrations, never presented as photographs of rental properties. No photographs were scraped or imported. Development demo listings remain fictional, labelled, and unverified. Full photo galleries and property details belong to Phase 4; favourites and account actions are not represented by fake working buttons.

## Run locally

From the solution directory:

```powershell
dotnet tool restore
dotnet restore Accomodations.sln
dotnet build Accomodations.sln
```

The existing development database is already initialized and has seven demo properties/eight units. For a fresh database, use the Phase 2 initializer, explicitly opting into demonstration fixtures if wanted:

```powershell
dotnet run --project KhayaMap.Api --no-build --launch-profile http -- --initialize-database --DevelopmentSeed:IncludeDemoListings=true
```

Start API and MVC in separate terminals:

```powershell
dotnet run --project KhayaMap.Api --no-build --launch-profile http
```

```powershell
dotnet run --project Accomodations --no-build --launch-profile http
```

- Home: http://localhost:5072/
- Explore: http://localhost:5072/Explore
- Existing diagnostics: http://localhost:5072/Diagnostics
- API liveness/readiness: http://localhost:5081/api/v1/health and `/api/v1/health/ready`
- Development Swagger: http://localhost:5081/swagger

No new database migration is needed. The Phase 2 SQL Server setup, Windows authentication, certificate policy, optional administrator seeding, and HTTPS instructions remain in the [Phase 2 guide](phase-2-run-guide.md).

## Public API and boundaries

| Route | Behavior |
| --- | --- |
| `GET /api/v1/listings` | Paginated property summaries plus matching lightweight map markers and limit metadata |
| `GET /api/v1/listings/map` | Map-only DTO collection, a single bounded projection query; `X-Map-Limit-Reached` header |
| `GET /api/v1/listings/filters` | Active accommodation types, nine provinces, and up to 100 database-derived public locality hints |
| `GET /Explore/Results` | Same-origin MVC adapter; validates input and calls the API through the typed HttpClient |

Controller → Application service → specific repository interface → Infrastructure SQL projection. MVC references only Shared.Contracts. API/MVC controllers do not use DbContext or Domain entities. Shared.Contracts is EF-independent. No IQueryable or entity leaves a controller. Swagger is enabled only in Development.

API model binding/DataAnnotations return ValidationProblemDetails for invalid filters. Application validation protects non-HTTP callers too. Cross-field rules reject an inverted budget, incomplete bounds, and reversed bounds. Async calls propagate cancellation. MVC maps search outages to a generic 503 ProblemDetails response. The page clears stale results on request failure and provides retry/empty states; it never fabricates replacement accommodation when the API fails.

## Filtering and grouping

Query fields:

- `Location`: up to 120 characters; searches locality text, suburb, municipality and province names in SQL.
- `MinRent`, `MaxRent`: inclusive unit monthly-rent range, zero to R1 000 000. Rent is distinct from deposits/additional charges.
- `AccommodationTypeId`, `ProvinceId`, `Bedrooms` (minimum), `IsFurnished`, `VerifiedOnly`.
- `Sort`: 0/`RentAscending`, 1/`RentDescending`, 2/`Newest`, with stable property-ID tie breaks.
- `Page`: 1–10 000; `PageSize`: 1–24, default 12.
- `South`, `North`, `West`, `East`: all four optional together, with latitude/longitude ranges and increasing bounds.

Only published properties with published, available units of active accommodation types qualify. Outside Development, all demonstration properties are excluded, even if present in a database. Verification is derived only from the persisted completed verification state; no demo record receives a verification badge automatically.

Unit filters apply **before** property grouping. A property appears once with the lowest matching rent and matching unit count. “From” is shown when multiple units match. Deposits, charges, furnishing, bedrooms and bathrooms come from that same cheapest matching unit, with a stable unit-ID tie break. The card explains this when multiple units match. For example, Durban's R2 200 and R2 500 units share one pin; a R2 300–R2 600 filter selects only the R2 500 unit and shows that unit's costs.

All filtering, grouping, ordering, pagination and projections occur in SQL. The combined search performs a count, one bounded card-page query, and one bounded marker query; map-only search skips the count/cards. At most 200 pins are returned, using a 201-row probe to detect truncation. The UI asks users to zoom in when capped. Marker-only responses do not contain card descriptions or private fields. Read queries use AsNoTracking and avoid Include chains or per-card database calls.

Different pages represent the same filtered search: markers cover up to 200 matching properties, while cards show a server-paginated subset. A capped marker set may omit a property from a later card page; the UI asks the user to zoom into that area. No API claims the response is an unbounded full-country dataset.

## Map behavior and privacy

Map movements are debounced by 350 ms. A new search aborts the previous browser request, and a sequence number prevents stale responses from replacing a newer filter. Mobile list-mode searches reconstruct valid bounds using the last visible map dimensions, including after an area change; a hidden map's zero-size bounds are never used. Search state is reflected in the URL, including the viewport. Card hover/focus highlights its pin; marker selection highlights the corresponding visible card, opens a preview, and supports keyboard-accessible markers. The launch area is configurable, initially centred near Durban. Area hints come from the local database; there is no external geocoding or Nominatim autocomplete.

`Use my location` invokes browser geolocation only after a user click. Denial/unavailability offers area search. Coordinates centre the map but are not stored in a profile. Visible bounds are sent to the API. Radius/distance search is not implemented in this increment and is not implied by the location button.

Public projections use only Property.PublicLatitude/PublicLongitude and locality text. They never select private address coordinates or lines, Identity details, landlord contact information, or verification documents. The public privacy page explains the preview, geolocation, and third-party tile requests without claiming legal compliance.

## Tile provider configuration

MVC `Map` settings control tile URL, attribution text/link, launch latitude/longitude/zoom, and maximum zoom. Override with `Map__TileUrl`, `Map__AttributionText`, `Map__AttributionUrl`, etc. URLs must use HTTPS; tile URLs require `{z}`, `{x}`, `{y}`. Attribution text is built as a DOM text node, not injected provider HTML.

The development provider is `https://tile.openstreetmap.org/{z}/{x}/{y}.png`. Attribution stays visible. Requests go directly from the browser with normal referrer and browser cache behavior. There is no bulk download, tile prefetch, cache bypass, tile proxy, or paid API dependency. Retina tiles are disabled and the off-screen tile buffer is small. A tile-error notice preserves the listing experience when the provider cannot load. Public production usage must select and review a suitable provider under its current usage policy; the default is not an SLA.

## Dependencies and assets

- API: Swashbuckle.AspNetCore **9.0.6**, for OpenAPI/Swagger.
- MVC local assets: Leaflet **1.9.4** (BSD-2-Clause), Leaflet.markercluster **1.5.3** (MIT), including license files. Pinned assets are self-hosted under wwwroot/lib; no map-library CDN is needed at runtime.
- Browser verification only: playwright-core **1.65.0**, isolated under `tools/browser-qa` with a lockfile. It uses installed Chrome and downloads no browser. Node is not needed to run the MVC/API application.
- Original vector illustrations and SVG icon sprite: under `wwwroot/images`. No image-generation dependency or external photo library.

## Verification

Build and SQL tests:

```powershell
dotnet build Accomodations.sln --no-restore
dotnet test KhayaMap.Tests --no-restore
dotnet ef migrations has-pending-model-changes --project KhayaMap.Infrastructure --startup-project KhayaMap.Api -- --environment Development
```

The build passed with zero warnings/errors. All **39 tests** passed with no skips, including the existing Phase 2 suite and new discovery checks for grouping, cheapest-unit costs, budget/type/province/furnishing/verification filters, private-coordinate exclusion, publication/availability rules, pagination/sorting, validation, local reference data, and the 200-pin cap. EF reported no model changes since the initial migration.

HTTP checks confirmed database readiness, discovery results, invalid-budget HTTP 400, the map-only endpoint, and generated Swagger JSON. Actual desktop/mobile Chrome checks loaded 16 map tiles, rendered price markers and attribution, exercised panning/type/budget filters and empty states, selected card/pin previews, and checked mobile layout without horizontal page overflow. They also checked location-permission denial, simulated search-service failure/recovery, and a mobile list-mode area change. No browser JavaScript errors occurred. Browser screenshots are stored in the ignored `artifacts/phase-3/` folder; no screenshots are presented as proof of production deployment. Temporary verification servers were stopped after the checks.

To repeat browser verification with both servers running on their normal ports:

```powershell
npm.cmd ci --prefix tools/browser-qa
node tools/browser-qa/verify.mjs
```

Set `KHAYAMAP_QA_URL` if MVC runs on another port. The script uses installed Chrome in headless mode and stores desktop/mobile screenshots. QA during implementation used temporary hidden servers on API 5281/MVC 5272, leaving the normal launch ports available. SQL tests use the existing unique temporary-database fixture and clean up afterward. Browser checks are development tooling, not runtime application code.

## Files created/changed

Created:

- Contracts: `Requests/ListingSearchRequest.cs`, `Responses/ListingSearchResponse.cs`.
- Application: listing repository/service interfaces and `Services/ListingService.cs`.
- Infrastructure: `Repositories/ListingRepository.cs`.
- API: `Controllers/ListingsController.cs`.
- MVC: typed listing client/interface, ExploreController, discovery view models, Explore view, `_ListingCard` partial, `wwwroot/js/explore.js`, original SVG assets, and local Leaflet/cluster assets with licenses.
- Tests: `Integration/DiscoveryTests.cs`.
- Browser QA package/lockfile/script and this guide.

Modified:

- Infrastructure DI: listing services and Development-only demo visibility.
- API Program/project: Development Swagger registration and package.
- MVC Program/appsettings: typed HttpClient and validated map settings.
- HomeController, Home/Privacy views, shared layout and site CSS: public design, data-backed content, navigation, privacy and responsive behavior.
- `.gitignore` and READMEs: browser artifacts/node_modules exclusions and current instructions.

No project was renamed, no database table changed, and no payment, authentication endpoint, MAUI app, viewing workflow, or community feature was added. Phase 4 will add property details, unit-level information, gallery infrastructure, amenities and public landlord presentation after approval.

## Source references

- [Leaflet stable installation](https://leafletjs.com/install.html)
- [Leaflet.markercluster source and license](https://github.com/Leaflet/Leaflet.markercluster)
- [OpenStreetMap tile usage policy](https://operations.osmfoundation.org/policies/tiles/)
- [Playwright browser channels](https://playwright.dev/docs/browsers)
- [Swashbuckle package](https://www.nuget.org/packages/Swashbuckle.AspNetCore/9.0.6)
