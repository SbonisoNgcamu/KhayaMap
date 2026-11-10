using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Repositories;

public sealed partial class AdminRepository
{
    public async Task<LandlordVerificationStatusResponse> MyVerificationAsync(string actor, CancellationToken ct)
    {
        var profile = await db.LandlordProfiles.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == actor, ct) ?? throw CommunityRules.Missing();
        var rows = await db.LandlordVerificationRequests.AsNoTracking().Where(x => x.LandlordProfileId == profile.Id)
            .OrderByDescending(x => x.SubmittedAt).ThenByDescending(x => x.Id).Take(20).ToListAsync(ct);
        return new(profile.VerificationStatus.ToString(), rows.Select(x => new LandlordVerificationHistory(x.Id, x.Status.ToString(), x.SubmittedAt, x.ReviewedAt, x.RejectionReason)).ToArray());
    }
    public async Task RequestVerificationAsync(string actor, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        try
        {
            await LockAsync("verification-request:" + actor, ct);
            var profile = await db.LandlordProfiles.SingleOrDefaultAsync(x => x.UserId == actor, ct) ?? throw CommunityRules.Missing();
            if (!await ActiveLandlordAsync(actor, ct)) throw new OperationException(403, "An active landlord account is required.");
            if (profile.VerificationStatus is VerificationStatus.Pending or VerificationStatus.Verified) throw CommunityRules.Conflict("Your verification is already pending or completed.");
            if (profile.DisplayName.Trim().Length < 2 || string.IsNullOrWhiteSpace(profile.ContactPhone) || profile.ContactPhone.Length < 7 || (profile.Description?.Trim().Length ?? 0) < 20)
                throw CommunityRules.Invalid("Complete your landlord display name, contact phone and description before requesting verification.");
            if (await db.LandlordVerificationRequests.CountAsync(x => x.LandlordProfileId == profile.Id && x.SubmittedAt >= Now.AddDays(-1), ct) >= 3)
                throw CommunityRules.Conflict("You can request verification at most three times in 24 hours.");
            profile.VerificationStatus = VerificationStatus.Pending;
            db.LandlordVerificationRequests.Add(new LandlordVerificationRequest { LandlordProfileId = profile.Id, Status = VerificationStatus.Pending, SubmittedAt = Now });
            AuditEvent(actor, "LandlordVerificationRequested", "LandlordProfile", profile.Id.ToString());
            await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        }
        catch (Exception error) when (error is DbUpdateException || error is Microsoft.Data.SqlClient.SqlException { Number: 1205 or 51009 })
        { db.ChangeTracker.Clear(); throw CommunityRules.Conflict("Verification changed or a request is already pending. Reload its status."); }
    }
    public async Task<CommunityPage<AdminVerificationRow>> VerificationsAsync(string actor, AdminListRequest request, CancellationToken ct)
    {
        await RequireAdminAsync(actor, ct); Page(request);
        var query = from v in db.LandlordVerificationRequests.AsNoTracking() join l in db.LandlordProfiles on v.LandlordProfileId equals l.Id
                    join u in db.Users on l.UserId equals u.Id select new { v, l, u.Email };
        if (!string.IsNullOrWhiteSpace(request.Status))
        { if (!Enum.TryParse<VerificationStatus>(request.Status, out var status) || !Enum.IsDefined(status)) throw CommunityRules.Invalid("Choose a verification status."); query = query.Where(x => x.v.Status == status); }
        if (!string.IsNullOrWhiteSpace(request.Search)) query = query.Where(x => x.l.DisplayName.Contains(request.Search) || x.Email!.Contains(request.Search));
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.v.SubmittedAt).ThenByDescending(x => x.v.Id).Skip((request.Page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new(rows.Select(x => new AdminVerificationRow(x.v.Id, x.l.DisplayName, x.Email ?? "", x.l.ContactPhone, x.l.Description,
            x.v.Status.ToString(), x.v.SubmittedAt, x.v.ReviewedAt, x.v.RejectionReason, Version(x.v))).ToArray(), count, request.Page, PageSize);
    }
    public Task VerifyAsync(string actor, long id, VerifyLandlordRequest request, CancellationToken ct)
    {
        var reason = AdminRules.Reason(request);
        return WriteAsync(actor, "verification:" + id, async () =>
        {
            var verification = await db.LandlordVerificationRequests.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw CommunityRules.Missing();
            var profile = await db.LandlordProfiles.SingleAsync(x => x.Id == verification.LandlordProfileId, ct);
            if (profile.UserId == actor) throw new OperationException(403, "Another administrator must decide your verification.");
            CheckVersion(verification, request.Version);
            if (profile.VerificationStatus != verification.Status) throw CommunityRules.Conflict("The profile has a newer verification state. Reload the queue.");
            var next = AdminRules.Verification(verification.Status, request);
            if (next == VerificationStatus.Verified && !await ActiveLandlordAsync(profile.UserId, ct)) throw CommunityRules.Conflict("The landlord's account is inactive.");
            profile.VerificationStatus = next; verification.Status = next; verification.ReviewedAt = Now; verification.ReviewedByUserId = actor;
            verification.RejectionReason = next == VerificationStatus.Verified ? null : reason;
            AuditEvent(actor, "LandlordVerificationDecided", "LandlordVerificationRequest", id.ToString(), new { Next = next.ToString(), Reason = reason, request.IndependentlyChecked });
            Notify(profile.UserId, "Landlord verification " + next.ToString().ToLowerInvariant(), "Your verification status changed. Open the landlord verification page to review it.");
        }, ct);
    }
    public async Task<CommunityPage<AdminReportRow>> ReportsAsync(string actor, AdminListRequest request, CancellationToken ct)
    {
        await RequireAdminAsync(actor, ct); Page(request);
        var query = from r in db.ListingReports.AsNoTracking() join p in db.Properties on r.PropertyId equals p.Id select new { r, p.Title };
        if (!string.IsNullOrWhiteSpace(request.Status))
        { if (!Enum.TryParse<ReportStatus>(request.Status, out var status) || !Enum.IsDefined(status)) throw CommunityRules.Invalid("Choose a report status."); query = query.Where(x => x.r.Status == status); }
        if (!string.IsNullOrWhiteSpace(request.Search)) query = query.Where(x => x.Title.Contains(request.Search));
        var count = await query.CountAsync(ct);
        var rows = await query.OrderBy(x => x.r.CreatedAt).ThenBy(x => x.r.Id).Skip((request.Page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new(rows.Select(x => new AdminReportRow(x.r.Id, x.r.PropertyId, x.Title, x.r.Reason.ToString(), x.r.Description, x.r.Status.ToString(), x.r.CreatedAt, Version(x.r))).ToArray(), count, request.Page, PageSize);
    }
    public Task ResolveAsync(string actor, long id, ResolveReportRequest request, CancellationToken ct)
    {
        var reason = AdminRules.Reason(request);
        return WriteAsync(actor, "report:" + id, async () =>
        {
            var report = await db.ListingReports.SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw CommunityRules.Missing();
            var owner = await (from p in db.Properties join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id where p.Id == report.PropertyId select l.UserId).SingleAsync(ct);
            if (report.ReportedByUserId == actor || owner == actor) throw new OperationException(403, "Another administrator must decide a report involving your account or property.");
            CheckVersion(report, request.Version); var next = AdminRules.Report(report.Status, request.Decision);
            report.Status = next; report.ResolvedAt = next is ReportStatus.Resolved or ReportStatus.Dismissed ? Now : null;
            report.ResolvedByUserId = report.ResolvedAt.HasValue ? actor : null;
            AuditEvent(actor, "ListingReportModerated", "ListingReport", id.ToString(), new { Next = next.ToString(), Reason = reason });
            if (report.ReportedByUserId is { } reporter) Notify(reporter, "Listing report updated", "Your report status changed. Open your private community reports to review it.");
        }, ct);
    }
    public async Task<CommunityPage<AdminUserRow>> UsersAsync(string actor, AdminListRequest request, CancellationToken ct)
    {
        await RequireAdminAsync(actor, ct); Page(request);
        var query = from u in db.Users.AsNoTracking() join profile in db.UserProfiles on u.Id equals profile.UserId into profiles
                    from profile in profiles.DefaultIfEmpty()
                    select new { u, Name = profile == null ? "" : profile.FirstName + " " + profile.LastName, Admin = Administrators.Contains(u.Id) };
        if (!string.IsNullOrWhiteSpace(request.Search)) query = query.Where(x => x.u.Email!.Contains(request.Search) || x.Name.Contains(request.Search));
        var count = await query.CountAsync(ct);
        var rows = await query.OrderBy(x => x.u.Email).ThenBy(x => x.u.Id).Skip((request.Page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new(rows.Select(x => new AdminUserRow(x.u.Id, x.u.Email ?? "", x.Name, x.Admin,
            x.u.LockoutEnabled && x.u.LockoutEnd > Now, x.u.LockoutEnd, x.u.CreatedAt, x.u.ConcurrencyStamp ?? "")).ToArray(), count, request.Page, PageSize);
    }
    public Task ModerateUserAsync(string actor, string id, ModerateUserRequest request, CancellationToken ct)
    {
        var reason = AdminRules.Reason(request);
        return WriteAsync(actor, "user:" + id, async () =>
        {
            if (id == actor || await Administrators.ContainsAsync(id, ct)) throw new OperationException(403, "Administrator accounts and your own account cannot be moderated here.");
            var user = await users.FindByIdAsync(id) ?? throw CommunityRules.Missing();
            if (user.ConcurrencyStamp != request.Version) throw CommunityRules.Conflict("This account changed. Reload the user list.");
            var suspended = user.LockoutEnabled && user.LockoutEnd > Now;
            if (suspended == request.Suspend) throw CommunityRules.Conflict("The account already has that access status.");
            user.LockoutEnabled = true; user.LockoutEnd = request.Suspend ? Now.AddYears(100) : null; user.AccessFailedCount = 0;
            user.SecurityStamp = Guid.NewGuid().ToString("N");
            if (!(await users.UpdateAsync(user)).Succeeded) throw CommunityRules.Conflict("This account changed. Reload and try again.");
            if (request.Suspend)
            {
                var properties = from p in db.Properties join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
                                 where l.UserId == id && !p.IsDemonstration && (p.Status == ListingStatus.Published || p.Status == ListingStatus.PendingApproval) select p;
                foreach (var property in await properties.ToListAsync(ct)) Transition(actor, property, ListingStatus.Suspended, "Account suspended: " + reason);
            }
            AuditEvent(actor, request.Suspend ? "UserSuspended" : "UserRestored", "User", id, new { Reason = reason });
            Notify(id, "Account access updated", "An administrator changed your account access. Restoring an account does not automatically republish its suspended listings.");
        }, ct);
    }
    public async Task<CommunityPage<AdminAuditRow>> AuditAsync(string actor, AdminListRequest request, CancellationToken ct)
    {
        await RequireAdminAsync(actor, ct); Page(request);
        var query = db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(request.Search)) query = query.Where(x => x.Action.Contains(request.Search) || x.EntityType.Contains(request.Search) || x.EntityId == request.Search);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.Timestamp).ThenByDescending(x => x.Id).Skip((request.Page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new(rows.Select(x => new AdminAuditRow(x.Id, x.Timestamp, x.ActorUserId, x.Action, x.EntityType, x.EntityId, x.MetadataJson)).ToArray(), count, request.Page, PageSize);
    }
}
