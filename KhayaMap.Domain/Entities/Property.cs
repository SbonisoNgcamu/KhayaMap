using KhayaMap.Domain.Enums;

namespace KhayaMap.Domain.Entities;

public sealed class Property : MutableEntity
{
    public long LandlordProfileId { get; set; }
    public long AddressId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public ListingStatus Status { get; set; } = ListingStatus.Draft;
    public LocationVisibility PublicLocationVisibility { get; set; } = LocationVisibility.Approximate;
    public decimal PublicLatitude { get; set; }
    public decimal PublicLongitude { get; set; }
    public bool IsDemonstration { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
}
