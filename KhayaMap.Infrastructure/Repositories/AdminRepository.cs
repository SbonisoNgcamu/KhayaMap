using System.Data;
using System.Globalization;
using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Application.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Repositories;

public sealed partial class AdminRepository(KhayaMapDbContext db, IAdminListingService editor,
    UserManager<ApplicationUser> users, TimeProvider clock) : IAdminRepository
{
    private const int PageSize = 12;
    private DateTimeOffset Now => clock.GetUtcNow();
    private IQueryable<string> Administrators => from link in db.UserRoles join role in db.Roles on link.RoleId equals role.Id
        where role.Name == "Administrator" select link.UserId;
    private async Task RequireAdminAsync(string actor, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == actor && Administrators.Contains(u.Id) &&
            (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= Now), ct)) throw new OperationException(403, "Administrator permission is required.");
    }
    private static void Page(AdminListRequest request) => CommunityRules.Validate(request);
    private static string Version(ConcurrentEntity entity) => Convert.ToBase64String(entity.RowVersion);
    private static void CheckVersion(ConcurrentEntity entity, string version)
    { if (Version(entity) != version) throw CommunityRules.Conflict("This record changed. Reload before deciding or saving."); }
    private void AuditEvent(string actor, string action, string kind, string id, object? details = null) => db.AuditLogs.Add(new AuditLog
    { ActorUserId = actor, Action = action, EntityType = kind, EntityId = id, MetadataJson = details is null ? null : System.Text.Json.JsonSerializer.Serialize(details) });
    private void Notify(string actor, string title, string message) => db.Notifications.Add(new Notification
    { UserId = actor, Type = NotificationType.Moderation, Title = title, Message = message });
    private async Task WriteAsync(string actor, string resource, Func<Task> operation, CancellationToken ct)
    {
        await RequireAdminAsync(actor, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        try
        {
            await LockAsync(resource, ct); await operation(); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); throw CommunityRules.Conflict("This record changed. Reload before continuing."); }
        catch (Exception error) when (error is Microsoft.Data.SqlClient.SqlException { Number: 1205 or 51009 } ||
            error is DbUpdateException { InnerException: Microsoft.Data.SqlClient.SqlException { Number: 1205 or 2601 or 2627 } })
        { db.ChangeTracker.Clear(); throw CommunityRules.Conflict("A concurrent change or duplicate name prevented this operation. Reload and try again."); }
        catch { db.ChangeTracker.Clear(); throw; }
    }
    private Task LockAsync(string resource, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync(
        $"DECLARE @result int; EXEC @result=sys.sp_getapplock @Resource={"KhayaMap:admin:" + resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000; IF @result < 0 THROW 51009, 'Administrative resource is busy.', 1;", ct);

    public async Task<AdminDashboardResponse> DashboardAsync(string actor, CancellationToken ct)
    {
        await RequireAdminAsync(actor, ct);
        return new(await db.Users.CountAsync(ct), await db.LandlordProfiles.CountAsync(ct),
            await db.Properties.CountAsync(x => !x.IsDemonstration && x.Status == ListingStatus.PendingApproval, ct),
            await db.Properties.CountAsync(x => !x.IsDemonstration && x.Status == ListingStatus.Published, ct),
            await db.ListingReports.CountAsync(x => x.Status == ReportStatus.Pending || x.Status == ReportStatus.Investigating, ct),
            await db.LandlordVerificationRequests.CountAsync(x => x.Status == VerificationStatus.Pending, ct),
            await db.Reviews.CountAsync(x => x.Status == ContentStatus.Pending, ct) + await db.ReviewResponses.CountAsync(x => x.Status == ContentStatus.Pending, ct) +
            await db.PropertyQuestions.CountAsync(x => x.Status == ContentStatus.Pending, ct) + await db.PropertyAnswers.CountAsync(x => x.Status == ContentStatus.Pending, ct),
            await db.ViewingRequests.CountAsync(x => x.Status == ViewingStatus.Pending && x.PreferredEndTime > Now, ct),
            await db.ViewingRequests.CountAsync(x => x.Status == ViewingStatus.Confirmed, ct), await db.ViewingRequests.CountAsync(x => x.Status == ViewingStatus.Completed, ct));
    }
    public async Task<CommunityPage<AdminPropertyRow>> PropertiesAsync(string actor, AdminListRequest request, CancellationToken ct)
    {
        await RequireAdminAsync(actor, ct); Page(request);
        var query = from p in db.Properties.AsNoTracking() join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id select new { p, l.DisplayName };
        if (!string.IsNullOrWhiteSpace(request.Status))
        { if (!Enum.TryParse<ListingStatus>(request.Status, out var status) || !Enum.IsDefined(status)) throw CommunityRules.Invalid("Choose a listing status."); query = query.Where(x => x.p.Status == status); }
        if (!string.IsNullOrWhiteSpace(request.Search)) query = query.Where(x => x.p.Title.Contains(request.Search) || x.DisplayName.Contains(request.Search));
        var count = await query.CountAsync(ct);
        var rows = await query.OrderBy(x => x.p.CreatedAt).ThenBy(x => x.p.Id).Skip((request.Page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new(rows.Select(x => new AdminPropertyRow(x.p.Id, x.p.Title, x.DisplayName, x.p.Status.ToString(), x.p.IsDemonstration, x.p.UpdatedAt)).ToArray(), count, request.Page, PageSize);
    }
    public async Task<AdminPropertyResponse?> PropertyAsync(string actor, long id, CancellationToken ct)
    {
        await RequireAdminAsync(actor, ct);
        var property = await editor.GetAsync(actor, id, ct);
        if (property is null) return null;
        var landlord = await (from p in db.Properties join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
                              join u in db.Users on l.UserId equals u.Id where p.Id == id select new { l.Id, l.DisplayName, u.Email }).SingleAsync(ct);
        var history = await db.ListingModerationHistory.AsNoTracking().Where(x => x.PropertyId == id)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(30).ToListAsync(ct);
        return new(property, landlord.Id, landlord.DisplayName, landlord.Email ?? "", history.Select(x => new AdminHistoryRow(x.CreatedAt, x.PreviousStatus.ToString(), x.NewStatus.ToString(), x.Reason)).ToArray());
    }
    public async Task<long> CreatePropertyAsync(string actor, AdminCreatePropertyRequest request, CancellationToken ct)
    {
        CommunityRules.Validate(request); long id = 0;
        await WriteAsync(actor, "create-property", async () =>
        {
            var landlord = await db.LandlordProfiles.SingleOrDefaultAsync(x => x.Id == request.LandlordProfileId, ct) ?? throw CommunityRules.Missing();
            if (!await ActiveLandlordAsync(landlord.UserId, ct)) throw CommunityRules.Conflict("Choose an active landlord account.");
            if (await db.Properties.CountAsync(x => x.LandlordProfileId == landlord.Id, ct) >= 200) throw CommunityRules.Conflict("The landlord has reached the 200-property limit.");
            var address = new Address(); db.Addresses.Add(address); await db.SaveChangesAsync(ct);
            var property = new Property { LandlordProfileId = landlord.Id, AddressId = address.Id, Title = request.Title.Trim(), Description = request.Description.Trim() };
            db.Properties.Add(property); await db.SaveChangesAsync(ct); id = property.Id;
            AuditEvent(actor, "AdminPropertyCreated", "Property", id.ToString(CultureInfo.InvariantCulture), new { LandlordProfileId = landlord.Id });
            Notify(landlord.UserId, "Property draft created", "An administrator created a draft property for your account. It is private until submitted and approved.");
        }, ct);
        return id;
    }
    private Task<bool> ActiveLandlordAsync(string id, CancellationToken ct) => db.Users.AnyAsync(u => u.Id == id &&
        (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= Now) &&
        (from link in db.UserRoles join role in db.Roles on link.RoleId equals role.Id where link.UserId == id && role.Name == "Landlord" select link.UserId).Any(), ct);
    public Task ModeratePropertyAsync(string actor, long id, ModerateListingRequest request, CancellationToken ct)
    {
        var reason = AdminRules.Reason(request);
        return WriteAsync(actor, "property:" + id, async () =>
        {
            var property = await db.Properties.SingleOrDefaultAsync(x => x.Id == id && !x.IsDemonstration, ct) ?? throw CommunityRules.Missing();
            var landlord = await db.LandlordProfiles.SingleAsync(x => x.Id == property.LandlordProfileId, ct);
            if (landlord.UserId == actor) throw new OperationException(403, "Another administrator must moderate your property.");
            CheckVersion(property, request.Version); var next = AdminRules.Listing(property.Status, request.Decision);
            if (next == ListingStatus.Published)
            {
                if (!await ActiveLandlordAsync(landlord.UserId, ct)) throw CommunityRules.Conflict("The landlord's account is inactive.");
                var details = (await editor.GetAsync(actor, id, ct))!;
                if (details.SubmissionIssues.Count > 0) throw CommunityRules.Conflict(string.Join(" ", details.SubmissionIssues));
                foreach (var unit in await db.RentalUnits.Where(x => x.PropertyId == id && x.Status == UnitStatus.Draft).ToListAsync(ct)) unit.Status = UnitStatus.Published;
            }
            Transition(actor, property, next, reason);
            AuditEvent(actor, "ListingModerated", "Property", id.ToString(CultureInfo.InvariantCulture), new { Next = next.ToString(), Reason = reason });
            Notify(landlord.UserId, "Listing " + next.ToString().ToLowerInvariant(), $"{property.Title}: {next}. {reason}");
        }, ct);
    }
    private void Transition(string actor, Property property, ListingStatus next, string reason)
    {
        db.ListingModerationHistory.Add(new ListingModerationHistory { PropertyId = property.Id, PreviousStatus = property.Status, NewStatus = next, ActionByUserId = actor, Reason = reason });
        property.Status = next; property.PublishedAt = next == ListingStatus.Published ? Now : null;
    }
}
