using System.ComponentModel.DataAnnotations;
using System.Globalization;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace Accomodations.ViewModels;

public sealed class RequestViewingViewModel
{
    [BindNever, ValidateNever] public ViewingTargetResponse? Target { get; set; }
    [Required, DataType(DataType.DateTime)] public DateTime? StartLocal { get; set; }
    [Required, DataType(DataType.DateTime)] public DateTime? EndLocal { get; set; }
    [StringLength(2000)] public string? Message { get; set; }
}
public sealed record ViewingHistoryViewModel(ViewingListResponse History, bool IsLandlord, string? Status);
public sealed class ViewingDetailsViewModel
{
    public required ViewingResponse Viewing { get; init; }
    public DecideViewingRequest Action { get; init; } = new();
}
public static class ViewingDisplay
{
    public static string Time(DateTimeOffset value) => value.ToOffset(TimeSpan.FromHours(2)).ToString("ddd, d MMM yyyy · HH:mm", CultureInfo.GetCultureInfo("en-ZA"));
    public static bool CanCancel(ViewingResponse viewing, DateTimeOffset now) => viewing.Status == "Pending" || viewing.Status == "Confirmed" && viewing.ConfirmedStartTime > now;
}
