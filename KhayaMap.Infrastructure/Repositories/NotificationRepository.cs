using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Repositories;

public sealed class NotificationRepository(KhayaMapDbContext db) : INotificationRepository
{
    public async Task<NotificationListResponse> ListAsync(string actor, int page, CancellationToken ct)
    {
        var query = db.Notifications.AsNoTracking().Where(x => x.UserId == actor);
        var count = await query.CountAsync(ct); var unread = await query.CountAsync(x => !x.IsRead, ct);
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip((page - 1) * 24).Take(24).ToListAsync(ct);
        return new(rows.Select(x => new NotificationResponse(x.Id, x.Title, x.Message,
            x.RelatedEntityType == "ViewingRequest" && long.TryParse(x.RelatedEntityId, out var id) ? id : null,
            x.IsRead, x.CreatedAt, Convert.ToBase64String(x.RowVersion))).ToArray(), count, unread, page, 24);
    }
    public async Task MarkReadAsync(string actor, long id, string version, CancellationToken ct)
    {
        var row = await db.Notifications.SingleOrDefaultAsync(x => x.Id == id && x.UserId == actor, ct)
            ?? throw new OperationException(404, "This notification is unavailable.");
        if (row.IsRead) return;
        if (Convert.ToBase64String(row.RowVersion) != version) throw new OperationException(409, "This notification changed. Reload the page.");
        row.IsRead = true;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new OperationException(409, "This notification changed. Reload the page."); }
    }
}
