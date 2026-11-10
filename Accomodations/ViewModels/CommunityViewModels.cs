using System.ComponentModel.DataAnnotations;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace Accomodations.ViewModels;

public sealed class QuestionFormViewModel
{
    [BindNever, ValidateNever] public CommunityTargetResponse? Target { get; set; }
    [Required, StringLength(1500, MinimumLength = 10)] public string Text { get; set; } = "";
}
public sealed class ReportFormViewModel
{
    [BindNever, ValidateNever] public CommunityTargetResponse? Target { get; set; }
    [EnumDataType(typeof(ListingReportReason))] public ListingReportReason Reason { get; set; } = (ListingReportReason)(-1);
    [Required, StringLength(3000, MinimumLength = 10)] public string Description { get; set; } = "";
}
public sealed class ReviewFormViewModel
{
    [BindNever, ValidateNever] public EligibleReviewResponse? Viewing { get; set; }
    [Range(1, 5)] public int Rating { get; set; }
    [Required, StringLength(3000, MinimumLength = 10)] public string Comment { get; set; } = "";
}
public sealed record CommunityListViewModel<T>(CommunityPage<T> Results, string Kind);
public sealed record CommunityModerationViewModel(CommunityPage<CommunityModerationResponse> Results, CommunityModerationListRequest Filter);
