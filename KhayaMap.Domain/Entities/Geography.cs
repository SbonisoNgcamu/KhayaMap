using KhayaMap.Domain.Enums;

namespace KhayaMap.Domain.Entities;

public sealed class Province : Entity
{
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
}

public sealed class Municipality : Entity
{
    public long ProvinceId { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class Suburb : Entity
{
    public long MunicipalityId { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class Address : ConcurrentEntity
{
    public long? SuburbId { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string LocalityText { get; set; } = string.Empty;
    public string? PostalCode { get; set; }
    public decimal Latitude { get; set; }
    public decimal Longitude { get; set; }
    public LocationAccuracy LocationAccuracy { get; set; } = LocationAccuracy.Approximate;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
