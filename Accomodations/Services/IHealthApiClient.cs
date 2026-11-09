using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.Services;

public interface IHealthApiClient
{
    Task<HealthResponse> GetHealthAsync(CancellationToken cancellationToken);
}
