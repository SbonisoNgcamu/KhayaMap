namespace KhayaMap.Domain.Entities;

public sealed class PropertyImage : ConcurrentEntity
{
    public long PropertyId { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public string AltText { get; set; } = string.Empty;
    public bool IsCoverImage { get; set; }
    public int DisplayOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class RentalUnitImage : ConcurrentEntity
{
    public long RentalUnitId { get; set; }
    public string StorageKey { get; set; } = string.Empty;
    public string AltText { get; set; } = string.Empty;
    public bool IsCoverImage { get; set; }
    public int DisplayOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
