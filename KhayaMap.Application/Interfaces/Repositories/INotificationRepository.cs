using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Interfaces.Repositories;

public interface INotificationRepository
{
    Task<NotificationListResponse> ListAsync(string actor, int page, CancellationToken ct);
    Task MarkReadAsync(string actor, long id, string version, CancellationToken ct);
}
