using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Interfaces.Services;

public interface IListingService
{
    Task<ListingSearchResponse> SearchAsync(ListingSearchRequest request, CancellationToken cancellationToken);
    Task<MapSearchResponse> SearchMapAsync(ListingSearchRequest request, CancellationToken cancellationToken);
    Task<DiscoveryFiltersResponse> GetFiltersAsync(CancellationToken cancellationToken);
}
