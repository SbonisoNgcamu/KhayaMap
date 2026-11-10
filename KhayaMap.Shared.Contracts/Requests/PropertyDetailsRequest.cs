using System.ComponentModel.DataAnnotations;

namespace KhayaMap.Shared.Contracts.Requests;

public sealed class PropertyDetailsRequest
{
    [Range(1, 10000)] public int UnitPage { get; set; } = 1;
    [Range(1, 10000)] public int ReviewPage { get; set; } = 1;
    [Range(1, 10000)] public int QuestionPage { get; set; } = 1;
}
