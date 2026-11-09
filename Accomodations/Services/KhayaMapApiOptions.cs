using System.ComponentModel.DataAnnotations;

namespace Accomodations.Services;

public sealed class KhayaMapApiOptions
{
    public const string SectionName = "KhayaMapApi";

    [Required, Url]
    public string BaseUrl { get; set; } = string.Empty;
}
