using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Services;

public sealed class DatabaseReadinessService(IDatabaseReadinessRepository repository) : IDatabaseReadinessService
{
    public async Task<DatabaseReadinessResponse> CheckAsync(CancellationToken cancellationToken)
    {
        var ready = await repository.IsReadyAsync(cancellationToken);
        return new DatabaseReadinessResponse(ready, ready ? "Ready" : "NotReady", DateTimeOffset.UtcNow);
    }
}
