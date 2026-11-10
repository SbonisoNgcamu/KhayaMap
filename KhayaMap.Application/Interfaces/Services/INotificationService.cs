using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Interfaces.Services;

public interface INotificationService
{
    Task<NotificationListResponse> ListAsync(string actor, int page, CancellationToken ct);
    Task MarkReadAsync(string actor, long id, string version, CancellationToken ct);
}
