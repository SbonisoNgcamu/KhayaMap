using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Repositories;

public sealed record PublicListingVisibility(bool IncludeDemonstrations);

public sealed class ListingRepository(KhayaMapDbContext db, PublicListingVisibility visibility) : IListingRepository
{
    public const int MaximumMapMarkers = 200;

    private IQueryable<ListingSummaryDto> BuildQuery(ListingSearchRequest request)
    {
        var units = db.RentalUnits.AsNoTracking().Where(x => x.Status == UnitStatus.Published && x.IsAvailable);
        if (request.MinRent.HasValue) units = units.Where(x => x.MonthlyRent >= request.MinRent.Value);
        if (request.MaxRent.HasValue) units = units.Where(x => x.MonthlyRent <= request.MaxRent.Value);
        if (request.AccommodationTypeId.HasValue) units = units.Where(x => x.AccommodationTypeId == request.AccommodationTypeId);
        if (request.Bedrooms.HasValue) units = units.Where(x => x.Bedrooms >= request.Bedrooms);
        if (request.IsFurnished.HasValue) units = units.Where(x => x.IsFurnished == request.IsFurnished);

        var candidates =
            from unit in units
            join property in db.Properties.AsNoTracking() on unit.PropertyId equals property.Id
            join address in db.Addresses.AsNoTracking() on property.AddressId equals address.Id
            join landlord in db.LandlordProfiles.AsNoTracking() on property.LandlordProfileId equals landlord.Id
            join type in db.AccommodationTypes.AsNoTracking() on unit.AccommodationTypeId equals type.Id
            join suburb in db.Suburbs on address.SuburbId equals suburb.Id into suburbs
            from suburb in suburbs.DefaultIfEmpty()
            join municipality in db.Municipalities on suburb.MunicipalityId equals municipality.Id into municipalities
            from municipality in municipalities.DefaultIfEmpty()
            join province in db.Provinces on municipality.ProvinceId equals province.Id into provinces
            from province in provinces.DefaultIfEmpty()
            where property.Status == ListingStatus.Published && type.IsActive
                && (visibility.IncludeDemonstrations || !property.IsDemonstration)
                && (!request.VerifiedOnly || landlord.VerificationStatus == VerificationStatus.Verified)
                && (!request.ProvinceId.HasValue || province.Id == request.ProvinceId)
                && (request.Location == null || request.Location == "" ||
                    address.LocalityText.Contains(request.Location) || suburb.Name.Contains(request.Location) ||
                    municipality.Name.Contains(request.Location) || province.Name.Contains(request.Location))
                && (!request.South.HasValue || property.PublicLatitude >= request.South && property.PublicLatitude <= request.North
                    && property.PublicLongitude >= request.West && property.PublicLongitude <= request.East)
            select new { unit, property, address.LocalityText, landlord.VerificationStatus, TypeName = type.Name };

        // Group before pagination: one physical property, cheapest matching available unit.
        // Only deliberately public coordinates and locality text enter this projection.
        var grouped = candidates.GroupBy(x => new
        {
            x.property.Id, x.property.Title, x.LocalityText, x.property.PublicLatitude,
            x.property.PublicLongitude, x.property.IsDemonstration, x.property.PublishedAt, x.VerificationStatus
        }).Select(g => new ListingSummaryDto
        {
            PropertyId = g.Key.Id, Title = g.Key.Title, Area = g.Key.LocalityText,
            Latitude = g.Key.PublicLatitude, Longitude = g.Key.PublicLongitude,
            IsDemonstration = g.Key.IsDemonstration, IsVerified = g.Key.VerificationStatus == VerificationStatus.Verified,
            PublishedAt = g.Key.PublishedAt!.Value,
            MonthlyRent = g.Min(x => x.unit.MonthlyRent), MaximumRent = g.Max(x => x.unit.MonthlyRent),
            AvailableUnitCount = g.Count(),
            RentalUnitId = g.OrderBy(x => x.unit.MonthlyRent).ThenBy(x => x.unit.Id).Select(x => x.unit.Id).First(),
            AccommodationType = g.OrderBy(x => x.unit.MonthlyRent).ThenBy(x => x.unit.Id).Select(x => x.TypeName).First(),
            Bedrooms = g.OrderBy(x => x.unit.MonthlyRent).ThenBy(x => x.unit.Id).Select(x => x.unit.Bedrooms).First(),
            Bathrooms = g.OrderBy(x => x.unit.MonthlyRent).ThenBy(x => x.unit.Id).Select(x => x.unit.Bathrooms).First(),
            DepositAmount = g.OrderBy(x => x.unit.MonthlyRent).ThenBy(x => x.unit.Id).Select(x => x.unit.DepositAmount).First(),
            AdditionalMonthlyCharges = g.OrderBy(x => x.unit.MonthlyRent).ThenBy(x => x.unit.Id).Select(x => x.unit.AdditionalMonthlyCharges).First(),
            IsFurnished = g.OrderBy(x => x.unit.MonthlyRent).ThenBy(x => x.unit.Id).Select(x => x.unit.IsFurnished).First()
        });

        return grouped;
    }

    public async Task<ListingSearchResponse> SearchAsync(ListingSearchRequest request, CancellationToken cancellationToken)
    {
        var grouped = BuildQuery(request);
        var count = await grouped.CountAsync(cancellationToken);
        var ordered = request.Sort switch
        {
            ListingSort.RentDescending => grouped.OrderByDescending(x => x.MonthlyRent).ThenBy(x => x.PropertyId),
            ListingSort.Newest => grouped.OrderByDescending(x => x.PublishedAt).ThenBy(x => x.PropertyId),
            _ => grouped.OrderBy(x => x.MonthlyRent).ThenBy(x => x.PropertyId)
        };
        var items = await ordered.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToListAsync(cancellationToken);
        var map = await LoadMarkersAsync(grouped, cancellationToken);
        return new ListingSearchResponse(items, count, request.Page, request.PageSize,
            map.Markers, map.MapLimitReached);
    }

    public Task<MapSearchResponse> SearchMapAsync(ListingSearchRequest request, CancellationToken cancellationToken) =>
        LoadMarkersAsync(BuildQuery(request), cancellationToken);

    private static async Task<MapSearchResponse> LoadMarkersAsync(IQueryable<ListingSummaryDto> query, CancellationToken cancellationToken)
    {
        var markers = await query.OrderBy(x => x.PropertyId).Select(x => new MapListingDto(x.PropertyId,
            x.Latitude, x.Longitude, x.MonthlyRent, x.AvailableUnitCount, x.Title, x.Area, x.IsDemonstration))
            .Take(MaximumMapMarkers + 1).ToListAsync(cancellationToken);
        return new MapSearchResponse(markers.Take(MaximumMapMarkers).ToArray(), markers.Count > MaximumMapMarkers);
    }

    public async Task<DiscoveryFiltersResponse> GetFiltersAsync(CancellationToken cancellationToken)
    {
        var types = await db.AccommodationTypes.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Id)
            .Select(x => new ReferenceOptionDto(x.Id, x.Name)).ToListAsync(cancellationToken);
        var provinces = await db.Provinces.AsNoTracking().OrderBy(x => x.Name)
            .Select(x => new ReferenceOptionDto(x.Id, x.Name)).ToListAsync(cancellationToken);
        var areas = await (from p in db.Properties.AsNoTracking()
            join address in db.Addresses.AsNoTracking() on p.AddressId equals address.Id
            where p.Status == ListingStatus.Published && (visibility.IncludeDemonstrations || !p.IsDemonstration)
                && db.RentalUnits.Any(u => u.PropertyId == p.Id && u.Status == UnitStatus.Published && u.IsAvailable)
            group p by address.LocalityText into g
            orderby g.Key
            select new AreaOptionDto(g.Key, g.Average(x => x.PublicLatitude), g.Average(x => x.PublicLongitude)))
            .Take(100).ToListAsync(cancellationToken);
        return new DiscoveryFiltersResponse(types, provinces, areas);
    }
}
