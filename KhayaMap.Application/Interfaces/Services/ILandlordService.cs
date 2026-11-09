using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Interfaces.Services;

// The API supplies the actor from its validated principal; never bind it from request data.
public interface ILandlordService
{
    Task<LandlordDashboardResponse> GetMineAsync(string actor, int page, CancellationToken ct);
    Task<LandlordOptionsResponse> GetOptionsAsync(CancellationToken ct);
    Task<ManagedPropertyResponse?> GetAsync(string actor, long id, CancellationToken ct);
    Task<ListingMutationResponse> CreateAsync(string actor, PropertyInfoRequest request, CancellationToken ct);
    Task UpdateInfoAsync(string actor, long id, PropertyInfoRequest request, CancellationToken ct);
    Task UpdateLocationAsync(string actor, long id, PropertyLocationRequest request, CancellationToken ct);
    Task<long> SaveUnitAsync(string actor, long id, long? unitId, RentalUnitRequest request, CancellationToken ct);
    Task UpdatePricesAsync(string actor, long id, long unitId, UnitPricesRequest request, CancellationToken ct);
    Task UpdateAvailabilityAsync(string actor, long id, long unitId, UnitAvailabilityRequest request, CancellationToken ct);
    Task UpdateAmenitiesAsync(string actor, long id, ListingAmenitiesRequest request, CancellationToken ct);
    Task UploadImagesAsync(string actor, long id, long? unitId, string version, IReadOnlyList<ListingUpload> files, CancellationToken ct);
    Task ChangeImageAsync(string actor, long id, long? unitId, long imageId, ListingImageChangeRequest request, CancellationToken ct);
    Task DeleteImageAsync(string actor, long id, long? unitId, long imageId, string version, CancellationToken ct);
    Task<StoredPublicImage?> OpenImageAsync(string actor, long id, long? unitId, long imageId, bool thumbnail, CancellationToken ct);
    Task SubmitAsync(string actor, long id, string version, CancellationToken ct);
    Task WithdrawAsync(string actor, long id, string version, CancellationToken ct);
}

public sealed record ListingUpload(Stream Content, string FileName, string ContentType);
public sealed class ListingOperationException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
