using System.ComponentModel.DataAnnotations;
using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.ViewModels;

public sealed class MapOptions
{
    [Required] public string TileUrl { get; set; } = "https://tile.openstreetmap.org/{z}/{x}/{y}.png";
    [Required] public string AttributionText { get; set; } = "OpenStreetMap contributors";
    [Url] public string AttributionUrl { get; set; } = "https://www.openstreetmap.org/copyright";
    [Range(-90, 90)] public double Latitude { get; set; } = -29.83;
    [Range(-180, 180)] public double Longitude { get; set; } = 30.98;
    [Range(4, 18)] public int Zoom { get; set; } = 11;
    [Range(4, 19)] public int MaxZoom { get; set; } = 18;
}

public sealed record HomeDiscoveryViewModel(DiscoveryFiltersResponse Filters,
    IReadOnlyList<ListingSummaryDto> Listings, string? Error);

public sealed record ExploreViewModel(DiscoveryFiltersResponse Filters, MapOptions Map, string? Error);
