using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Interfaces.Repositories;

public interface IPropertyDetailsRepository
{
    Task<PropertyDetailsResponse?> GetAsync(long propertyId, PropertyDetailsRequest request, CancellationToken cancellationToken);
    Task<string?> GetPublicImageKeyAsync(long propertyId, long imageId, long? unitId, CancellationToken cancellationToken);
}
