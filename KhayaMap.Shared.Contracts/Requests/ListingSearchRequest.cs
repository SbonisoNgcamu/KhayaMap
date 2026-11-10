using System.ComponentModel.DataAnnotations;

namespace KhayaMap.Shared.Contracts.Requests;

public enum ListingSort { RentAscending = 0, RentDescending = 1, Newest = 2 }

public sealed class ListingSearchRequest : IValidatableObject
{
    [StringLength(120)] public string? Location { get; set; }
    [Range(typeof(decimal), "0", "1000000")] public decimal? MinRent { get; set; }
    [Range(typeof(decimal), "0", "1000000")] public decimal? MaxRent { get; set; }
    [Range(1, long.MaxValue)] public long? AccommodationTypeId { get; set; }
    [Range(1, long.MaxValue)] public long? ProvinceId { get; set; }
    [Range(0, 20)] public int? Bedrooms { get; set; }
    public bool? IsFurnished { get; set; }
    public bool VerifiedOnly { get; set; }
    [Range(1, 5)] public int? MinimumRating { get; set; }
    [EnumDataType(typeof(ListingSort))] public ListingSort Sort { get; set; }
    [Range(1, 10000)] public int Page { get; set; } = 1;
    [Range(1, 24)] public int PageSize { get; set; } = 12;
    [Range(typeof(decimal), "-90", "90")] public decimal? South { get; set; }
    [Range(typeof(decimal), "-90", "90")] public decimal? North { get; set; }
    [Range(typeof(decimal), "-180", "180")] public decimal? West { get; set; }
    [Range(typeof(decimal), "-180", "180")] public decimal? East { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MinRent > MaxRent)
            yield return new ValidationResult("Minimum rent must not exceed maximum rent.", [nameof(MinRent), nameof(MaxRent)]);
        var boundsCount = new[] { South, North, West, East }.Count(x => x.HasValue);
        if (boundsCount is > 0 and < 4)
            yield return new ValidationResult("Supply all four map bounds.", [nameof(South), nameof(North), nameof(West), nameof(East)]);
        if (South >= North || West >= East)
            yield return new ValidationResult("Map bounds must have south below north and west below east.", [nameof(South), nameof(West)]);
    }
}
