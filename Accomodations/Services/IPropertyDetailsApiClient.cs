using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.Services;

public sealed record PublicImageDownload(byte[] Content, string ContentType);

public interface IPropertyDetailsApiClient
{
    Task<PropertyDetailsResponse?> GetAsync(long id, PropertyDetailsRequest request, CancellationToken cancellationToken);
    Task<PublicImageDownload?> GetImageAsync(long id, long imageId, long? unitId, CancellationToken cancellationToken);
}
