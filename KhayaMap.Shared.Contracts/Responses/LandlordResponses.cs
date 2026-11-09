using KhayaMap.Shared.Contracts.Requests;

namespace KhayaMap.Shared.Contracts.Responses;

public sealed record LandlordListingCard(long Id, string Title, string Area, string Status, int UnitCount,
    int AvailableUnitCount, DateTimeOffset UpdatedAt);
public sealed record LandlordDashboardResponse(IReadOnlyList<LandlordListingCard> Items, int TotalCount, int Page, int PageSize);
public sealed record ManagedAreaOption(long Id, string Name);
public sealed record LandlordOptionsResponse(IReadOnlyList<ReferenceOptionDto> AccommodationTypes,
    IReadOnlyList<ReferenceOptionDto> Amenities, IReadOnlyList<ManagedAreaOption> Suburbs);
public sealed record ManagedImageResponse(long Id, long? UnitId, string AltText, bool IsCoverImage, int DisplayOrder);
public sealed record ManagedUnitResponse(long Id, string Status, RentalUnitRequest Details, IReadOnlyList<ManagedImageResponse> Images);
public sealed record ManagedPropertyResponse(long Id, string Status, PropertyInfoRequest Info,
    PropertyLocationRequest Location, decimal PublicLatitude, decimal PublicLongitude, long[] AmenityIds,
    IReadOnlyList<ManagedUnitResponse> Units, IReadOnlyList<ManagedImageResponse> Images,
    IReadOnlyList<string> SubmissionIssues);
public sealed record ListingMutationResponse(long PropertyId, long? UnitId = null);
