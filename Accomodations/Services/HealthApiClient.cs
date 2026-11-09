using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.Services;

public sealed class HealthApiClient(HttpClient httpClient) : IHealthApiClient
{
    public async Task<HealthResponse> GetHealthAsync(CancellationToken cancellationToken) =>
        await httpClient.GetFromJsonAsync<HealthResponse>("api/v1/health", cancellationToken)
        ?? throw new HttpRequestException("The API returned an empty health response.");
}
