using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Repositories;

public sealed partial class CommunityRepository
{
    private async Task RequireModeratorAsync(string actor, CancellationToken ct)
    {
        if (!await (from link in db.UserRoles join role in db.Roles on link.RoleId equals role.Id
                    where link.UserId == actor && role.Name == "Administrator" select link.UserId).AnyAsync(ct))
            throw new OperationException(403, "Administrator permission is required.");
    }

    public async Task<CommunityPage<CommunityModerationResponse>> QueueAsync(string actor, CommunityModerationListRequest request, CancellationToken ct)
    {
        await RequireModeratorAsync(actor, ct);
        var status = Enum.Parse<ContentStatus>(request.Status);
        var query = Content(request.Kind).Where(x => x.Status == status);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Skip((request.Page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new(rows.Select(x => new CommunityModerationResponse(x.Id, request.Kind.ToString(), x.PropertyId, x.Title,
            x.Text, x.Rating, x.Status.ToString(), x.CreatedAt, Convert.ToBase64String(x.Version), x.ParentText, x.ParentStatus?.ToString())).ToArray(), count, request.Page, PageSize);
    }

    public async Task ModerateAsync(string actor, CommunityContentKind kind, long id, CommunityModerationRequest request, CancellationToken ct)
    {
        await RequireModeratorAsync(actor, ct);
        await WriteAsync(actor, async () =>
        {
            var row = await Content(kind).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw CommunityRules.Missing();
            if (row.Author == actor || row.Landlord == actor || row.ParentAuthor == actor)
                throw new OperationException(403, "Another administrator must moderate contributions involving your account or property.");
            if (Convert.ToBase64String(row.Version) != request.Version) throw CommunityRules.Conflict("This contribution changed. Reload the moderation queue.");
            var next = CommunityRules.Moderate(row.Status, request.Decision);
            if (next == ContentStatus.Approved && !row.Publishable)
                throw CommunityRules.Conflict("The listing, viewing or parent contribution is not eligible for publication.");
            MutableEntity entity;
            switch (kind)
            {
                case CommunityContentKind.Review:
                    var review = await db.Reviews.SingleAsync(x => x.Id == id, ct); review.Status = next; entity = review; break;
                case CommunityContentKind.ReviewResponse:
                    var response = await db.ReviewResponses.SingleAsync(x => x.Id == id, ct); response.Status = next; entity = response; break;
                case CommunityContentKind.Question:
                    var question = await db.PropertyQuestions.SingleAsync(x => x.Id == id, ct); question.Status = next; entity = question; break;
                case CommunityContentKind.Answer:
                    var answer = await db.PropertyAnswers.SingleAsync(x => x.Id == id, ct); answer.Status = next; entity = answer; break;
                default: throw CommunityRules.Invalid("Choose a supported content type.");
            }
            // Compare again against the tracked entity and let SQL rowversion guard competing writes.
            if (Convert.ToBase64String(entity.RowVersion) != request.Version) throw CommunityRules.Conflict("This contribution changed. Reload the queue.");
            Audit(actor, "CommunityModerated", kind.ToString(), id, System.Text.Json.JsonSerializer.Serialize(new
            { Previous = row.Status.ToString(), Next = next.ToString(), request.Reason }));
            db.Notifications.Add(new Notification { UserId = row.Author, Type = NotificationType.Moderation,
                Title = "Community contribution " + next.ToString().ToLowerInvariant(),
                Message = "A moderator updated your contribution. Open your community activity or landlord community page to see its status." });
        }, ct);
    }
}
