using KhayaMap.Domain.Enums;

namespace KhayaMap.Domain.Entities;

public sealed class AccommodationType : Entity
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public sealed class Amenity : Entity
{
    public string Name { get; set; } = string.Empty;
    public string IconName { get; set; } = string.Empty;
    public AmenityCategory Category { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class PropertyAmenity
{
    public long PropertyId { get; set; }
    public long AmenityId { get; set; }
}

public sealed class RentalUnitAmenity
{
    public long RentalUnitId { get; set; }
    public long AmenityId { get; set; }
}
