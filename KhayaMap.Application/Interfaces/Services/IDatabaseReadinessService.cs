using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Interfaces.Services;

public interface IDatabaseReadinessService
{
    Task<DatabaseReadinessResponse> CheckAsync(CancellationToken cancellationToken);
}
