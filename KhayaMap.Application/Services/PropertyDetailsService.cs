using System.ComponentModel.DataAnnotations;
using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Services;

public sealed class PropertyDetailsService(IPropertyDetailsRepository repository, IFileStorageService storage) : IPropertyDetailsService
{
    public Task<PropertyDetailsResponse?> GetAsync(long propertyId, PropertyDetailsRequest request, CancellationToken cancellationToken)
    {
        Validator.ValidateObject(request, new ValidationContext(request), true);
        return propertyId <= 0 ? Task.FromResult<PropertyDetailsResponse?>(null)
            : repository.GetAsync(propertyId, request, cancellationToken);
    }

    public async Task<StoredPublicImage?> OpenImageAsync(long propertyId, long imageId, long? unitId, CancellationToken cancellationToken)
    {
        if (propertyId <= 0 || imageId <= 0 || unitId is <= 0) return null;
        // Publication/ownership is checked on every image request, even when a caller knows an old image ID.
        var key = await repository.GetPublicImageKeyAsync(propertyId, imageId, unitId, cancellationToken);
        return key is null ? null : await storage.OpenPublicImageAsync(key, cancellationToken);
    }
}
