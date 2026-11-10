namespace KhayaMap.Shared.Contracts.Responses;

public sealed record ViewingTargetResponse(long RentalUnitId, long PropertyId, string PropertyTitle, string UnitName, string Area, string LandlordName);
public sealed record ViewingResponse(long Id, long PropertyId, long RentalUnitId, string PropertyTitle, string UnitName,
    string OtherPartyName, string Status, DateTimeOffset PreferredStartTime, DateTimeOffset PreferredEndTime,
    DateTimeOffset? ConfirmedStartTime, DateTimeOffset? ConfirmedEndTime, string? TenantMessage, string? LandlordResponse,
    DateTimeOffset CreatedAt, string Version, bool IsLandlordView);
public sealed record ViewingListResponse(IReadOnlyList<ViewingResponse> Items, int TotalCount, int Page, int PageSize);
public sealed record NotificationResponse(long Id, string Title, string Message, long? ViewingId, bool IsRead, DateTimeOffset CreatedAt, string Version);
public sealed record NotificationListResponse(IReadOnlyList<NotificationResponse> Items, int TotalCount, int UnreadCount, int Page, int PageSize);
public sealed record CreatedViewingResponse(long Id);
