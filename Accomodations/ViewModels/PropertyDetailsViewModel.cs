using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.ViewModels;

public sealed record GalleryImageViewModel(long Id, long? UnitId, string AltText, string Url);
public sealed record PropertyDetailsViewModel(PropertyDetailsResponse Property, MapOptions Map,
    IReadOnlyList<GalleryImageViewModel> Gallery, CommunityPage<PublicQuestionResponse>? Questions = null);
public sealed record PropertyUnavailableViewModel(string Title, string Message);

public static class PropertyDisplay
{
    private static readonly TimeZoneInfo SouthAfrica = TimeZoneInfo.FindSystemTimeZoneById("South Africa Standard Time");
    public static string Rand(decimal value) => "R" + value.ToString(value == decimal.Truncate(value) ? "N0" : "N2",
        System.Globalization.CultureInfo.InvariantCulture).Replace(",", " ");
    public static string Date(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, SouthAfrica)
        .ToString("d MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-ZA"));
}
