namespace KhayaMap.Domain.Entities;

public abstract class Entity
{
    public long Id { get; set; }
}

public abstract class ConcurrentEntity : Entity
{
    public byte[] RowVersion { get; set; } = [];
}

public abstract class MutableEntity : ConcurrentEntity
{
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
