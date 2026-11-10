using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Domain.Entities;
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

    private sealed class Candidate
    {
        public RentalUnit Unit { get; init; } = null!;
        public Property Property { get; init; } = null!;
        public string LocalityText { get; init; } = string.Empty;
        public VerificationStatus VerificationStatus { get; init; }
    }

    private IQueryable<Candidate> BuildCandidates(ListingSearchRequest request)
    {
        var units = db.RentalUnits.AsNoTracking().Where(x => x.Status == UnitStatus.Published && x.IsAvailable);
        if (request.MinRent.HasValue) units = units.Where(x => x.MonthlyRent >= request.MinRent.Value);
        if (request.MaxRent.HasValue) units = units.Where(x => x.MonthlyRent <= request.MaxRent.Value);
        if (request.AccommodationTypeId.HasValue) units = units.Where(x => x.AccommodationTypeId == request.AccommodationTypeId);
        if (request.Bedrooms.HasValue) units = units.Where(x => x.Bedrooms >= request.Bedrooms);
        if (request.IsFurnished.HasValue) units = units.Where(x => x.IsFurnished == request.IsFurnished);
        if (request.MinimumRating.HasValue)
        {
            var ratedProperties = PublicReviewQueries.ForPublishedUnits(db).GroupBy(x => x.PropertyId)
                .Where(g => g.Average(x => (double)x.Rating) >= request.MinimumRating.Value).Select(g => g.Key);
            units = units.Where(x => ratedProperties.Contains(x.PropertyId));
        }

        return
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
            select new Candidate { Unit = unit, Property = property, LocalityText = address.LocalityText,
                VerificationStatus = landlord.VerificationStatus };
    }

    private IQueryable<ListingSummaryDto> BuildQuery(IQueryable<Candidate> candidates)
    {
        // Group before pagination: one physical property, cheapest matching available unit.
        // Only deliberately public coordinates and locality text enter this projection.
        var aggregates = candidates.GroupBy(x => new { x.Property.Id, x.Property.Title, x.LocalityText,
            x.Property.PublicLatitude, x.Property.PublicLongitude, x.Property.IsDemonstration,
            x.Property.PublishedAt, x.VerificationStatus }).Select(g => new
        {
            Property = g.Key, MinimumRent = g.Min(x => x.Unit.MonthlyRent),
            MaximumRent = g.Max(x => x.Unit.MonthlyRent), Count = g.Count(),
            UnitId = g.OrderBy(x => x.Unit.MonthlyRent).ThenBy(x => x.Unit.Id).Select(x => x.Unit.Id).First()
        });

        // Select one cheapest unit ID, then join its details once. Count and map queries
        // do not use this lookup at all.
        return from summary in aggregates
               join unit in db.RentalUnits.AsNoTracking() on summary.UnitId equals unit.Id
               join type in db.AccommodationTypes.AsNoTracking() on unit.AccommodationTypeId equals type.Id
               select new ListingSummaryDto
               {
                   PropertyId = summary.Property.Id, Title = summary.Property.Title, Area = summary.Property.LocalityText,
                   Latitude = summary.Property.PublicLatitude, Longitude = summary.Property.PublicLongitude,
                   IsDemonstration = summary.Property.IsDemonstration, IsVerified = summary.Property.VerificationStatus == VerificationStatus.Verified,
                   PublishedAt = summary.Property.PublishedAt!.Value,
                   MonthlyRent = summary.MinimumRent, MaximumRent = summary.MaximumRent, AvailableUnitCount = summary.Count,
                   RentalUnitId = unit.Id, AccommodationType = type.Name,
                   Bedrooms = unit.Bedrooms, Bathrooms = unit.Bathrooms,
                   DepositAmount = unit.DepositAmount, AdditionalMonthlyCharges = unit.AdditionalMonthlyCharges,
                   IsFurnished = unit.IsFurnished
               };
    }

    public async Task<ListingSearchResponse> SearchAsync(ListingSearchRequest request, CancellationToken cancellationToken)
    {
        var candidates = BuildCandidates(request);
        // Counting properties does not require the cheapest-unit lookup used for display.
        var count = await candidates.Select(x => x.Property.Id).Distinct().CountAsync(cancellationToken);
        var grouped = BuildQuery(candidates);
        var ordered = request.Sort switch
        {
            ListingSort.RentDescending => grouped.OrderByDescending(x => x.MonthlyRent).ThenBy(x => x.PropertyId),
            ListingSort.Newest => grouped.OrderByDescending(x => x.PublishedAt).ThenBy(x => x.PropertyId),
            _ => grouped.OrderBy(x => x.MonthlyRent).ThenBy(x => x.PropertyId)
        };
        var items = await ordered.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToListAsync(cancellationToken);
        var propertyIds = items.Select(x => x.PropertyId).ToArray();
        var ratings = await PublicReviewQueries.ForPublishedUnits(db).Where(x => propertyIds.Contains(x.PropertyId))
            .GroupBy(x => x.PropertyId).Select(g => new { PropertyId = g.Key, Count = g.Count(), Average = g.Average(x => (double)x.Rating) })
            .ToDictionaryAsync(x => x.PropertyId, cancellationToken);
        foreach (var item in items)
            if (ratings.TryGetValue(item.PropertyId, out var rating)) { item.ReviewCount = rating.Count; item.AverageRating = rating.Average; }
        var map = await LoadMarkersAsync(candidates, cancellationToken);
        return new ListingSearchResponse(items, count, request.Page, request.PageSize,
            map.Markers, map.MapLimitReached);
    }

    public Task<MapSearchResponse> SearchMapAsync(ListingSearchRequest request, CancellationToken cancellationToken) =>
        LoadMarkersAsync(BuildCandidates(request), cancellationToken);

    private static async Task<MapSearchResponse> LoadMarkersAsync(IQueryable<Candidate> candidates, CancellationToken cancellationToken)
    {
        // Map pins need aggregates, never a cheapest-unit detail lookup.
        var markers = await candidates.GroupBy(x => new { x.Property.Id, x.Property.PublicLatitude,
            x.Property.PublicLongitude, x.Property.Title, x.LocalityText, x.Property.IsDemonstration })
            .OrderBy(g => g.Key.Id).Select(g => new MapListingDto(g.Key.Id,
                g.Key.PublicLatitude, g.Key.PublicLongitude, g.Min(x => x.Unit.MonthlyRent), g.Count(),
                g.Key.Title, g.Key.LocalityText, g.Key.IsDemonstration))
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
