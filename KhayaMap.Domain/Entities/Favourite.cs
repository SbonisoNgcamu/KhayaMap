namespace KhayaMap.Domain.Entities;

public sealed class Favourite : Entity
{
    public string UserId { get; set; } = string.Empty;
    public long RentalUnitId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
