using System.Data;
using System.Security.Cryptography;
using System.Text;
using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Application.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Repositories;

public sealed partial class CommunityRepository(KhayaMapDbContext db, PublicListingVisibility visibility) : ICommunityRepository
{
    private const int PageSize = 12;
    private IQueryable<Property> Published => db.Properties.AsNoTracking().Where(p => p.Status == ListingStatus.Published && !p.IsDemonstration);

    public Task<CommunityTargetResponse?> TargetAsync(string actor, long propertyId, CancellationToken ct) =>
        (from p in Published join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
         where p.Id == propertyId && l.UserId != actor
         select new CommunityTargetResponse(p.Id, p.Title, null, null)).SingleOrDefaultAsync(ct);

    public async Task<CommunityPage<FavouriteResponse>> FavouritesAsync(string actor, int page, CancellationToken ct)
    {
        var query = from f in db.Favourites.AsNoTracking()
                    join u in db.RentalUnits on f.RentalUnitId equals u.Id
                    join p in db.Properties on u.PropertyId equals p.Id
                    join a in db.Addresses on p.AddressId equals a.Id
                    where f.UserId == actor
                    select new { f, u, p, a.LocalityText,
                        Visible = p.Status == ListingStatus.Published && !p.IsDemonstration && u.Status == UnitStatus.Published &&
                            u.IsAvailable && db.AccommodationTypes.Any(t => t.Id == u.AccommodationTypeId && t.IsActive) };
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.f.CreatedAt).ThenByDescending(x => x.f.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        // Retain the user's saved slot without exposing later-unpublished listing content.
        return new(rows.Select(x => new FavouriteResponse(x.u.Id, x.Visible ? x.p.Id : null,
            x.Visible ? x.p.Title : "This saved place is currently unavailable", x.Visible ? x.u.UnitName : "Saved unit",
            x.Visible ? x.u.MonthlyRent : null, x.Visible ? x.LocalityText : null, x.Visible, x.f.CreatedAt)).ToArray(), count, page, PageSize);
    }

    public Task SaveFavouriteAsync(string actor, long unitId, DateTimeOffset now, CancellationToken ct) => WriteAsync(actor, async () =>
    {
        if (await db.Favourites.AnyAsync(x => x.UserId == actor && x.RentalUnitId == unitId, ct)) return;
        var available = from u in db.RentalUnits join p in Published on u.PropertyId equals p.Id
                        join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
                        where u.Id == unitId && u.Status == UnitStatus.Published && u.IsAvailable && l.UserId != actor &&
                            db.AccommodationTypes.Any(t => t.Id == u.AccommodationTypeId && t.IsActive) select u.Id;
        if (!await available.AnyAsync(ct)) throw CommunityRules.Missing();
        if (await db.Favourites.CountAsync(x => x.UserId == actor, ct) >= 200) throw CommunityRules.Conflict("You can save up to 200 units. Remove an old favourite first.");
        db.Favourites.Add(new Favourite { UserId = actor, RentalUnitId = unitId, CreatedAt = now });
        Audit(actor, "FavouriteSaved", "RentalUnit", unitId);
    }, ct);

    public Task RemoveFavouriteAsync(string actor, long unitId, CancellationToken ct) => WriteAsync(actor, async () =>
    {
        var row = await db.Favourites.SingleOrDefaultAsync(x => x.UserId == actor && x.RentalUnitId == unitId, ct);
        if (row is null) return;
        db.Favourites.Remove(row); Audit(actor, "FavouriteRemoved", "RentalUnit", unitId);
    }, ct);

    private IQueryable<EligibleRow> Completed(string actor, DateTimeOffset now) =>
        from v in db.ViewingRequests.AsNoTracking()
        join u in db.RentalUnits on v.RentalUnitId equals u.Id
        join p in db.Properties on u.PropertyId equals p.Id
        join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
        join r in db.Reviews on v.Id equals r.ViewingRequestId into reviews
        from r in reviews.DefaultIfEmpty()
        where v.TenantUserId == actor && v.Status == ViewingStatus.Completed && v.ConfirmedEndTime <= now && !p.IsDemonstration && l.UserId != actor
        select new EligibleRow { ViewingId = v.Id, PropertyId = p.Id, Title = p.Title, UnitName = u.UnitName,
            End = v.ConfirmedEndTime!.Value, ReviewId = r == null ? null : r.Id,
            CanReview = r == null && p.Status == ListingStatus.Published && u.Status == UnitStatus.Published &&
                db.AccommodationTypes.Any(t => t.Id == u.AccommodationTypeId && t.IsActive) };

    public async Task<CommunityPage<EligibleReviewResponse>> EligibleAsync(string actor, int page, long? viewingId, DateTimeOffset now, CancellationToken ct)
    {
        var query = Completed(actor, now);
        if (viewingId.HasValue) query = query.Where(x => x.ViewingId == viewingId);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.End).ThenByDescending(x => x.ViewingId).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new(rows.Select(x => new EligibleReviewResponse(x.ViewingId, x.PropertyId, x.Title, x.UnitName, x.End, x.CanReview, x.ReviewId)).ToArray(), count, page, PageSize);
    }

    public async Task<long> ReviewAsync(string actor, CreateReviewRequest request, DateTimeOffset now, CancellationToken ct)
    {
        var review = new Review { ViewingRequestId = request.ViewingRequestId, Rating = request.Rating, Comment = request.Comment };
        await WriteAsync(actor, async () =>
        {
            var eligibility = await Completed(actor, now).SingleOrDefaultAsync(x => x.ViewingId == request.ViewingRequestId, ct) ?? throw CommunityRules.Missing();
            if (!eligibility.CanReview) throw CommunityRules.Conflict("This viewing already has a review or the listing is no longer published.");
            var since = now.AddDays(-1);
            if (await (from r in db.Reviews join v in db.ViewingRequests on r.ViewingRequestId equals v.Id
                       where v.TenantUserId == actor && r.CreatedAt >= since select r.Id).CountAsync(ct) >= 5)
                throw CommunityRules.Conflict("You can submit up to five viewing reviews in 24 hours.");
            db.Reviews.Add(review); await db.SaveChangesAsync(ct); Audit(actor, "ReviewSubmitted", "Review", review.Id);
        }, ct);
        return review.Id;
    }

    public async Task<long> QuestionAsync(string actor, long propertyId, string text, DateTimeOffset now, CancellationToken ct)
    {
        var question = new PropertyQuestion { PropertyId = propertyId, UserId = actor, QuestionText = text };
        await WriteAsync(actor, async () =>
        {
            _ = await TargetAsync(actor, propertyId, ct) ?? throw CommunityRules.Missing();
            var since = now.AddDays(-1);
            var recent = db.PropertyQuestions.Where(x => x.UserId == actor && x.CreatedAt >= since);
            if (await recent.CountAsync(ct) >= 10) throw CommunityRules.Conflict("You can submit up to ten questions in 24 hours.");
            if (await recent.AnyAsync(x => x.PropertyId == propertyId && x.QuestionText == text, ct)) throw CommunityRules.Conflict("You have already asked this question. Check your activity for its status.");
            db.PropertyQuestions.Add(question); await db.SaveChangesAsync(ct); Audit(actor, "QuestionSubmitted", "Question", question.Id);
        }, ct);
        return question.Id;
    }

    public async Task<long> ReplyAsync(string actor, CommunityContentKind kind, long id, string text, CancellationToken ct)
    {
        long created = 0;
        await WriteAsync(actor, async () =>
        {
            var parent = await Content(kind).SingleOrDefaultAsync(x => x.Id == id && x.Landlord == actor && x.Status == ContentStatus.Approved && x.Publishable, ct)
                ?? throw CommunityRules.Missing();
            if (parent.Author == actor) throw CommunityRules.Conflict("You cannot respond to your own community contribution.");
            if (kind == CommunityContentKind.Review)
            {
                if (await db.ReviewResponses.AnyAsync(x => x.ReviewId == id, ct)) throw CommunityRules.Conflict("A response has already been submitted for this review.");
                var reply = new ReviewResponse { ReviewId = id, LandlordUserId = actor, ResponseText = text };
                db.ReviewResponses.Add(reply); await db.SaveChangesAsync(ct); created = reply.Id;
                Audit(actor, "ReviewResponseSubmitted", "ReviewResponse", created);
            }
            else
            {
                if (await db.PropertyAnswers.AnyAsync(x => x.QuestionId == id, ct)) throw CommunityRules.Conflict("An answer has already been submitted for this question.");
                var reply = new PropertyAnswer { QuestionId = id, LandlordUserId = actor, AnswerText = text };
                db.PropertyAnswers.Add(reply); await db.SaveChangesAsync(ct); created = reply.Id;
                Audit(actor, "AnswerSubmitted", "Answer", created);
            }
        }, ct);
        return created;
    }

    public async Task<long> ReportAsync(string actor, long propertyId, CreateReportRequest request, DateTimeOffset now, CancellationToken ct)
    {
        var report = new ListingReport { PropertyId = propertyId, ReportedByUserId = actor, Reason = (ReportReason)request.Reason, Description = request.Description };
        await WriteAsync(actor, async () =>
        {
            _ = await TargetAsync(actor, propertyId, ct) ?? throw CommunityRules.Missing();
            if (await db.ListingReports.AnyAsync(x => x.PropertyId == propertyId && x.ReportedByUserId == actor &&
                (x.Status == ReportStatus.Pending || x.Status == ReportStatus.Investigating), ct)) throw CommunityRules.Conflict("You already have an open report for this property.");
            var since = now.AddDays(-1);
            if (await db.ListingReports.CountAsync(x => x.ReportedByUserId == actor && x.CreatedAt >= since, ct) >= 5)
                throw CommunityRules.Conflict("You can submit up to five reports in 24 hours.");
            db.ListingReports.Add(report); await db.SaveChangesAsync(ct); Audit(actor, "ListingReported", "ListingReport", report.Id);
        }, ct);
        return report.Id;
    }

    private async Task WriteAsync(string actor, Func<Task> operation, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        try
        {
            var resource = "KhayaMap:community:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(actor)));
            await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @result int; EXEC @result=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000; IF @result < 0 THROW 51008, 'Community activity is busy.', 1;", ct);
            await operation(); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); throw CommunityRules.Conflict("This contribution changed. Reload it before continuing."); }
        catch (Exception error) when (error is Microsoft.Data.SqlClient.SqlException { Number: 1205 or 51008 } ||
            error is DbUpdateException { InnerException: Microsoft.Data.SqlClient.SqlException { Number: 1205 or 2601 or 2627 } })
        { db.ChangeTracker.Clear(); throw CommunityRules.Conflict("This contribution was already submitted or changed. Reload and try again."); }
        catch { db.ChangeTracker.Clear(); throw; }
    }

    private void Audit(string actor, string action, string kind, long id, string? metadata = null) => db.AuditLogs.Add(new AuditLog
    { ActorUserId = actor, Action = action, EntityType = kind, EntityId = id.ToString(System.Globalization.CultureInfo.InvariantCulture), MetadataJson = metadata });

    private sealed class EligibleRow
    {
        public long ViewingId { get; init; }
        public long PropertyId { get; init; }
        public string Title { get; init; } = "";
        public string UnitName { get; init; } = "";
        public DateTimeOffset End { get; init; }
        public long? ReviewId { get; init; }
        public bool CanReview { get; init; }
    }
}
