using System.ComponentModel.DataAnnotations;
using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Services;

public sealed class ListingService(IListingRepository repository) : IListingService
{
    public Task<ListingSearchResponse> SearchAsync(ListingSearchRequest request, CancellationToken cancellationToken)
    {
        Validator.ValidateObject(request, new ValidationContext(request), validateAllProperties: true);
        request.Location = request.Location?.Trim();
        return repository.SearchAsync(request, cancellationToken);
    }

    public Task<DiscoveryFiltersResponse> GetFiltersAsync(CancellationToken cancellationToken) =>
        repository.GetFiltersAsync(cancellationToken);

    public Task<MapSearchResponse> SearchMapAsync(ListingSearchRequest request, CancellationToken cancellationToken)
    {
        Validator.ValidateObject(request, new ValidationContext(request), validateAllProperties: true);
        request.Location = request.Location?.Trim();
        return repository.SearchMapAsync(request, cancellationToken);
    }
}
