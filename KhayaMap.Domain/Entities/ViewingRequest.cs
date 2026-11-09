using KhayaMap.Domain.Enums;

namespace KhayaMap.Domain.Entities;

public sealed class ViewingRequest : MutableEntity
{
    public long RentalUnitId { get; set; }
    public string TenantUserId { get; set; } = string.Empty;
    public DateTimeOffset PreferredStartTime { get; set; }
    public DateTimeOffset PreferredEndTime { get; set; }
    public string? TenantMessage { get; set; }
    public ViewingStatus Status { get; set; } = ViewingStatus.Pending;
    public string? LandlordResponse { get; set; }
    public DateTimeOffset? ConfirmedStartTime { get; set; }
    public DateTimeOffset? ConfirmedEndTime { get; set; }
}
