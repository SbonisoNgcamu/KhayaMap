# Phase 2 data design

## Decisions made before implementation

Use the existing .NET 8 target and SQL Server Express (`.\SQLEXPRESS`), which is running and accepts Windows integrated authentication. The development database is `KhayaMap.Development`. LocalDB is not created for the executing user; using the working Express service avoids unnecessary instance setup. Connection strings remain configurable and contain no credentials in source.

Domain contains all entity classes, including `ApplicationUser : IdentityUser`. Its only framework package is `Microsoft.Extensions.Identity.Stores`, not EF Core. Identity's context, configurations, migrations, and seeding belong to Infrastructure. Domain remains independent of Application, Infrastructure, MVC, and API. API controllers continue to consume only Application interfaces and Contracts.

## Relationships and normalization

- Identity user → optional UserProfile and LandlordProfile: one-to-one, unique user foreign keys. Personal phone stays on Identity; a landlord's optional ContactPhone is a separate business contact, never implicitly public.
- Province → Municipalities → Suburbs: one-to-many. Names are unique within their parent. Address.SuburbId is optional; LocalityText preserves townships and unmatched localities without fake reference records.
- Property → Address: one-to-one, unique AddressId. A landlord has many properties; a property has many units. Unit-level accommodation type, price, deposit, and additional charges avoid duplicating a physical property for each room. Property type is omitted until there is a distinct business requirement.
- Property/Unit ↔ Amenity: explicit join entities with composite primary keys. Amenity category is a controlled enum. No comma-separated lists.
- Property and Unit → Images: one-to-many metadata only. Unique owner/display-order pairs and filtered unique cover indexes allow at most one cover per owner. Storage keys are not physical file paths. Upload/storage behavior is deferred to Phase 6.
- User ↔ Unit: Favourite has a unique user/unit key.
- Unit → Viewings: one-to-many; tenant comes from Identity. Review → Viewing is one-to-one. Review stores ViewingRequestId, not duplicate tenant/unit foreign keys; the tenant and unit are obtained through the viewing. This prevents contradictory review ownership and enforces one review per eligible viewing. The future review service must check Completed status; SQL foreign keys alone cannot establish eligibility.
- Review → optional single landlord response; Question → optional single landlord answer. Answers receive their own moderation status so an approved question cannot publish an unapproved answer.
- Property → questions, reports, moderation history; LandlordProfile → verification requests; User → notifications. Report reasons, moderation states, verification states, and notification types are controlled enums.
- Audit logs reference an optional actor; related entity identifiers in audit/notification records are metadata, not polymorphic foreign keys. No credentials or private documents belong in those records.

## Privacy and provenance improvements

Address coordinates and address lines are private storage. Separate Property.PublicLatitude/PublicLongitude hold deliberately approximate public map coordinates. Visibility defaults to Approximate; exact disclosure requires an explicit future authorized workflow. Future public repository projections must never select Address coordinates or contact/private Identity fields. No exact-address endpoint is introduced in this phase.

Property.IsDemonstration distinguishes fictional development fixtures. Seeded landlords remain Unverified. No actual owners, listing photographs, ID numbers, or verification documents are seeded. Reference data is migration-managed; demonstration listings are explicitly opted into only in Development. Admin provisioning is separate, opt-in, and reads credentials only from environment/user secrets.

## Integrity and concurrency

Business entities use SQL Server bigint identity keys; Identity retains its supported string keys and tables. Timestamps use DateTimeOffset and UTC defaults. Money uses decimal(18,2); coordinates use decimal(9,6). Required strings have deliberate maximum lengths. SQL check constraints enforce enum domains, nonnegative costs, sensible occupancy, coordinate ranges, ratings, image order, and valid viewing time intervals. Reviews have no default verified-tenancy claim.

Business foreign keys use NoAction: deletion must be deliberate, preserving moderation/viewing history and avoiding SQL Server multiple-cascade paths. Identity's built-in dependent tables retain the supported cascade behavior. Deleting users with business history requires a future anonymization/retention workflow; this phase does not claim legal compliance or implement account deletion. Join rows and image metadata must be explicitly removed before hard-deleting their owner.

SQL Server rowversion is configured on mutable profiles, addresses, properties, units, images, viewings, reviews/responses, questions/answers, reports, verification requests, and notifications. A stale save raises a concurrency exception; API conflict mapping belongs to the feature that exposes edits. Immutable audit and moderation history have no update token. An index supports one pending verification request per landlord. Viewing overlaps will require a transaction/serialization policy in Phase 7; an index and rowversion alone do not prevent overlapping inserts.

Indexes cover public status and approximate bounding-box coordinates, available-unit status/rent/type, landlord ownership, reference names, tenant/unit viewing time lookups, moderation queues, favourite uniqueness, and unread notifications. No public query loads all entities before filtering.

## Phase boundary

Phase 2 creates the complete foundational schema and reference seed, Identity stores/roles, explicit migrations, opt-in development data and optional admin provisioning, and a separate database readiness check through an Application service. It does not add account endpoints, property management, maps, viewing scheduling, review eligibility services, payments, or MAUI.

Tests use the real SQL Server provider against a uniquely named disposable test database, apply the actual migrations, and check relational constraints and rowversion behavior. Tests only drop databases they created with the `KhayaMap_Test_` prefix. Database-creation permission is needed; the configured development database is never dropped by tests.
