namespace KhayaMap.Shared.Contracts.Responses;

public sealed class ListingSummaryDto
{
    public long PropertyId { get; set; }
    public long RentalUnitId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Area { get; set; } = string.Empty;
    public decimal Latitude { get; set; }
    public decimal Longitude { get; set; }
    public decimal MonthlyRent { get; set; }
    public decimal MaximumRent { get; set; }
    public int AvailableUnitCount { get; set; }
    public string AccommodationType { get; set; } = string.Empty;
    public int Bedrooms { get; set; }
    public int Bathrooms { get; set; }
    public decimal DepositAmount { get; set; }
    public decimal AdditionalMonthlyCharges { get; set; }
    public bool IsFurnished { get; set; }
    public bool IsVerified { get; set; }
    public bool IsDemonstration { get; set; }
    public int ReviewCount { get; set; }
    public double? AverageRating { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
}

public sealed record MapListingDto(long PropertyId, decimal Latitude, decimal Longitude,
    decimal MonthlyRent, int AvailableUnitCount, string Title, string Area, bool IsDemonstration);

public sealed record MapSearchResponse(IReadOnlyList<MapListingDto> Markers, bool MapLimitReached);

public sealed record ListingSearchResponse(IReadOnlyList<ListingSummaryDto> Items, int TotalCount,
    int Page, int PageSize, IReadOnlyList<MapListingDto> Markers, bool MapLimitReached);

public sealed record ReferenceOptionDto(long Id, string Name);
public sealed record AreaOptionDto(string Name, decimal Latitude, decimal Longitude);
public sealed record DiscoveryFiltersResponse(IReadOnlyList<ReferenceOptionDto> AccommodationTypes,
    IReadOnlyList<ReferenceOptionDto> Provinces, IReadOnlyList<AreaOptionDto> Areas);
