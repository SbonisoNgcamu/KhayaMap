using KhayaMap.Domain.Enums;

namespace KhayaMap.Domain.Entities;

public sealed class ListingReport : MutableEntity
{
    public long PropertyId { get; set; }
    public string? ReportedByUserId { get; set; }
    public ReportReason Reason { get; set; }
    public string Description { get; set; } = string.Empty;
    public ReportStatus Status { get; set; } = ReportStatus.Pending;
    public DateTimeOffset? ResolvedAt { get; set; }
    public string? ResolvedByUserId { get; set; }
}

public sealed class LandlordVerificationRequest : ConcurrentEntity
{
    public long LandlordProfileId { get; set; }
    public VerificationStatus Status { get; set; } = VerificationStatus.Pending;
    public DateTimeOffset SubmittedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewedByUserId { get; set; }
    public string? RejectionReason { get; set; }
}

public sealed class ListingModerationHistory : Entity
{
    public long PropertyId { get; set; }
    public ListingStatus PreviousStatus { get; set; }
    public ListingStatus NewStatus { get; set; }
    public string ActionByUserId { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AuditLog : Entity
{
    public string? ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public string? MetadataJson { get; set; }
}
