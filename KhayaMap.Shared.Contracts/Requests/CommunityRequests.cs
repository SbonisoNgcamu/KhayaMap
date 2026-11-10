using System.ComponentModel.DataAnnotations;

namespace KhayaMap.Shared.Contracts.Requests;

public sealed class CommunityPageRequest
{
    [Range(1, 10000)] public int Page { get; set; } = 1;
}

public sealed class CreateReviewRequest
{
    [Range(1, long.MaxValue)] public long ViewingRequestId { get; set; }
    [Range(1, 5)] public int Rating { get; set; }
    [Required, StringLength(3000, MinimumLength = 10)] public string Comment { get; set; } = "";
}

public sealed class CreateQuestionRequest
{
    [Required, StringLength(1500, MinimumLength = 10)] public string Text { get; set; } = "";
}

public sealed class CreateReplyRequest
{
    [Required, StringLength(2000, MinimumLength = 10)] public string Text { get; set; } = "";
}

public enum ListingReportReason
{
    [Display(Name = "Possibly fake listing")] FakeListing = 0,
    [Display(Name = "Incorrect price")] IncorrectPrice = 1,
    [Display(Name = "Misleading images")] MisleadingImages = 2,
    [Display(Name = "Suspicious payment request")] SuspiciousPaymentRequest = 3,
    [Display(Name = "Incorrect location")] IncorrectLocation = 4,
    [Display(Name = "Unavailable accommodation")] UnavailableAccommodation = 5,
    [Display(Name = "Inappropriate content")] InappropriateContent = 6,
    Other = 7
}

public sealed class CreateReportRequest
{
    [EnumDataType(typeof(ListingReportReason))] public ListingReportReason Reason { get; set; } = (ListingReportReason)(-1);
    [Required, StringLength(3000, MinimumLength = 10)] public string Description { get; set; } = "";
}

public enum CommunityContentKind { Review = 1, ReviewResponse = 2, Question = 3, Answer = 4 }
public enum CommunityModerationDecision { Approve = 1, Reject = 2, Hide = 3 }

public sealed class CommunityModerationRequest
{
    [Required, StringLength(24)] public string Version { get; set; } = "";
    [EnumDataType(typeof(CommunityModerationDecision))] public CommunityModerationDecision Decision { get; set; }
    [Required, StringLength(1000, MinimumLength = 10)] public string Reason { get; set; } = "";
}

public sealed class CommunityModerationListRequest
{
    [Range(1, 10000)] public int Page { get; set; } = 1;
    [EnumDataType(typeof(CommunityContentKind))] public CommunityContentKind Kind { get; set; } = CommunityContentKind.Review;
    [Required, RegularExpression("^(Pending|Approved|Rejected|Hidden)$")] public string Status { get; set; } = "Pending";
}
