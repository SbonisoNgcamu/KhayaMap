using KhayaMap.Domain.Enums;

namespace KhayaMap.Domain.Entities;

public sealed class LandlordProfile : MutableEntity
{
    public string UserId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? ContactPhone { get; set; }
    public string? Description { get; set; }
    public VerificationStatus VerificationStatus { get; set; } = VerificationStatus.Unverified;
}
