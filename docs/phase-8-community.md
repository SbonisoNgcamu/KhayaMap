# Phase 8 — Community features

**Current status:** Phase 8 was merged and pushed at `3c86216`. The [Phase 9 admin and trust guide](phase-9-admin-trust.md) now covers listing approval, verification, report/user moderation and management of locations, details and photos. The roadmap below records the original Phase 8 scope.

Phase 8 adds private saved units, completed-viewing reviews, approved review ratings in discovery, moderated public questions and landlord replies, private listing reports, and an administrator-only community moderation screen. The original solution/projects and dependency direction remain unchanged. No NuGet package, table or migration is added.

## Roadmap

| Phase | Scope | Status |
| --- | --- | --- |
| 1–7 | Foundation, data, discovery/details, Identity, landlord tools, viewing requests | Implemented |
| 8 | Favourites, reviews/ratings, questions/answers, reporting and community moderation | This change |
| 9 | Admin dashboard, listing approval, landlord verification, report/user moderation, data/content management and trust operations | Next |
| 10 | Security/accessibility/performance review, deployment and controlled-pilot preparation | Planned |

The focused community moderation page implements the Phase 8 requirement for review moderation. Questions and both kinds of landlord reply use the same publication boundary. It does not implement the broader Phase 9 administrator dashboard, listing approval, verification or report resolution. Administrator management of locations, photos and property details remains on the Phase 9 roadmap.

## Maintainable boundaries

MVC uses `CommunityApiClient` and Contracts only. API controllers apply authentication, role policies, HTTPS, no-store and bounded request bodies. `CommunityService` validates inputs, supplies the clock and delegates persistence through `ICommunityRepository`. `CommunityRules` contains pure text and moderation rules. The Infrastructure repository is split into writes, read projections and moderation files to keep each concern readable; its private content projection centralizes ownership and parent relationships.

`PublicReviewQueries` supplies one publication predicate to property reviews, listing rating summaries and minimum-rating filters. Only Approved reviews attached to Completed viewings of Published units count. Parent property publication/demo visibility is still checked by discovery/details. Pending, Rejected or Hidden reviews never affect public rating totals. Reviews remain relevant if a unit is no longer available but is still published. Counts are property-wide, not just for the cheapest unit shown in a search result.

Discovery hydrates ratings with one bounded set query for the visible property page; it does not issue one query per card. Minimum-rating filtering applies before property counting, pagination and map-pin aggregation. Existing budget, active-type, location, publication, approximate-coordinate and 200-pin semantics remain intact. A card's heart link opens the selected unit on its property page; saving is an explicit authenticated POST there.

## Behaviour and policies

### Saved units

- Tenant accounts can save published, available, active-type, non-demo units offered by another account.
- Saving the same unit twice is idempotent; the database's existing `(UserId, RentalUnitId)` unique index remains authoritative.
- A user can save at most 200 units. Lists are private and paginated, 12 per page.
- If a saved unit or its listing becomes unavailable/unpublished, its saved slot remains removable but the API returns a neutral unavailable placeholder without unpublished title, property link, locality or price.
- Removal is owner-scoped and idempotent. Saving does not reserve accommodation or guarantee availability.

### Viewing reviews and ratings

- A reviewer must own a Completed viewing whose confirmed end is in the past. A foreign, pending, confirmed-but-not-completed or future completed fixture is ineligible.
- The property must be published, non-demo and owned by someone else; the unit must be published with an active accommodation type. Current unit availability is not required for reviewing an attended viewing.
- One review per viewing is enforced by the existing unique foreign key, including when a previous review was rejected or hidden. Rating is 1–5; the trimmed comment is 10–3,000 characters. At most five reviews may be submitted in 24 hours.
- New reviews are Pending. They are visible privately in the author's activity, and only Approved reviews appear publicly or contribute to rating totals.
- The public basis is explicitly a completed viewing. It is not proof of tenancy or a claim that the author lived at the property.
- This phase does not allow author edits or review resubmission. Rejected content remains private; Hidden content can be reapproved by an eligible moderator.

### Questions and landlord replies

- Tenant questions target published non-demo properties owned by someone else. Trimmed text is 10–1,500 characters; ten submissions per rolling 24 hours, with duplicate text for the same property blocked in that period.
- Questions start Pending. Only Approved questions are public and appear in the owning landlord's inbox.
- Only the property's current landlord can answer an approved, publishable question or respond to an approved, eligible review. One response per parent is enforced by the existing unique foreign keys. Trimmed reply text is 10–2,000 characters.
- Replies start Pending and need separate moderation. Public reads require both parent and reply approval, parent eligibility and a reply by the current landlord. Hiding a parent hides its reply through read predicates; it does not silently rewrite the child's status.
- Public questions/replies expose content and timestamps, not the author's identity IDs, email, phone or private address. They are public discussion, not private viewing arrangements.
- Replies cannot be edited or resubmitted in this phase; ownership-transfer response replacement is left for the later administrative workflow.

### Private reports

Tenant accounts can report a published non-demo property using a defined reason and a trimmed description of 10–3,000 characters. One Pending/Investigating report per user/property is allowed, and a user can create at most five reports in 24 hours. Reports remain private to their submitting account through these endpoints. The landlord is not notified, and submitting a report does not automatically suspend a listing.

The private activity page shows the report's recorded status. Investigation, resolution, dismissals and admin report queues belong to Phase 9. The UI discloses that report review/resolution is not yet available and that reporting is not an emergency channel. Guest reports are not enabled; guests sign in through the tenant reporting flow.

### Community moderation

`/Community/Moderation` requires Administrator. Its paginated filters cover reviews, review responses, questions and answers by Pending/Approved/Rejected/Hidden status. A moderator can approve Pending content, reject Pending content, hide Approved content or reapprove Hidden content. Rejected content is terminal in this phase.

Every decision requires the current rowversion and a trimmed 10–1,000-character reason. Moderators cannot decide contributions authored by themselves, involving their own property, or replying to their own parent contribution. Another administrator must handle those cases. Approval rechecks listing/viewing/parent eligibility. The UI instructs moderators to evaluate relevance, abuse and privacy rather than approving only favourable ratings.

The actor comes from the validated authenticated principal; submitted owner IDs, status fields or roles do not determine authority. The repository also checks the persisted Administrator role before reading or writing moderation data. There is no new public role-grant endpoint, admin registration path, hardcoded admin password or self-approval bypass. Use the existing explicit secret-based development administrator initialization described in the [Phase 2 run guide](phase-2-run-guide.md) when an administrator account is needed.

## Consistency and privacy

Community writes use short RepeatableRead transactions and transaction-owned application locks keyed by a SHA-256 actor identifier. This serializes per-user caps, duplicate checks and submissions. Existing unique constraints guard duplicate favourites, reviews and replies. SQL rowversions guard moderation races. Lock/concurrency/unique conflicts return 409; there is no blind retry of user submissions.

Mutations and audit events commit atomically. Moderation additionally creates the author's private in-app status notification in the same transaction; a failed/stale decision creates neither a success audit nor a success notification. Audit reasons are private, not inserted into public content. Reports do not generate a notification to the reported landlord. Notifications are in-app only.

MVC POSTs retain automatic anti-forgery validation. Bearer tokens stay server-side in the existing MVC session ticket; the typed client sets headers per request and disables HTTP cookies/redirect following. Community API writes have a 20-request/minute limit per authenticated actor, in addition to the persisted caps. Lists use 12 rows per page with bounded page numbers. Razor and discovery's existing HTML escaping render user content as text.

## Routes and local use

Start the API and MVC in separate terminals; stop running apps with Ctrl+C before rebuilding:

```powershell
dotnet run --project KhayaMap.Api --no-build --launch-profile https
dotnet run --project Accomodations --no-build --launch-profile https
```

- MVC: https://localhost:7290
- API explorer: https://localhost:7081/swagger
- Tenant saved units: `/Community/Favourites`
- Eligible completed viewings: `/Community/Reviews`; write at `/Community/Reviews/{viewingId}`
- Private submissions: `/Community/Activity?kind=Review` (or `Question`, `Report`)
- Landlord responses: `/Community/Landlord?kind=Question` (or `Review`)
- Administrator community queue: `/Community/Moderation`
- Public property pages contain questions, approved landlord replies, saving and reporting entry points.

| API route | Access and purpose |
| --- | --- |
| `GET /api/v1/favourites?page=1` | Tenant's saved units |
| `PUT` / `DELETE /api/v1/favourites/units/{unitId}` | Tenant save/remove |
| `GET /api/v1/community/properties/{propertyId}/target` | Tenant submission target |
| `GET /api/v1/community/reviews/eligible?page=1&viewingId=...` | Tenant's completed-viewing eligibility |
| `POST /api/v1/community/reviews` | Tenant submits Pending review |
| `GET /api/v1/community/properties/{propertyId}/questions?page=1` | Anonymous approved questions/answers |
| `POST /api/v1/community/properties/{propertyId}/questions` | Tenant submits Pending question |
| `POST /api/v1/community/reviews/{id}/response` | Owning landlord submits Pending response |
| `POST /api/v1/community/questions/{id}/answer` | Owning landlord submits Pending answer |
| `POST /api/v1/community/properties/{propertyId}/reports` | Tenant submits private report |
| `GET /api/v1/community/activity?kind=Review&page=1` | Tenant's private submissions |
| `GET /api/v1/community/landlord?kind=Question&page=1` | Landlord's approved contributions/reply statuses |
| `GET /api/v1/community/moderation?kind=Review&status=Pending&page=1` | Administrator queue |
| `PATCH /api/v1/community/moderation/{kind}/{id}` | Administrator versioned decision |
| `GET /api/v1/listings?MinimumRating=4` | Existing discovery with approved property rating threshold |

Content kinds: Review=1, ReviewResponse=2, Question=3, Answer=4. Moderation decisions: Approve=1, Reject=2, Hide=3. Report reasons retain the database's explicit 0–7 values and have readable UI labels. The report reason must be supplied; the default invalid value is rejected.

New listings still await the Phase 9 approval workflow. Fictional demos cannot receive community submissions. Integration and browser verification publish synthetic fixtures only inside their generated test databases, not `KhayaMap.Development`.

## Verification and changed files

```powershell
dotnet build Accomodations.sln --no-restore -m:1 -nodeReuse:false -p:UseSharedCompilation=false
dotnet test KhayaMap.Tests --no-build --no-restore
dotnet ef migrations has-pending-model-changes --project KhayaMap.Infrastructure --startup-project KhayaMap.Api --no-build
./tools/browser-qa/verify-phase8.ps1
```

The suite contains the previous 106 cases plus 12 pure community-rule cases and 12 SQL-backed community cases. SQL tests cover owned/idempotent saves, redaction, simultaneous duplicates, review eligibility/uniqueness, moderation/version/notification atomicity, parent/reply visibility, moderator conflicts of interest, private reports, question limits/pagination, and approved rating/list/map consistency. The test session removes only its own generated rows so the shared relational fixture remains repeatable.

The Phase 8 browser wrapper creates a regex-validated `KhayaMap_Test_Community_<guid>` database and starts owned HTTPS listeners at MVC 5772/API 5781. It registers isolated fixture accounts, assigns a fixture moderator and publishes a clearly labeled synthetic listing only inside that database. It exercises the actual tenant, landlord and moderator UI, private pending content, ratings/map filters, reports, CSRF, escaped script text and desktop/mobile overflow checks. Its `finally` stops owned servers, drops that generated database and restores process environment. Screenshots/logs are under ignored `artifacts/phase-8/`; no development account, moderator role or listing is created by this check. Run SQL and browser verification sequentially on the 8 GB machine.

Created files: Community request/response contracts; Application rules/service/interfaces; three Community repository partials and shared public-review query; API community/favourite controllers; MVC client/controller/models/community views/CSS; rule/SQL tests; browser wrapper/script; this guide.

Modified files: DI/composition roots, Swagger description, property/discovery request/response projections, public property and discovery screens, saved-place/account/landlord/navigation/viewing entry points, root/test READMEs and API explorer guide. No NuGet packages or migrations are added.

This is a development feature phase. Phase 9 must implement report resolution and the broader admin/trust workflows. Phase 10 must review retention, abuse operations, accessibility/security, monitoring and release deployment before controlled pilot use.

### Observed verification — 9 November 2026

- Solution build: zero warnings/errors.
- Full suite: **130 passed, zero failed or skipped**, reported duration 1 minute 3 seconds. The 24 new community cases also passed independently.
- EF model check: no pending changes since the last migration.
- Cleanup: no temporary test databases or Phase 8 listeners remained. API/MVC development servers were left stopped to avoid DLL locks. The final MVC profile-link adjustment also compiled with zero warnings/errors.
- The complete Phase 8 browser flow passed twice. The final pass also checked Swagger's public/protected community endpoint metadata. Coverage included tenant/landlord/moderator actions, public and private boundaries, rating/map consistency, CSRF, escaped script text and mobile overflow checks. Saved-place, moderation and discovery screenshots were visually inspected.
- No NuGet packages or migrations added. Changes are local on `feature/community`; this phase has not been pushed or merged.
