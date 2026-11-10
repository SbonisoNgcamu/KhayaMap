using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Interfaces.Services;

public interface ICommunityService
{
    Task<CommunityTargetResponse?> TargetAsync(string actor, long propertyId, CancellationToken ct);
    Task<CommunityPage<FavouriteResponse>> FavouritesAsync(string actor, int page, CancellationToken ct);
    Task SaveFavouriteAsync(string actor, long unitId, CancellationToken ct);
    Task RemoveFavouriteAsync(string actor, long unitId, CancellationToken ct);
    Task<CommunityPage<EligibleReviewResponse>> EligibleAsync(string actor, int page, long? viewingId, CancellationToken ct);
    Task<long> ReviewAsync(string actor, CreateReviewRequest request, CancellationToken ct);
    Task<CommunityPage<PublicQuestionResponse>?> QuestionsAsync(long propertyId, int page, CancellationToken ct);
    Task<long> QuestionAsync(string actor, long propertyId, CreateQuestionRequest request, CancellationToken ct);
    Task<long> ReplyAsync(string actor, CommunityContentKind kind, long id, CreateReplyRequest request, CancellationToken ct);
    Task<long> ReportAsync(string actor, long propertyId, CreateReportRequest request, CancellationToken ct);
    Task<CommunityPage<CommunityActivityResponse>> ActivityAsync(string actor, string kind, int page, CancellationToken ct);
    Task<CommunityPage<LandlordCommunityResponse>> LandlordAsync(string actor, string kind, int page, CancellationToken ct);
    Task<CommunityPage<CommunityModerationResponse>> QueueAsync(string actor, CommunityModerationListRequest request, CancellationToken ct);
    Task ModerateAsync(string actor, CommunityContentKind kind, long id, CommunityModerationRequest request, CancellationToken ct);
}
