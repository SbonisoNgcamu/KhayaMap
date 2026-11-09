using System.Text.Json;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Application.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace KhayaMap.Tests.Integration;

[Collection("SqlServer")]
public sealed class PropertyDetailsTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Details_include_available_units_real_costs_and_empty_ratings_without_fake_verification()
    {
        await using var db = fixture.CreateContext();
        var id = await db.Properties.Where(x => x.Title == "DEMO: Durban accommodation").Select(x => x.Id).SingleAsync();
        var details = await Repository(db).GetAsync(id, new(), CancellationToken.None);
        Assert.NotNull(details);
        Assert.Equal(2, details.AvailableUnitCount);
        Assert.Equal(2200m, details.MinimumRent);
        Assert.Equal(new[] { 2200m, 2500m }, details.Units.Select(x => x.MonthlyRent));
        Assert.Equal(150m, details.Units[0].AdditionalMonthlyCharges);
        Assert.Equal(0m, details.Units[1].AdditionalMonthlyCharges);
        Assert.Single(details.Amenities, x => x.Name == "Near Public Transport");
        Assert.False(details.Landlord.IsVerified);
        Assert.Null(details.AverageRating);
        Assert.Equal(0, details.ReviewCount);
        Assert.Empty(details.Images);
    }

    [Fact]
    public async Task Details_never_expose_private_coordinates_contacts_identity_or_storage_keys()
    {
        await using var db = fixture.CreateContext();
        var property = await CreatePropertyAsync(db);
        var details = await Repository(db).GetAsync(property.Id, new(), CancellationToken.None);
        Assert.NotNull(details);
        Assert.Equal(-26.25m, details.Latitude);
        Assert.Equal(28.35m, details.Longitude);
        var json = JsonSerializer.Serialize(details);
        Assert.DoesNotContain("PRIVATE-STREET", json);
        Assert.DoesNotContain("private-owner@", json);
        Assert.DoesNotContain("PRIVATE-PHONE", json);
        Assert.DoesNotContain("StorageKey", json);
        Assert.DoesNotContain("UserId", json);
        Assert.DoesNotContain("-29.987654", json);
    }

    [Fact]
    public async Task Draft_missing_and_production_demo_details_are_hidden()
    {
        await using var db = fixture.CreateContext();
        var property = await CreatePropertyAsync(db);
        property.Status = ListingStatus.Draft;
        await db.SaveChangesAsync();
        Assert.Null(await Repository(db).GetAsync(property.Id, new(), CancellationToken.None));
        Assert.Null(await Repository(db).GetAsync(long.MaxValue, new(), CancellationToken.None));
        var demoId = await db.Properties.Where(x => x.Title == "DEMO: Durban accommodation").Select(x => x.Id).SingleAsync();
        Assert.Null(await new PropertyDetailsRepository(db, new(false)).GetAsync(demoId, new(), CancellationToken.None));
    }

    [Fact]
    public async Task Unit_pages_are_bounded_and_only_available_published_active_types_are_returned()
    {
        await using var db = fixture.CreateContext();
        var property = await CreatePropertyAsync(db, 13);
        var unavailable = new RentalUnit { PropertyId = property.Id, AccommodationTypeId = 1, UnitName = "Unavailable",
            MonthlyRent = 1m, Status = UnitStatus.Published, IsAvailable = false };
        var draft = new RentalUnit { PropertyId = property.Id, AccommodationTypeId = 1, UnitName = "Draft",
            MonthlyRent = 1m, Status = UnitStatus.Draft, IsAvailable = true };
        db.RentalUnits.AddRange(unavailable, draft);
        await db.SaveChangesAsync();
        var first = await Repository(db).GetAsync(property.Id, new(), CancellationToken.None);
        var second = await Repository(db).GetAsync(property.Id, new() { UnitPage = 2 }, CancellationToken.None);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(13, first.AvailableUnitCount);
        Assert.Equal(12, first.Units.Count);
        Assert.Single(second.Units);
        Assert.Equal(1000m, second.MinimumRent);
        Assert.Empty(first.Units.Select(x => x.Id).Intersect(second.Units.Select(x => x.Id)));
    }

    [Fact]
    public async Task Published_property_with_no_available_units_reports_no_price()
    {
        await using var db = fixture.CreateContext();
        var property = await CreatePropertyAsync(db);
        var unit = await db.RentalUnits.SingleAsync(x => x.PropertyId == property.Id);
        unit.IsAvailable = false;
        await db.SaveChangesAsync();
        var details = await Repository(db).GetAsync(property.Id, new(), CancellationToken.None);
        Assert.NotNull(details);
        Assert.Empty(details.Units);
        Assert.Equal(0, details.AvailableUnitCount);
        Assert.Null(details.MinimumRent);
    }

    [Fact]
    public async Task Review_stats_only_count_approved_completed_viewings_and_paginate()
    {
        await using var db = fixture.CreateContext();
        var property = await CreatePropertyAsync(db);
        var unitId = await db.RentalUnits.Where(x => x.PropertyId == property.Id).Select(x => x.Id).SingleAsync();
        for (var i = 0; i < 6; i++) await AddReviewAsync(db, unitId, ContentStatus.Approved, ViewingStatus.Completed, 4);
        await AddReviewAsync(db, unitId, ContentStatus.Pending, ViewingStatus.Completed, 1);
        await AddReviewAsync(db, unitId, ContentStatus.Approved, ViewingStatus.Pending, 1);
        var details = await Repository(db).GetAsync(property.Id, new() { ReviewPage = 2 }, CancellationToken.None);
        Assert.NotNull(details);
        Assert.Equal(6, details.ReviewCount);
        Assert.Equal(4d, details.AverageRating);
        Assert.Single(details.Reviews);
        Assert.DoesNotContain("TenantUserId", JsonSerializer.Serialize(details.Reviews));
    }

    [Fact]
    public async Task Images_are_cover_first_bounded_and_urls_contain_ids_not_storage_paths()
    {
        await using var db = fixture.CreateContext();
        var property = await CreatePropertyAsync(db);
        var unitId = await db.RentalUnits.Where(x => x.PropertyId == property.Id).Select(x => x.Id).SingleAsync();
        for (var i = 0; i < 22; i++)
            db.PropertyImages.Add(new PropertyImage { PropertyId = property.Id, StorageKey = $"{Guid.NewGuid():N}.png",
                AltText = $"Property image {i}", DisplayOrder = i, IsCoverImage = i == 21 });
        for (var i = 0; i < 7; i++)
            db.RentalUnitImages.Add(new RentalUnitImage { RentalUnitId = unitId, StorageKey = $"{Guid.NewGuid():N}.png",
                AltText = $"Unit image {i}", DisplayOrder = i, IsCoverImage = i == 6 });
        await db.SaveChangesAsync();
        var details = await Repository(db).GetAsync(property.Id, new(), CancellationToken.None);
        Assert.NotNull(details);
        Assert.Equal(20, details.Images.Count);
        Assert.Equal("Property image 21", details.Images[0].AltText);
        Assert.Equal(5, details.Units[0].Images.Count);
        Assert.Equal("Unit image 6", details.Units[0].Images[0].AltText);
        Assert.Contains($"/api/v1/listings/{property.Id}/images/", details.Images[0].Url);
        Assert.Contains($"unitId={unitId}", details.Units[0].Images[0].Url);
        Assert.DoesNotContain("StorageKey", JsonSerializer.Serialize(details));
    }

    [Fact]
    public async Task Image_lookup_rechecks_publication_unit_availability_and_property_ownership()
    {
        await using var db = fixture.CreateContext();
        var property = await CreatePropertyAsync(db);
        var other = await CreatePropertyAsync(db);
        var unit = await db.RentalUnits.SingleAsync(x => x.PropertyId == property.Id);
        var propertyImage = new PropertyImage { PropertyId = property.Id, StorageKey = $"{Guid.NewGuid():N}.png", AltText = "Fixture" };
        var unitImage = new RentalUnitImage { RentalUnitId = unit.Id, StorageKey = $"{Guid.NewGuid():N}.png", AltText = "Fixture" };
        db.AddRange(propertyImage, unitImage);
        await db.SaveChangesAsync();
        var repository = Repository(db);
        Assert.Null(await repository.GetPublicImageKeyAsync(other.Id, propertyImage.Id, null, CancellationToken.None));
        Assert.Null(await repository.GetPublicImageKeyAsync(other.Id, unitImage.Id, unit.Id, CancellationToken.None));
        Assert.Equal(unitImage.StorageKey, await repository.GetPublicImageKeyAsync(property.Id, unitImage.Id, unit.Id, CancellationToken.None));
        unit.IsAvailable = false;
        await db.SaveChangesAsync();
        Assert.Null(await repository.GetPublicImageKeyAsync(property.Id, unitImage.Id, unit.Id, CancellationToken.None));
        property.Status = ListingStatus.Suspended;
        await db.SaveChangesAsync();
        var storage = new RecordingStorage();
        var service = new PropertyDetailsService(repository, storage);
        Assert.Null(await service.OpenImageAsync(property.Id, propertyImage.Id, null, CancellationToken.None));
        Assert.False(storage.WasOpened);
    }

    private PropertyDetailsRepository Repository(KhayaMapDbContext db) => new(db, new(true));

    private static async Task<Property> CreatePropertyAsync(KhayaMapDbContext db, int unitCount = 1)
    {
        var user = new ApplicationUser { UserName = Guid.NewGuid().ToString("N"), Email = $"private-owner@{Guid.NewGuid():N}.invalid" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var landlord = new LandlordProfile { UserId = user.Id, DisplayName = "Test public landlord", ContactPhone = "PRIVATE-PHONE" };
        var address = new Address { LocalityText = "Property detail test", AddressLine1 = "PRIVATE-STREET",
            Latitude = -29.987654m, Longitude = 31.876543m };
        db.AddRange(landlord, address);
        await db.SaveChangesAsync();
        var property = new Property { LandlordProfileId = landlord.Id, AddressId = address.Id, Title = "Test detail property",
            Description = "Test only", PublicLatitude = -26.25m, PublicLongitude = 28.35m,
            Status = ListingStatus.Published, PublishedAt = DateTimeOffset.UtcNow };
        db.Properties.Add(property);
        await db.SaveChangesAsync();
        db.RentalUnits.AddRange(Enumerable.Range(0, unitCount).Select(i => new RentalUnit
        {
            PropertyId = property.Id, AccommodationTypeId = 1, UnitName = $"Test unit {i}", MonthlyRent = 1000m + i,
            IsAvailable = true, Status = UnitStatus.Published
        }));
        await db.SaveChangesAsync();
        return property;
    }

    private static async Task AddReviewAsync(KhayaMapDbContext db, long unitId, ContentStatus contentStatus, ViewingStatus viewingStatus, int rating)
    {
        var tenant = new ApplicationUser { UserName = Guid.NewGuid().ToString("N") };
        db.Users.Add(tenant);
        await db.SaveChangesAsync();
        var start = DateTimeOffset.UtcNow.AddDays(-2);
        var viewing = new ViewingRequest { RentalUnitId = unitId, TenantUserId = tenant.Id, PreferredStartTime = start,
            PreferredEndTime = start.AddHours(1), Status = viewingStatus,
            ConfirmedStartTime = viewingStatus == ViewingStatus.Completed ? start : null,
            ConfirmedEndTime = viewingStatus == ViewingStatus.Completed ? start.AddHours(1) : null };
        db.ViewingRequests.Add(viewing);
        await db.SaveChangesAsync();
        db.Reviews.Add(new Review { ViewingRequestId = viewing.Id, Rating = rating, Comment = "Test viewing feedback", Status = contentStatus });
        await db.SaveChangesAsync();
    }

    private sealed class RecordingStorage : IFileStorageService
    {
        public Task<StoredPublicImage?> OpenThumbnailAsync(string storageKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<string> SaveImageAsync(Stream content, string fileName, string contentType, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteImageAsync(string storageKey, CancellationToken cancellationToken) => throw new NotSupportedException();
        public bool WasOpened { get; private set; }
        public Task<StoredPublicImage?> OpenPublicImageAsync(string storageKey, CancellationToken cancellationToken)
        {
            WasOpened = true;
            return Task.FromResult<StoredPublicImage?>(null);
        }
    }
}
