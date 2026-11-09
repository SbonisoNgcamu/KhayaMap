using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.ViewModels;

public sealed class PropertyWizardViewModel
{
    public required ManagedPropertyResponse Property { get; init; }
    public required LandlordOptionsResponse Options { get; init; }
    public int Step { get; init; } = 1;
    public PropertyInfoRequest Info => Property.Info;
    public PropertyLocationRequest Location => Property.Location;
    public ListingAmenitiesRequest Amenities => new() { Version = Info.Version, AmenityIds = Property.AmenityIds };
}
public sealed class UnitEditorViewModel
{
    public long PropertyId { get; set; }
    public long? UnitId { get; set; }
    public int ReturnStep { get; set; } = 3;
    public RentalUnitRequest Input { get; set; } = new();
    public required LandlordOptionsResponse Options { get; init; }
}
