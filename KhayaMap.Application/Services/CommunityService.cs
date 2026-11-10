using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Services;

public sealed class CommunityService(ICommunityRepository repository, TimeProvider clock) : ICommunityService
{
    private static void Page(int page) => CommunityRules.Validate(new CommunityPageRequest { Page = page });
    public Task<CommunityTargetResponse?> TargetAsync(string actor, long propertyId, CancellationToken ct)
        => repository.TargetAsync(actor, propertyId, ct);
    public Task<CommunityPage<FavouriteResponse>> FavouritesAsync(string actor, int page, CancellationToken ct)
    { Page(page); return repository.FavouritesAsync(actor, page, ct); }
    public Task SaveFavouriteAsync(string actor, long unitId, CancellationToken ct)
        => repository.SaveFavouriteAsync(actor, unitId, clock.GetUtcNow(), ct);
    public Task RemoveFavouriteAsync(string actor, long unitId, CancellationToken ct)
        => repository.RemoveFavouriteAsync(actor, unitId, ct);
    public Task<CommunityPage<EligibleReviewResponse>> EligibleAsync(string actor, int page, long? viewingId, CancellationToken ct)
    { Page(page); if (viewingId <= 0) throw CommunityRules.Invalid("Choose a valid viewing."); return repository.EligibleAsync(actor, page, viewingId, clock.GetUtcNow(), ct); }
    public Task<long> ReviewAsync(string actor, CreateReviewRequest request, CancellationToken ct)
    { CommunityRules.Validate(request); request.Comment = CommunityRules.Text(request.Comment, 3000); return repository.ReviewAsync(actor, request, clock.GetUtcNow(), ct); }
    public Task<CommunityPage<PublicQuestionResponse>?> QuestionsAsync(long propertyId, int page, CancellationToken ct)
    { Page(page); return repository.QuestionsAsync(propertyId, page, ct); }
    public Task<long> QuestionAsync(string actor, long propertyId, CreateQuestionRequest request, CancellationToken ct)
    { CommunityRules.Validate(request); return repository.QuestionAsync(actor, propertyId, CommunityRules.Text(request.Text, 1500), clock.GetUtcNow(), ct); }
    public Task<long> ReplyAsync(string actor, CommunityContentKind kind, long id, CreateReplyRequest request, CancellationToken ct)
    {
        CommunityRules.Validate(request);
        if (kind is not (CommunityContentKind.Review or CommunityContentKind.Question)) throw CommunityRules.Invalid("Choose a review or question.");
        return repository.ReplyAsync(actor, kind, id, CommunityRules.Text(request.Text, 2000), ct);
    }
    public Task<long> ReportAsync(string actor, long propertyId, CreateReportRequest request, CancellationToken ct)
    { CommunityRules.Validate(request); request.Description = CommunityRules.Text(request.Description, 3000); return repository.ReportAsync(actor, propertyId, request, clock.GetUtcNow(), ct); }
    public Task<CommunityPage<CommunityActivityResponse>> ActivityAsync(string actor, string kind, int page, CancellationToken ct)
    { Page(page); if (kind is not ("Review" or "Question" or "Report")) throw CommunityRules.Invalid("Choose reviews, questions or reports."); return repository.ActivityAsync(actor, kind, page, ct); }
    public Task<CommunityPage<LandlordCommunityResponse>> LandlordAsync(string actor, string kind, int page, CancellationToken ct)
    { Page(page); if (kind is not ("Review" or "Question")) throw CommunityRules.Invalid("Choose reviews or questions."); return repository.LandlordAsync(actor, kind, page, ct); }
    public Task<CommunityPage<CommunityModerationResponse>> QueueAsync(string actor, CommunityModerationListRequest request, CancellationToken ct)
    { CommunityRules.Validate(request); return repository.QueueAsync(actor, request, ct); }
    public Task ModerateAsync(string actor, CommunityContentKind kind, long id, CommunityModerationRequest request, CancellationToken ct)
    {
        CommunityRules.Validate(request);
        if (!Enum.IsDefined(kind)) throw CommunityRules.Invalid("Choose a supported content type.");
        request.Reason = CommunityRules.Text(request.Reason, 1000);
        return repository.ModerateAsync(actor, kind, id, request, ct);
    }
}
