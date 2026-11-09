using KhayaMap.Domain.Enums;

namespace KhayaMap.Domain.Entities;

public sealed class RentalUnit : MutableEntity
{
    public long PropertyId { get; set; }
    public long AccommodationTypeId { get; set; }
    public string UnitName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal MonthlyRent { get; set; }
    public decimal DepositAmount { get; set; }
    public decimal AdditionalMonthlyCharges { get; set; }
    public int Bedrooms { get; set; }
    public int Bathrooms { get; set; }
    public int MaximumOccupants { get; set; } = 1;
    public bool IsFurnished { get; set; }
    public bool IsAvailable { get; set; }
    public DateTimeOffset? AvailableFrom { get; set; }
    public DateTimeOffset? LastAvailabilityConfirmedAt { get; set; }
    public UnitStatus Status { get; set; } = UnitStatus.Draft;
}
