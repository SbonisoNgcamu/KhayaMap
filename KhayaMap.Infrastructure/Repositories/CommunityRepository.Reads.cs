using KhayaMap.Application.Services;
using KhayaMap.Domain.Enums;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Repositories;

public sealed partial class CommunityRepository
{
    // A shared internal projection keeps ownership and parent relationships consistent
    // across private history, landlord responses and moderation. No identity IDs leave it.
    private IQueryable<ContentRow> Content(CommunityContentKind kind) => kind switch
    {
        CommunityContentKind.Review =>
            from r in db.Reviews.AsNoTracking()
            join v in db.ViewingRequests on r.ViewingRequestId equals v.Id
            join u in db.RentalUnits on v.RentalUnitId equals u.Id
            join p in db.Properties on u.PropertyId equals p.Id
            join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
            select new ContentRow { Id = r.Id, PropertyId = p.Id, Title = p.Title, Text = r.Comment, Rating = r.Rating,
                Status = r.Status, CreatedAt = r.CreatedAt, Version = r.RowVersion, Author = v.TenantUserId, Landlord = l.UserId,
                Publishable = !p.IsDemonstration && p.Status == ListingStatus.Published && u.Status == UnitStatus.Published &&
                    v.Status == ViewingStatus.Completed && db.AccommodationTypes.Any(t => t.Id == u.AccommodationTypeId && t.IsActive) },
        CommunityContentKind.ReviewResponse =>
            from response in db.ReviewResponses.AsNoTracking()
            join r in db.Reviews on response.ReviewId equals r.Id
            join v in db.ViewingRequests on r.ViewingRequestId equals v.Id
            join u in db.RentalUnits on v.RentalUnitId equals u.Id
            join p in db.Properties on u.PropertyId equals p.Id
            join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
            select new ContentRow { Id = response.Id, PropertyId = p.Id, Title = p.Title, Text = response.ResponseText,
                Status = response.Status, CreatedAt = response.CreatedAt, Version = response.RowVersion, Author = response.LandlordUserId,
                Landlord = l.UserId, ParentText = r.Comment, ParentStatus = r.Status, ParentAuthor = v.TenantUserId,
                Publishable = !p.IsDemonstration && p.Status == ListingStatus.Published && u.Status == UnitStatus.Published &&
                    v.Status == ViewingStatus.Completed && r.Status == ContentStatus.Approved && response.LandlordUserId == l.UserId &&
                    db.AccommodationTypes.Any(t => t.Id == u.AccommodationTypeId && t.IsActive) },
        CommunityContentKind.Question =>
            from q in db.PropertyQuestions.AsNoTracking()
            join p in db.Properties on q.PropertyId equals p.Id
            join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
            select new ContentRow { Id = q.Id, PropertyId = p.Id, Title = p.Title, Text = q.QuestionText,
                Status = q.Status, CreatedAt = q.CreatedAt, Version = q.RowVersion, Author = q.UserId, Landlord = l.UserId,
                Publishable = !p.IsDemonstration && p.Status == ListingStatus.Published },
        CommunityContentKind.Answer =>
            from answer in db.PropertyAnswers.AsNoTracking()
            join q in db.PropertyQuestions on answer.QuestionId equals q.Id
            join p in db.Properties on q.PropertyId equals p.Id
            join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
            select new ContentRow { Id = answer.Id, PropertyId = p.Id, Title = p.Title, Text = answer.AnswerText,
                Status = answer.Status, CreatedAt = answer.CreatedAt, Version = answer.RowVersion, Author = answer.LandlordUserId,
                Landlord = l.UserId, ParentText = q.QuestionText, ParentStatus = q.Status, ParentAuthor = q.UserId,
                Publishable = !p.IsDemonstration && p.Status == ListingStatus.Published && q.Status == ContentStatus.Approved && answer.LandlordUserId == l.UserId },
        _ => throw CommunityRules.Invalid("Choose a supported content type.")
    };

    public async Task<CommunityPage<PublicQuestionResponse>?> QuestionsAsync(long propertyId, int page, CancellationToken ct)
    {
        if (!await db.Properties.AnyAsync(p => p.Id == propertyId && p.Status == ListingStatus.Published &&
            (visibility.IncludeDemonstrations || !p.IsDemonstration), ct)) return null;
        var query = db.PropertyQuestions.AsNoTracking().Where(q => q.PropertyId == propertyId && q.Status == ContentStatus.Approved);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(q => q.CreatedAt).ThenByDescending(q => q.Id).Skip((page - 1) * PageSize).Take(PageSize)
            .Select(q => new { q.Id, q.QuestionText, q.CreatedAt,
                Answer = (from a in db.PropertyAnswers join p in db.Properties on q.PropertyId equals p.Id
                          join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
                          where a.QuestionId == q.Id && a.Status == ContentStatus.Approved && a.LandlordUserId == l.UserId
                          select a.AnswerText).FirstOrDefault() }).ToListAsync(ct);
        return new(rows.Select(x => new PublicQuestionResponse(x.Id, x.QuestionText, x.CreatedAt, x.Answer)).ToArray(), count, page, PageSize);
    }

    public async Task<CommunityPage<CommunityActivityResponse>> ActivityAsync(string actor, string kind, int page, CancellationToken ct)
    {
        if (kind == "Report")
        {
            var reports = from r in db.ListingReports.AsNoTracking() join p in db.Properties on r.PropertyId equals p.Id
                          where r.ReportedByUserId == actor select new { r, p.Title };
            var count = await reports.CountAsync(ct);
            var rows = await reports.OrderByDescending(x => x.r.CreatedAt).ThenByDescending(x => x.r.Id)
                .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
            return new(rows.Select(x => new CommunityActivityResponse(kind, x.r.Id, x.r.PropertyId, x.Title,
                x.r.Description, null, x.r.Status.ToString(), x.r.CreatedAt)).ToArray(), count, page, PageSize);
        }
        var content = Content(kind == "Review" ? CommunityContentKind.Review : CommunityContentKind.Question).Where(x => x.Author == actor);
        var total = await content.CountAsync(ct);
        var items = await content.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new(items.Select(x => new CommunityActivityResponse(kind, x.Id, x.PropertyId, x.Title, x.Text, x.Rating, x.Status.ToString(), x.CreatedAt)).ToArray(), total, page, PageSize);
    }

    public async Task<CommunityPage<LandlordCommunityResponse>> LandlordAsync(string actor, string kind, int page, CancellationToken ct)
    {
        var query = Content(kind == "Review" ? CommunityContentKind.Review : CommunityContentKind.Question)
            .Where(x => x.Landlord == actor && x.Status == ContentStatus.Approved && x.Publishable);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        var ids = rows.Select(x => x.Id).ToArray();
        // One bounded reply query for the page; no N+1 requests and no other owner's replies.
        var replies = kind == "Review"
            ? await db.ReviewResponses.AsNoTracking().Where(x => ids.Contains(x.ReviewId) && x.LandlordUserId == actor)
                .Select(x => new { Parent = x.ReviewId, Text = x.ResponseText, x.Status }).ToListAsync(ct)
            : await db.PropertyAnswers.AsNoTracking().Where(x => ids.Contains(x.QuestionId) && x.LandlordUserId == actor)
                .Select(x => new { Parent = x.QuestionId, Text = x.AnswerText, x.Status }).ToListAsync(ct);
        return new(rows.Select(x =>
        {
            var reply = replies.SingleOrDefault(r => r.Parent == x.Id);
            return new LandlordCommunityResponse(kind, x.Id, x.PropertyId, x.Title, x.Text, x.Rating, reply?.Text, reply?.Status.ToString());
        }).ToArray(), count, page, PageSize);
    }

    private sealed class ContentRow
    {
        public long Id { get; init; }
        public long PropertyId { get; init; }
        public string Title { get; init; } = "";
        public string Text { get; init; } = "";
        public int? Rating { get; init; }
        public ContentStatus Status { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public byte[] Version { get; init; } = [];
        public string Author { get; init; } = "";
        public string Landlord { get; init; } = "";
        public bool Publishable { get; init; }
        public string? ParentText { get; init; }
        public ContentStatus? ParentStatus { get; init; }
        public string? ParentAuthor { get; init; }
    }
}
