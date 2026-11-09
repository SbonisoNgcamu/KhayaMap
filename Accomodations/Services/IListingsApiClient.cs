using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.Services;

public interface IListingsApiClient
{
    Task<ListingSearchResponse> SearchAsync(ListingSearchRequest request, CancellationToken cancellationToken);
    Task<DiscoveryFiltersResponse> GetFiltersAsync(CancellationToken cancellationToken);
}
