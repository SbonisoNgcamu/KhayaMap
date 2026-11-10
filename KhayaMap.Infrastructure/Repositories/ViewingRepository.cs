using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Application.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Repositories;

public sealed class ViewingRepository(KhayaMapDbContext db) : IViewingRepository
{
    private const int PageSize = 12;
    private IQueryable<ParticipantViewing> Query(string actor, bool landlord) =>
        from v in db.ViewingRequests.AsNoTracking()
        join u in db.RentalUnits on v.RentalUnitId equals u.Id
        join p in db.Properties on u.PropertyId equals p.Id
        join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
        join profile in db.UserProfiles on v.TenantUserId equals profile.UserId into profiles
        from profile in profiles.DefaultIfEmpty()
        where landlord ? l.UserId == actor : v.TenantUserId == actor
        select new ParticipantViewing { Viewing = v, PropertyId = p.Id, PropertyTitle = p.Title, UnitName = u.UnitName,
            OtherPartyName = landlord ? (profile == null ? "Tenant" : profile.FirstName + " " + profile.LastName) : l.DisplayName, LandlordUserId = l.UserId };

    public Task<ViewingTargetResponse?> GetTargetAsync(string tenant, long unitId, CancellationToken ct) =>
        (from u in db.RentalUnits.AsNoTracking()
         join p in db.Properties on u.PropertyId equals p.Id
         join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
         join a in db.Addresses on p.AddressId equals a.Id
         join type in db.AccommodationTypes on u.AccommodationTypeId equals type.Id
         where u.Id == unitId && u.Status == UnitStatus.Published && u.IsAvailable && type.IsActive &&
             p.Status == ListingStatus.Published && !p.IsDemonstration && l.UserId != tenant
         select new ViewingTargetResponse(u.Id, p.Id, p.Title, u.UnitName, a.LocalityText, l.DisplayName)).SingleOrDefaultAsync(ct);

    public async Task<long> CreateAsync(string tenant, CreateViewingRequest request, DateTimeOffset now, CancellationToken ct)
    {
        long id = 0;
        await TransactionAsync([TenantLock(tenant)], async () =>
        {
            var target = await GetTargetAsync(tenant, request.RentalUnitId, ct) ?? throw Missing();
            var active = ActiveTenant(tenant, now);
            if (await active.AnyAsync(x => x.RentalUnitId == request.RentalUnitId, ct))
                throw ViewingRules.Conflict("You already have an active request for this unit. Open your viewings to manage it.");
            if (await active.AnyAsync(x => (x.Status == ViewingStatus.Confirmed ? x.ConfirmedStartTime : x.PreferredStartTime) < request.PreferredEndTime &&
                (x.Status == ViewingStatus.Confirmed ? x.ConfirmedEndTime : x.PreferredEndTime) > request.PreferredStartTime, ct))
                throw ViewingRules.Conflict("This time overlaps one of your active viewing requests.");
            if (await active.CountAsync(ct) >= 20) throw ViewingRules.Conflict("You have reached the limit of 20 active viewing requests.");
            var viewing = new ViewingRequest { RentalUnitId = request.RentalUnitId, TenantUserId = tenant,
                PreferredStartTime = request.PreferredStartTime.ToUniversalTime(), PreferredEndTime = request.PreferredEndTime.ToUniversalTime(), TenantMessage = Clean(request.Message) };
            db.ViewingRequests.Add(viewing); await db.SaveChangesAsync(ct); id = viewing.Id;
            var landlord = await (from p in db.Properties join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
                                  where p.Id == target.PropertyId select l.UserId).SingleAsync(ct);
            Notify(landlord, id, "New viewing request", "A tenant has requested a viewing. Open the request to review the proposed time.");
            Audit(tenant, id, "ViewingRequested", null, ViewingStatus.Pending);
        }, ct);
        return id;
    }

    public async Task<ViewingListResponse> ListAsync(string actor, bool landlord, ViewingListRequest request, DateTimeOffset now, CancellationToken ct)
    {
        var query = Query(actor, landlord);
        if (!string.IsNullOrEmpty(request.Status))
        {
            var status = Enum.Parse<ViewingStatus>(request.Status);
            query = status == ViewingStatus.Expired ? query.Where(x => x.Viewing.Status == ViewingStatus.Expired || x.Viewing.Status == ViewingStatus.Pending && x.Viewing.PreferredEndTime <= now)
                : status == ViewingStatus.Pending ? query.Where(x => x.Viewing.Status == ViewingStatus.Pending && x.Viewing.PreferredEndTime > now)
                : query.Where(x => x.Viewing.Status == status);
        }
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.Viewing.CreatedAt).ThenByDescending(x => x.Viewing.Id)
            .Skip((request.Page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new(rows.Select(x => Map(x, now, landlord)).ToArray(), count, request.Page, PageSize);
    }

    public async Task<ViewingResponse?> GetAsync(string actor, bool landlord, long id, DateTimeOffset now, CancellationToken ct)
        => await Query(actor, landlord).SingleOrDefaultAsync(x => x.Viewing.Id == id, ct) is { } row ? Map(row, now, landlord) : null;

    public async Task DecideAsync(string actor, bool landlord, long id, DecideViewingRequest request, DateTimeOffset now, CancellationToken ct)
    {
        var initial = await Query(actor, landlord).SingleOrDefaultAsync(x => x.Viewing.Id == id, ct) ?? throw Missing();
        await TransactionAsync([TenantLock(initial.Viewing.TenantUserId), LandlordLock(initial.LandlordUserId)], async () =>
        {
            var row = await Query(actor, landlord).SingleOrDefaultAsync(x => x.Viewing.Id == id, ct) ?? throw Missing();
            var viewing = await db.ViewingRequests.SingleAsync(x => x.Id == id, ct);
            if (Convert.ToBase64String(viewing.RowVersion) != request.Version) throw ViewingRules.Conflict("This request changed. Reload it before making another decision.");
            var status = ViewingRules.ValidateDecision(viewing, landlord, request.Decision, now);
            var previous = viewing.Status;
            if (status == ViewingStatus.Confirmed)
            {
                _ = await GetTargetAsync(viewing.TenantUserId, viewing.RentalUnitId, ct) ?? throw ViewingRules.Conflict("The listing or unit is no longer available for confirmation.");
                var start = viewing.PreferredStartTime; var end = viewing.PreferredEndTime;
                var tenantConflict = db.ViewingRequests.Where(v => v.Id != id && v.TenantUserId == viewing.TenantUserId &&
                    v.Status == ViewingStatus.Confirmed && v.ConfirmedStartTime < end && v.ConfirmedEndTime > start);
                var landlordConflict = from v in db.ViewingRequests join u in db.RentalUnits on v.RentalUnitId equals u.Id
                                join p in db.Properties on u.PropertyId equals p.Id join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
                                where v.Id != id && v.Status == ViewingStatus.Confirmed && v.ConfirmedStartTime < end && v.ConfirmedEndTime > start &&
                                    l.UserId == row.LandlordUserId
                                select v.Id;
                if (await tenantConflict.AnyAsync(ct) || await landlordConflict.AnyAsync(ct)) throw ViewingRules.Conflict("This time overlaps an already confirmed viewing for the landlord or tenant.");
                viewing.ConfirmedStartTime = start; viewing.ConfirmedEndTime = end;
            }
            viewing.Status = status;
            if (landlord) viewing.LandlordResponse = Clean(request.Response);
            Notify(landlord ? viewing.TenantUserId : row.LandlordUserId, id, "Viewing " + status.ToString().ToLowerInvariant(),
                "A viewing request has changed. Open it to see the current status and arrangements.");
            Audit(actor, id, "Viewing" + status, previous, status);
        }, ct);
    }

    private IQueryable<ViewingRequest> ActiveTenant(string tenant, DateTimeOffset now) => db.ViewingRequests.Where(x => x.TenantUserId == tenant &&
        (x.Status == ViewingStatus.Pending && x.PreferredEndTime > now || x.Status == ViewingStatus.Confirmed && x.ConfirmedEndTime > now));

    private async Task TransactionAsync(IEnumerable<string> resources, Func<Task> operation, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        try
        {
            foreach (var resource in resources.Distinct().Order(StringComparer.Ordinal))
                await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @result int; EXEC @result=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000; IF @result < 0 THROW 51007, 'Viewing schedule is busy.', 1;", ct);
            await operation(); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); throw ViewingRules.Conflict("This request changed. Reload and try again."); }
        catch (Exception exception) when (exception is Microsoft.Data.SqlClient.SqlException { Number: 1205 or 51007 } ||
            exception is DbUpdateException { InnerException: Microsoft.Data.SqlClient.SqlException { Number: 1205 or 51007 } })
        { db.ChangeTracker.Clear(); throw ViewingRules.Conflict("The viewing schedule is busy. Reload and try again."); }
        catch { db.ChangeTracker.Clear(); throw; }
    }
    private static string TenantLock(string id) => LockName("tenant", id);
    private static string LandlordLock(string id) => LockName("landlord", id);
    private static string LockName(string kind, string id) => "KhayaMap:viewing:" + kind + ":" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)));
    private void Notify(string user, long viewing, string title, string message) => db.Notifications.Add(new() { UserId = user, Type = NotificationType.Viewing,
        Title = title, Message = message, RelatedEntityType = "ViewingRequest", RelatedEntityId = viewing.ToString(CultureInfo.InvariantCulture) });
    private void Audit(string actor, long id, string action, ViewingStatus? previous, ViewingStatus next) => db.AuditLogs.Add(new() { ActorUserId = actor,
        EntityType = "ViewingRequest", EntityId = id.ToString(CultureInfo.InvariantCulture), Action = action,
        MetadataJson = System.Text.Json.JsonSerializer.Serialize(new { Previous = previous?.ToString(), Next = next.ToString() }) });
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static KhayaMap.Application.Exceptions.OperationException Missing() => new(404, "This viewing resource is unavailable.");
    private static ViewingResponse Map(ParticipantViewing row, DateTimeOffset now, bool landlord)
    {
        var v = row.Viewing;
        return new(v.Id, row.PropertyId, v.RentalUnitId, row.PropertyTitle, row.UnitName, row.OtherPartyName, ViewingRules.EffectiveStatus(v, now).ToString(),
            v.PreferredStartTime, v.PreferredEndTime, v.ConfirmedStartTime, v.ConfirmedEndTime, v.TenantMessage, v.LandlordResponse, v.CreatedAt, Convert.ToBase64String(v.RowVersion), landlord);
    }
    private sealed class ParticipantViewing
    {
        public ViewingRequest Viewing { get; init; } = null!;
        public long PropertyId { get; init; }
        public string PropertyTitle { get; init; } = "";
        public string UnitName { get; init; } = "";
        public string OtherPartyName { get; init; } = "";
        public string LandlordUserId { get; init; } = "";
    }
}
