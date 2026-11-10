using System.ComponentModel.DataAnnotations;

namespace KhayaMap.Shared.Contracts.Requests;

public enum ListingAdminDecision { Approve = 1, Reject = 2, Suspend = 3, ReturnToDraft = 4 }
public enum VerificationAdminDecision { Approve = 1, Reject = 2, Revoke = 3 }
public enum ReportAdminDecision { Investigate = 1, Resolve = 2, Dismiss = 3 }
public enum AdminReferenceKind { AccommodationType = 1, Amenity = 2, Municipality = 3, Suburb = 4 }

public class AdminDecisionRequest
{
    [Required, StringLength(128)] public string Version { get; set; } = "";
    [Required, StringLength(1000, MinimumLength = 20)] public string Reason { get; set; } = "";
}
public sealed class ModerateListingRequest : AdminDecisionRequest
{
    [EnumDataType(typeof(ListingAdminDecision))] public ListingAdminDecision Decision { get; set; }
}
public sealed class VerifyLandlordRequest : AdminDecisionRequest
{
    [EnumDataType(typeof(VerificationAdminDecision))] public VerificationAdminDecision Decision { get; set; }
    public bool IndependentlyChecked { get; set; }
}
public sealed class ResolveReportRequest : AdminDecisionRequest
{
    [EnumDataType(typeof(ReportAdminDecision))] public ReportAdminDecision Decision { get; set; }
}
public sealed class ModerateUserRequest : AdminDecisionRequest
{
    public bool Suspend { get; set; }
}
public sealed class AdminListRequest
{
    [Range(1, 10000)] public int Page { get; set; } = 1;
    [StringLength(120)] public string? Search { get; set; }
    [StringLength(30)] public string? Status { get; set; }
}
public sealed class AdminCreatePropertyRequest
{
    [Range(1, long.MaxValue)] public long LandlordProfileId { get; set; }
    [Required, StringLength(200, MinimumLength = 5)] public string Title { get; set; } = "";
    [Required, StringLength(6000, MinimumLength = 20)] public string Description { get; set; } = "";
}
public sealed class AdminReferenceRequest
{
    [Required, StringLength(128)] public string Version { get; set; } = "new";
    [Required, StringLength(150, MinimumLength = 2)] public string Name { get; set; } = "";
    [StringLength(500)] public string Description { get; set; } = "";
    [Range(1, long.MaxValue)] public long? ParentId { get; set; }
    [StringLength(64), RegularExpression("^[a-z0-9-]*$")] public string IconName { get; set; } = "home";
    [Range(0, 5)] public int Category { get; set; }
    public bool IsActive { get; set; } = true;
}
