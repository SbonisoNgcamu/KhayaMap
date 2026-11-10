using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Repositories;

public sealed class PropertyDetailsRepository(KhayaMapDbContext db, PublicListingVisibility visibility) : IPropertyDetailsRepository
{
    public const int UnitPageSize = 12;
    public const int ReviewPageSize = 5;

    private IQueryable<Property> PublicProperties => db.Properties.AsNoTracking().Where(p =>
        p.Status == ListingStatus.Published && (visibility.IncludeDemonstrations || !p.IsDemonstration));

    private IQueryable<RentalUnit> PublicUnits(long propertyId) => db.RentalUnits.AsNoTracking().Where(u =>
        u.PropertyId == propertyId && u.Status == UnitStatus.Published && u.IsAvailable &&
        db.AccommodationTypes.Any(t => t.Id == u.AccommodationTypeId && t.IsActive));

    public async Task<PropertyDetailsResponse?> GetAsync(long propertyId, PropertyDetailsRequest request, CancellationToken cancellationToken)
    {
        var result = await (from p in PublicProperties
            join address in db.Addresses on p.AddressId equals address.Id
            join landlord in db.LandlordProfiles on p.LandlordProfileId equals landlord.Id
            where p.Id == propertyId
            select new PropertyDetailsResponse
            {
                Id = p.Id, Title = p.Title, Description = p.Description, Area = address.LocalityText,
                Latitude = p.PublicLatitude, Longitude = p.PublicLongitude, IsDemonstration = p.IsDemonstration,
                CreatedAt = p.CreatedAt, UpdatedAt = p.UpdatedAt, PublishedAt = p.PublishedAt!.Value,
                Landlord = new PublicLandlordDto(landlord.DisplayName, landlord.Description,
                    landlord.VerificationStatus == VerificationStatus.Verified)
            }).SingleOrDefaultAsync(cancellationToken);
        if (result is null) return null;

        var units = PublicUnits(propertyId);
        result.AvailableUnitCount = await units.CountAsync(cancellationToken);
        result.MinimumRent = await units.Select(x => (decimal?)x.MonthlyRent).MinAsync(cancellationToken);
        result.UnitPage = request.UnitPage;
        result.UnitPageSize = UnitPageSize;
        result.Units = await (from unit in units
            join type in db.AccommodationTypes on unit.AccommodationTypeId equals type.Id
            orderby unit.MonthlyRent, unit.Id
            select new RentalUnitDetailsDto
            {
                Id = unit.Id, UnitName = unit.UnitName, Description = unit.Description, AccommodationType = type.Name,
                MonthlyRent = unit.MonthlyRent, DepositAmount = unit.DepositAmount,
                AdditionalMonthlyCharges = unit.AdditionalMonthlyCharges, Bedrooms = unit.Bedrooms,
                Bathrooms = unit.Bathrooms, MaximumOccupants = unit.MaximumOccupants, IsFurnished = unit.IsFurnished,
                AvailableFrom = unit.AvailableFrom, LastAvailabilityConfirmedAt = unit.LastAvailabilityConfirmedAt
            }).Skip((request.UnitPage - 1) * UnitPageSize).Take(UnitPageSize).ToListAsync(cancellationToken);

        result.Amenities = await (from link in db.PropertyAmenities.AsNoTracking()
            join amenity in db.Amenities on link.AmenityId equals amenity.Id
            where link.PropertyId == propertyId && amenity.IsActive orderby amenity.Name
            select new AmenityDto(amenity.Id, amenity.Name)).Take(50).ToListAsync(cancellationToken);
        var propertyImages = await db.PropertyImages.AsNoTracking().Where(x => x.PropertyId == propertyId)
            .OrderByDescending(x => x.IsCoverImage).ThenBy(x => x.DisplayOrder).ThenBy(x => x.Id)
            .Select(x => new { x.Id, x.AltText }).Take(20).ToListAsync(cancellationToken);
        result.Images = propertyImages.Select(x => Image(propertyId, x.Id, null, x.AltText)).ToArray();

        // Two bounded set queries hydrate the visible unit page. Never one query per unit.
        var unitIds = result.Units.Select(x => x.Id).ToArray();
        var unitAmenities = await (from link in db.RentalUnitAmenities.AsNoTracking()
            join amenity in db.Amenities on link.AmenityId equals amenity.Id
            where unitIds.Contains(link.RentalUnitId) && amenity.IsActive
            orderby link.RentalUnitId, amenity.Name
            select new { link.RentalUnitId, amenity.Id, amenity.Name }).Take(UnitPageSize * 50).ToListAsync(cancellationToken);
        var unitImages = await db.RentalUnits.AsNoTracking().Where(unit => unitIds.Contains(unit.Id))
            .SelectMany(unit => db.RentalUnitImages.AsNoTracking().Where(image => image.RentalUnitId == unit.Id)
                .OrderByDescending(image => image.IsCoverImage).ThenBy(image => image.DisplayOrder).ThenBy(image => image.Id).Take(5),
                (unit, image) => new { image.Id, image.RentalUnitId, image.AltText, image.IsCoverImage, image.DisplayOrder })
            .OrderBy(x => x.RentalUnitId).ThenByDescending(x => x.IsCoverImage).ThenBy(x => x.DisplayOrder).ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        foreach (var unit in result.Units)
        {
            unit.Amenities = unitAmenities.Where(x => x.RentalUnitId == unit.Id).Take(50).Select(x => new AmenityDto(x.Id, x.Name)).ToArray();
            unit.Images = unitImages.Where(x => x.RentalUnitId == unit.Id)
                .Select(x => Image(propertyId, x.Id, unit.Id, x.AltText)).ToArray();
        }

        var reviews = from review in PublicReviewQueries.ForPublishedUnits(db)
            where review.PropertyId == propertyId
            select new { review.Id, review.Rating, review.Comment, review.CreatedAt, review.UnitName,
                Response = (from response in db.ReviewResponses
                            join p in db.Properties on review.PropertyId equals p.Id
                            join l in db.LandlordProfiles on p.LandlordProfileId equals l.Id
                            where response.ReviewId == review.Id && response.Status == ContentStatus.Approved && response.LandlordUserId == l.UserId
                            select response.ResponseText).FirstOrDefault() };
        result.ReviewCount = await reviews.CountAsync(cancellationToken);
        result.AverageRating = await reviews.Select(x => (double?)x.Rating).AverageAsync(cancellationToken);
        result.ReviewPage = request.ReviewPage;
        result.ReviewPageSize = ReviewPageSize;
        result.Reviews = await reviews.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((request.ReviewPage - 1) * ReviewPageSize).Take(ReviewPageSize)
            .Select(x => new PublicReviewDto(x.Id, x.UnitName, x.Rating, x.Comment, x.CreatedAt, x.Response)).ToListAsync(cancellationToken);
        return result;
    }

    public async Task<string?> GetPublicImageKeyAsync(long propertyId, long imageId, long? unitId, CancellationToken cancellationToken)
    {
        if (!await PublicProperties.AnyAsync(x => x.Id == propertyId, cancellationToken)) return null;
        if (unitId.HasValue)
        {
            return await (from image in db.RentalUnitImages.AsNoTracking()
                join unit in PublicUnits(propertyId) on image.RentalUnitId equals unit.Id
                where image.Id == imageId && unit.Id == unitId.Value select image.StorageKey)
                .SingleOrDefaultAsync(cancellationToken);
        }
        return await db.PropertyImages.AsNoTracking().Where(x => x.PropertyId == propertyId && x.Id == imageId)
            .Select(x => x.StorageKey).SingleOrDefaultAsync(cancellationToken);
    }

    private static ListingImageDto Image(long propertyId, long imageId, long? unitId, string altText) => new(
        imageId, unitId, altText, $"/api/v1/listings/{propertyId}/images/{imageId}" + (unitId.HasValue ? $"?unitId={unitId.Value}" : ""));
}
