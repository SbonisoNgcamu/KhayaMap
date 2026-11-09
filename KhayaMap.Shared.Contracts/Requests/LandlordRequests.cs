using System.ComponentModel.DataAnnotations;

namespace KhayaMap.Shared.Contracts.Requests;

public class ListingVersionRequest
{
    [Required, StringLength(24)] public string Version { get; set; } = "";
}

public sealed class PropertyInfoRequest : ListingVersionRequest
{
    [Required, StringLength(200, MinimumLength = 5)] public string Title { get; set; } = "";
    [Required, StringLength(6000, MinimumLength = 20)] public string Description { get; set; } = "";
}

public sealed class PropertyLocationRequest : ListingVersionRequest
{
    [Range(1, long.MaxValue)] public long? SuburbId { get; set; }
    [Required, StringLength(200)] public string AddressLine1 { get; set; } = "";
    [StringLength(200)] public string? AddressLine2 { get; set; }
    [Required, StringLength(200)] public string LocalityText { get; set; } = "";
    [StringLength(10)] public string? PostalCode { get; set; }
    [Range(typeof(decimal), "-35", "-22")] public decimal Latitude { get; set; } = -29.83m;
    [Range(typeof(decimal), "16", "33")] public decimal Longitude { get; set; } = 30.98m;
}

public class UnitPricesRequest : ListingVersionRequest, IValidatableObject
{
    [Range(typeof(decimal), "0.01", "1000000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)] public decimal MonthlyRent { get; set; }
    [Range(typeof(decimal), "0", "10000000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)] public decimal DepositAmount { get; set; }
    [Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)] public decimal AdditionalMonthlyCharges { get; set; }
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var pair in new[] { (nameof(MonthlyRent), MonthlyRent), (nameof(DepositAmount), DepositAmount), (nameof(AdditionalMonthlyCharges), AdditionalMonthlyCharges) })
            if (decimal.Round(pair.Item2, 2) != pair.Item2) yield return new ValidationResult("Use no more than two decimal places.", [pair.Item1]);
    }
}

public sealed class RentalUnitRequest : UnitPricesRequest
{
    [Required, StringLength(150)] public string UnitName { get; set; } = "";
    [Required, StringLength(4000, MinimumLength = 10)] public string Description { get; set; } = "";
    [Range(1, long.MaxValue)] public long AccommodationTypeId { get; set; }
    [Range(0, 20)] public int Bedrooms { get; set; }
    [Range(0, 20)] public int Bathrooms { get; set; }
    [Range(1, 50)] public int MaximumOccupants { get; set; } = 1;
    public bool IsFurnished { get; set; }
    public bool IsAvailable { get; set; } = true;
    public DateOnly? AvailableFrom { get; set; }
    [MaxLength(50)] public long[] AmenityIds { get; set; } = [];
}

public sealed class UnitAvailabilityRequest : ListingVersionRequest
{
    public bool IsAvailable { get; set; }
    public DateOnly? AvailableFrom { get; set; }
}

public sealed class ListingAmenitiesRequest : ListingVersionRequest
{
    [MaxLength(50)] public long[] AmenityIds { get; set; } = [];
}

public sealed class ListingImageChangeRequest : ListingVersionRequest
{
    [Required, StringLength(250)] public string AltText { get; set; } = "";
    [Range(0, 19)] public int DisplayOrder { get; set; }
    public bool IsCoverImage { get; set; }
}
