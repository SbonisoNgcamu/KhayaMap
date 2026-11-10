using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Services;

public sealed class NotificationService(INotificationRepository repository) : INotificationService
{
    public Task<NotificationListResponse> ListAsync(string actor, int page, CancellationToken ct)
        => page is < 1 or > 10000 ? throw new OperationException(400, "Choose a valid notification page.") : repository.ListAsync(actor, page, ct);
    public Task MarkReadAsync(string actor, long id, string version, CancellationToken ct)
        => string.IsNullOrWhiteSpace(version) || version.Length > 24 ? throw new OperationException(400, "Supply the notification version.") : repository.MarkReadAsync(actor, id, version, ct);
}
