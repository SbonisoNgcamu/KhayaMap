namespace KhayaMap.Shared.Contracts.Responses;

public sealed record CommunityPage<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
public sealed record CommunityCreatedResponse(long Id);
public sealed record CommunityTargetResponse(long PropertyId, string PropertyTitle, long? UnitId, string? UnitName);
public sealed record FavouriteResponse(long UnitId, long? PropertyId, string Title, string UnitName,
    decimal? MonthlyRent, string? Area, bool IsAvailable, DateTimeOffset SavedAt);
public sealed record EligibleReviewResponse(long ViewingId, long PropertyId, string PropertyTitle, string UnitName,
    DateTimeOffset CompletedWindowEnd, bool CanReview, long? ExistingReviewId);
public sealed record PublicQuestionResponse(long Id, string Text, DateTimeOffset CreatedAt, string? Answer);
public sealed record CommunityActivityResponse(string Kind, long Id, long PropertyId, string PropertyTitle,
    string Text, int? Rating, string Status, DateTimeOffset CreatedAt);
public sealed record LandlordCommunityResponse(string Kind, long Id, long PropertyId, string PropertyTitle,
    string Text, int? Rating, string? Reply, string? ReplyStatus);
public sealed record CommunityModerationResponse(long Id, string Kind, long PropertyId, string PropertyTitle,
    string Text, int? Rating, string Status, DateTimeOffset CreatedAt, string Version,
    string? ParentText, string? ParentStatus);
