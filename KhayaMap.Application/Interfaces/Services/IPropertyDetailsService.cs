using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Interfaces.Services;

public interface IPropertyDetailsService
{
    Task<PropertyDetailsResponse?> GetAsync(long propertyId, PropertyDetailsRequest request, CancellationToken cancellationToken);
    Task<StoredPublicImage?> OpenImageAsync(long propertyId, long imageId, long? unitId, CancellationToken cancellationToken);
}
