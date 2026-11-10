using System.ComponentModel.DataAnnotations;

namespace KhayaMap.Shared.Contracts.Requests;

public sealed class CreateViewingRequest
{
    [Range(1, long.MaxValue)] public long RentalUnitId { get; set; }
    public DateTimeOffset PreferredStartTime { get; set; }
    public DateTimeOffset PreferredEndTime { get; set; }
    [StringLength(2000)] public string? Message { get; set; }
}

public class ViewingVersionRequest
{
    [Required, StringLength(24)] public string Version { get; set; } = "";
}

public enum ViewingDecision { Confirm = 1, Decline = 2, Cancel = 3, Complete = 4 }
public sealed class DecideViewingRequest : ViewingVersionRequest
{
    [EnumDataType(typeof(ViewingDecision))] public ViewingDecision Decision { get; set; }
    [StringLength(2000)] public string? Response { get; set; }
}

public sealed class ViewingListRequest
{
    [Range(1, 10000)] public int Page { get; set; } = 1;
    [RegularExpression("^(Pending|Confirmed|Declined|Cancelled|Completed|Expired)$")] public string? Status { get; set; }
}
