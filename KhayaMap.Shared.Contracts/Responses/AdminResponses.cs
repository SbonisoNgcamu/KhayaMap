namespace KhayaMap.Shared.Contracts.Responses;

public sealed record AdminDashboardResponse(int Users, int Landlords, int PendingListings, int PublishedListings,
    int OpenReports, int PendingVerifications, int PendingCommunity, int PendingViewings, int ConfirmedViewings, int CompletedViewings);
public sealed record AdminPropertyRow(long Id, string Title, string Landlord, string Status, bool IsDemonstration, DateTimeOffset UpdatedAt);
public sealed record AdminPropertyResponse(ManagedPropertyResponse Property, long LandlordProfileId, string Landlord, string Email,
    IReadOnlyList<AdminHistoryRow> History);
public sealed record AdminHistoryRow(DateTimeOffset At, string Previous, string Next, string Reason);
public sealed record AdminVerificationRow(long Id, string Landlord, string Email, string? Phone, string? Description,
    string Status, DateTimeOffset SubmittedAt, DateTimeOffset? ReviewedAt, string? Outcome, string Version);
public sealed record LandlordVerificationStatusResponse(string Status, IReadOnlyList<LandlordVerificationHistory> History);
public sealed record LandlordVerificationHistory(long Id, string Status, DateTimeOffset SubmittedAt, DateTimeOffset? ReviewedAt, string? Outcome);
public sealed record AdminReportRow(long Id, long PropertyId, string PropertyTitle, string Reason, string Description,
    string Status, DateTimeOffset CreatedAt, string Version);
public sealed record AdminUserRow(string Id, string Email, string Name, bool IsAdministrator, bool IsSuspended,
    DateTimeOffset? LockedUntil, DateTimeOffset CreatedAt, string Version);
public sealed record AdminAuditRow(long Id, DateTimeOffset At, string? ActorId, string Action, string Kind, string ResourceId, string? Details);
public sealed record AdminReferenceRow(long Id, string Name, string Description, long? ParentId, string IconName,
    int Category, bool IsActive, string Version);
public sealed record AdminReferenceOptions(IReadOnlyList<ReferenceOptionDto> Provinces, IReadOnlyList<ReferenceOptionDto> Municipalities,
    IReadOnlyList<ReferenceOptionDto> Landlords);
