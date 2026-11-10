namespace KhayaMap.Shared.Contracts.Responses;

public sealed class PropertyDetailsResponse
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Area { get; set; } = string.Empty;
    public decimal Latitude { get; set; }
    public decimal Longitude { get; set; }
    public bool IsDemonstration { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
    public PublicLandlordDto Landlord { get; set; } = new("", null, false);
    public IReadOnlyList<AmenityDto> Amenities { get; set; } = [];
    public IReadOnlyList<ListingImageDto> Images { get; set; } = [];
    public IReadOnlyList<RentalUnitDetailsDto> Units { get; set; } = [];
    public int AvailableUnitCount { get; set; }
    public decimal? MinimumRent { get; set; }
    public int UnitPage { get; set; }
    public int UnitPageSize { get; set; }
    public int ReviewCount { get; set; }
    public double? AverageRating { get; set; }
    public IReadOnlyList<PublicReviewDto> Reviews { get; set; } = [];
    public int ReviewPage { get; set; }
    public int ReviewPageSize { get; set; }
}

public sealed record PublicLandlordDto(string DisplayName, string? Description, bool IsVerified);
public sealed record AmenityDto(long Id, string Name);
public sealed record ListingImageDto(long Id, long? RentalUnitId, string AltText, string Url);
public sealed record PublicReviewDto(long Id, string UnitName, int Rating, string Comment, DateTimeOffset CreatedAt, string? LandlordResponse = null);

public sealed class RentalUnitDetailsDto
{
    public long Id { get; set; }
    public string UnitName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string AccommodationType { get; set; } = string.Empty;
    public decimal MonthlyRent { get; set; }
    public decimal DepositAmount { get; set; }
    public decimal AdditionalMonthlyCharges { get; set; }
    public int Bedrooms { get; set; }
    public int Bathrooms { get; set; }
    public int MaximumOccupants { get; set; }
    public bool IsFurnished { get; set; }
    public DateTimeOffset? AvailableFrom { get; set; }
    public DateTimeOffset? LastAvailabilityConfirmedAt { get; set; }
    public IReadOnlyList<AmenityDto> Amenities { get; set; } = [];
    public IReadOnlyList<ListingImageDto> Images { get; set; } = [];
}
