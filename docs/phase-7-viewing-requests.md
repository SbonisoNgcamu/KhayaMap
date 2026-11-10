# Phase 7 — Viewing requests

Phase 7 implements tenant viewing requests, tenant history, landlord request management, confirmation/decline/cancellation/completion, private in-app notifications and server-side status validation. The existing projects and database schema are preserved, with no new package, table, migration, external messaging provider or approval bypass.

## Roadmap and acceptance

| Phase | Scope | Status |
| --- | --- | --- |
| 1–4 | Foundation, relational data, discovery, public property details | Implemented |
| 5 | Identity accounts and protected MVC/API authentication | Implemented |
| 6 | Landlord property/unit/location/photo management and submission | Implemented |
| 7 | Viewing requests and in-app notifications | This change |
| 8 | Favourites, reviews/ratings, questions/answers, reporting | Next |
| 9 | Administrator approval, landlord verification, location/content management, trust operations | Planned |
| 10 | Release quality, accessibility/security review and operational preparation | Planned |

The master prompt's Phase 7 tasks map to the request form, versioned viewing API, paginated tenant history, paginated landlord history and decisions, private notification inbox, and pure scheduling/transition rules. Existing phase guides remain historical records of their own checks. This is an implemented development phase, not a claim of public-launch readiness or a guarantee of comparative product quality.

New listings still require the administrator approval workflow planned for Phase 9. Requests are accepted only for already-published, available, active-type, **non-demonstration** units. Fictional development demos cannot receive requests. Integration/browser tests use published fixtures only in their generated test databases; there is no application endpoint that lets landlords approve their own listings.

## Maintainable boundaries

```mermaid
flowchart LR
    MVC[MVC views and typed HTTP client] --> API[API controllers and policies]
    API --> Services[Application viewing / notification services]
    Services --> Rules[Pure ViewingRules + TimeProvider]
    Services --> Interfaces[Repository interfaces]
    Interfaces --> SQL[Infrastructure repositories / SQL transactions]
```

- `ViewingRules` has no EF, HTTP, file storage or wall-clock dependency. It validates time windows, effective expiry and permitted transitions.
- `ViewingService` validates shared request contracts and supplies UTC time using injected `TimeProvider`. Tests control time without changing the machine clock.
- `IViewingRepository` defines explicit viewing operations. `ViewingRepository` supplies scoped ownership queries, transactions, scheduling locks and persistence. Controllers never access EF entities or DbContext.
- Notification reads and mark-as-read behavior have their own service/repository interfaces. Later community features can reuse the inbox without depending on scheduling. Viewing actions still insert their notification in the same transaction as the action.
- Shared DTOs contain only transport fields. MVC references only Shared.Contracts, keeps API credentials in the existing server ticket store and uses a dedicated typed client with individual bearer headers.
- `OperationException` represents expected application failures. The API's `ExpectedProblemMiddleware` translates these and existing listing failures into no-store ProblemDetails; unexpected exceptions retain the general exception handler.
- Existing rowversions provide stale-form protection. No custom token cryptography, duplicated scheduling tables, generic EF repository or new infrastructure service was introduced.

Full-suite verification exposed a repeated timeout in the earlier discovery query. Its cheapest-unit fields each repeated an ordered lookup. `ListingRepository` now aggregates by property ID and selects the cheapest matching row once for all card fields. Existing filtering, matching-unit prices, marker limits and pagination are retained and covered by the existing 11 discovery cases. No command timeout was raised. Viewing integration fixtures also remove their own generated users, properties and requests so later seed assertions do not depend on execution order.

## Scheduling policy

All viewing screens show South African time (SAST, UTC+02:00). HTML `datetime-local` inputs are interpreted with the explicit +02:00 offset, independently of the machine or browser timezone. API timestamps are DateTimeOffset values, normalized to UTC for storage; equivalent instants in other offsets are accepted. Server validation is authoritative.

Requests must start in the future, within the next 90 days, last 15–120 minutes, and remain between 08:00 and 18:00 SAST on one calendar day. These are explicit MVP product rules, centralized for later review. A landlord cannot request a viewing of their own property, even with multiple roles.

A tenant may have one active request per unit and at most 20 active requests overall. Active means pending before its preferred end, or confirmed before its confirmed end. New requests cannot overlap that tenant's active requested/confirmed windows. Adjacent windows are permitted: intervals use `[start, end)` semantics. A pending request does not reserve the landlord's calendar.

Confirmation accepts exactly the tenant's requested time. This phase has no implicit rescheduling or counteroffer flow. Before confirming, the server rechecks publication, availability, active type and non-demo status, then rejects overlaps with either the landlord's confirmed appointments across all their units or the tenant's confirmed appointments.

Concurrent requests and decisions use transaction-owned SQL Server `sp_getapplock` resources per tenant and landlord, with hashed identifiers, deterministic lock ordering and a five-second acquisition timeout. Resources are scoped by SQL Server to the database and released by transaction completion/rollback. A RepeatableRead transaction holds eligibility reads through the mutation. This prevents a check-then-insert race across API processes, not just inside one web-server instance. Busy/deadlocked schedules return 409 for a retry; there is no broad automatic retry of a mutation. Queries for landlord and tenant conflicts are separate so existing ownership/scheduling indexes remain useful.

## Status transitions

```mermaid
stateDiagram-v2
    [*] --> Pending
    Pending --> Confirmed: Landlord confirms requested time
    Pending --> Declined: Landlord declines
    Pending --> Cancelled: Tenant or landlord cancels
    Pending --> Expired: Preferred end passes
    Confirmed --> Cancelled: Tenant before start / landlord
    Confirmed --> Completed: Landlord after confirmed end
```

Terminal statuses cannot be reopened. Tenants can cancel only their own pending requests or future confirmed appointments; they cannot confirm, decline or complete a request. Landlords can act only on requests for properties they currently own. Completion records a completed viewing, not proof of tenancy, and will support the Phase 8 review eligibility policy.

Pending expiry is derived for reads/filtering after the preferred end; a GET does not mutate the database, create audit events or send an expiry notification. The persisted row can remain Pending until a future expiry worker materializes it. Scheduling queries exclude elapsed pending requests. Past confirmed appointments remain Confirmed until the landlord records completion or cancellation, preserving the distinction between elapsed time and actual attendance.

Every submitted request and successful decision records an audit action. Request creation notifies the landlord. Landlord decisions notify the tenant; tenant cancellation notifies the landlord. The viewing mutation, audit and notification are committed together. A failed validation, conflict, stale form or failed transaction creates no success notification. Read/unread is versioned and owner-scoped; marking an already-read item is idempotent. Notifications are in-app only, with refresh-based retrieval: no email, SMS, push subscription or external message is sent.

## Access and privacy

Tenant routes require the Tenant policy, landlord routes the Landlord policy. The API takes the actor from the validated principal; browser-posted tenant/landlord IDs, statuses and confirmation timestamps do not determine ownership or state. Detail reads are scoped to the current participant's tenant or landlord perspective, including multi-role accounts. Unknown and foreign requests/notifications produce the same 404. Administrators do not implicitly bypass participant access through these endpoints.

Participant DTOs include listing/unit names, the other participant's profile/display name, proposed/confirmed times, private messages, status and version. They do not automatically reveal street addresses, exact coordinates, email, phone, Identity IDs, password hashes or verification documents. User messages are escaped by Razor. Participants can intentionally share meeting arrangements in their private message, so the UI advises against identity/banking information and never implies a public map pin is a meeting address.

HTTPS, existing server-side cookies, anti-forgery checks for MVC POSTs, no-store responses, bounded bodies and per-request bearer headers are retained. Viewing/notification writes use a 30-request/minute limiter per authenticated user; authentication now runs before rate-limit partition selection. Existing account IP limits and photo upload concurrency limits remain configured. Request/history pages use 12 items per page and notifications 24, with bounded page numbers and validated status filters.

## Routes and local use

Start API and MVC using their HTTPS launch profiles as documented in Phase 5. With a published non-demo unit, open its property page and select **Request a viewing**. Guests are redirected to sign-in and returned to the selected request form. Tenant accounts use `/Viewings`; landlord accounts use `/Viewings/Landlord`. Both use `/Notifications` and participant-scoped `/Viewings/{id}`.

| API route | Access / purpose |
| --- | --- |
| `GET /api/v1/viewings/units/{unitId}` | Tenant; eligible public unit summary |
| `POST /api/v1/viewings` | Tenant; proposed window and optional message |
| `GET /api/v1/viewings/mine?page=1&status=Pending` | Tenant; own history |
| `GET /api/v1/viewings/landlord?page=1&status=Confirmed` | Landlord; own request management |
| `GET /api/v1/viewings/{id}` | Current participant only |
| `PATCH /api/v1/viewings/{id}/cancel` | Tenant; latest version |
| `PATCH /api/v1/viewings/{id}/decision` | Owning landlord; latest version, decision and optional response |
| `GET /api/v1/notifications?page=1` | Authenticated user's inbox |
| `PATCH /api/v1/notifications/{id}/read` | Owner; latest notification version |

Decisions use the shared `ViewingDecision` values Confirm=1, Decline=2, Cancel=3, Complete=4. Requests cannot post an arbitrary desired persisted status. Stale mutations return 409. A changed/unavailable listing also blocks confirmation. History remains available to the participants after a listing becomes unavailable, so they can still manage existing arrangements.

## Verification

```powershell
dotnet build Accomodations.sln --no-restore -m:1 -nodeReuse:false -p:UseSharedCompilation=false
dotnet test KhayaMap.Tests --no-build --no-restore
dotnet ef migrations has-pending-model-changes --project KhayaMap.Infrastructure --startup-project KhayaMap.Api --no-build
npm.cmd ci --prefix tools/browser-qa
./tools/browser-qa/verify-phase7.ps1
```

The suite now contains 106 cases: the previous 82 plus 14 pure viewing-rule cases and 10 SQL-backed viewing cases. New coverage includes SAST windows and boundaries, status permissions, completion timing, private participant DTOs, unavailable/demo/self-owned units, duplicates and adjacent windows, simultaneous duplicate submissions, overlapping confirmations across units, stale decisions, notification atomicity/ownership, cancellation, derived expiry and paginated histories. SQL concurrency tests use separate scoped contexts against real SQL Express; no in-memory provider is substituted.

The browser wrapper creates a regex-validated `KhayaMap_Test_Viewings_<guid>` database, starts owned HTTPS listeners at MVC 5672/API 5681, and restores its process environment in `finally`. The browser creates isolated accounts; its SQL fixture helper publishes clearly labeled synthetic units only inside that generated database, and creates a past confirmed fixture to exercise completion without changing system time. The wrapper stops its owned processes and drops only that generated database. It does not create viewings, accounts or approved listings in `KhayaMap.Development`.

Browser checks cover public-property request links and sign-in return paths, SAST inputs, pending/confirmed messaging, request history, confirmation/decline/cancellation/completion, overlap rejection and released slots, forged ownership/status input, private notifications, mark-as-read ownership, anti-forgery, escaped messages and responsive layouts. Screenshots and logs live under ignored `artifacts/phase-7/`. Run SQL and browser checks sequentially on this memory-constrained development machine; do not change SQL settings just to make a check pass.

### Observed results — 9 November 2026

- Solution build: succeeded, zero warnings and errors.
- Final combined regression run after unused applications were closed: **106 passed, zero failed or skipped**, with a reported test duration of 27 seconds. The final binaries also passed three non-overlapping batches: 24 viewing cases, 11 discovery cases and 71 remaining regression cases.
- EF model check: no pending changes; no migration added.
- HTTPS browser wrapper: passed the complete tenant/landlord flow, privacy/ownership/CSRF checks and responsive checks. Desktop request and mobile history/management screenshots were visually inspected. No page JavaScript errors were reported.
- Cleanup: no `KhayaMap_Test_*` databases or Phase 7 verification listeners remained. Development API/MVC listeners were restored at their usual ports; readiness, Swagger and MVC sign-in returned HTTP 200.
- Earlier combined attempts encountered a discovery multi-unit timeout while SQL reported `RESOURCE_SEMAPHORE` waits and low physical memory on this 8 GB machine. After the user closed unused applications, the complete suite passed in one run. No SQL memory settings, timeouts or assertions were weakened. Keep sufficient memory available for SQL-backed verification.

The bounded-batch fallback used during the earlier memory pressure was:

```powershell
dotnet test KhayaMap.Tests --no-build --no-restore --filter 'FullyQualifiedName~ViewingRulesTests|FullyQualifiedName~ViewingTests'
dotnet test KhayaMap.Tests --no-build --no-restore --filter 'FullyQualifiedName~DiscoveryTests'
dotnet test KhayaMap.Tests --no-build --no-restore --filter 'FullyQualifiedName!~DiscoveryTests&FullyQualifiedName!~ViewingTests&FullyQualifiedName!~ViewingRulesTests'
```

## Changed files

- Contracts: viewing request/response DTOs and notification responses.
- Application: pure rules, services, explicit repository/service interfaces and expected operation exception.
- Infrastructure: viewing and notification repositories, transaction-owned scheduling locks and DI.
- Discovery repository: count distinct matching properties directly, aggregate map pins without unit-detail lookups, and select one cheapest matching unit ID before joining its details. This preserves filtering, property grouping, pagination and public DTOs while removing repeated display-only work from count/map SQL.
- API: viewing/notification controllers, common expected-problem middleware, authenticated write-rate partition ordering.
- MVC: typed viewing client, controller, request/history/details/inbox views, view models/formatting and CSS; property/profile/dashboard/navigation/privacy integration.
- Tests: rule and SQL viewing tests; isolated Phase 7 browser wrapper and end-to-end script.
- Documentation: this guide and root/test READMEs.

Work remains isolated on the local `feature/viewing-requests` branch. Phase 8 should use persisted Completed viewings as its eligibility basis and keep moderation and verification separate. Before public release, scheduling policy, notification delivery/retention, operational monitoring, accessibility and security still need the Phase 10 review.

## Technical references

- [SQL Server transaction-owned application locks and return codes](https://learn.microsoft.com/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql)
- [EF Core transactions](https://learn.microsoft.com/ef/core/saving/transactions)
- [EF Core optimistic concurrency and rowversions](https://learn.microsoft.com/ef/core/saving/concurrency)
