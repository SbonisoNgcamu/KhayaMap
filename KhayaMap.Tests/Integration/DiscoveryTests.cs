using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Infrastructure.Repositories;
using KhayaMap.Shared.Contracts.Requests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KhayaMap.Tests.Integration;

[Collection("SqlServer")]
public sealed class DiscoveryTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Multi_unit_property_has_one_pin_and_lowest_matching_price()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IListingService>();
        var results = await service.SearchAsync(new() { Location = "Durban" }, CancellationToken.None);
        var listing = Assert.Single(results.Items);
        var marker = Assert.Single(results.Markers);
        Assert.Equal(2, listing.AvailableUnitCount);
        Assert.Equal(2200m, listing.MonthlyRent);
        Assert.Equal(2500m, listing.MaximumRent);
        Assert.Equal(listing.PropertyId, marker.PropertyId);
        Assert.Equal(listing.MonthlyRent, marker.MonthlyRent);
    }

    [Fact]
    public async Task Budget_filter_selects_the_correct_unit_and_its_costs_before_grouping()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IListingService>();
        var result = await service.SearchAsync(new() { Location = "Durban", MinRent = 2300m, MaxRent = 2600m }, CancellationToken.None);
        var item = Assert.Single(result.Items);
        Assert.Equal(2500m, item.MonthlyRent);
        Assert.Equal(2500m, item.DepositAmount);
        Assert.Equal(0m, item.AdditionalMonthlyCharges);
        Assert.Equal(1, item.AvailableUnitCount);
    }

    [Fact]
    public async Task Published_available_only_and_public_coordinate_bounds_are_enforced()
    {
        await using var db = fixture.CreateContext();
        var location = "Discovery-test-" + Guid.NewGuid().ToString("N");
        var user = new ApplicationUser { UserName = Guid.NewGuid().ToString("N") };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var landlord = new LandlordProfile { UserId = user.Id, DisplayName = "Test" };
        var address = new Address { LocalityText = location, AddressLine1 = "PRIVATE ADDRESS MUST NOT LEAK", Latitude = -29.95m, Longitude = 31.8m };
        db.AddRange(landlord, address);
        await db.SaveChangesAsync();
        var property = new Property { LandlordProfileId = landlord.Id, AddressId = address.Id, Title = "Test discovery",
            Description = "Not a real rental", PublicLatitude = -26.25m, PublicLongitude = 28.35m,
            Status = ListingStatus.Published, PublishedAt = DateTimeOffset.UtcNow };
        db.Properties.Add(property);
        await db.SaveChangesAsync();
        db.RentalUnits.AddRange(
            new RentalUnit { PropertyId = property.Id, AccommodationTypeId = 1, UnitName = "Available", MonthlyRent = 1900m, Status = UnitStatus.Published, IsAvailable = true },
            new RentalUnit { PropertyId = property.Id, AccommodationTypeId = 1, UnitName = "Unavailable", MonthlyRent = 100m, Status = UnitStatus.Published, IsAvailable = false },
            new RentalUnit { PropertyId = property.Id, AccommodationTypeId = 1, UnitName = "Draft", MonthlyRent = 200m, Status = UnitStatus.Draft, IsAvailable = true });
        await db.SaveChangesAsync();
        var repository = new ListingRepository(db, new PublicListingVisibility(true));
        var publicResult = await repository.SearchAsync(new() { Location = location, South = -27, North = -26, West = 28, East = 29 }, CancellationToken.None);
        var item = Assert.Single(publicResult.Items);
        Assert.Equal(1900m, item.MonthlyRent);
        Assert.Equal(1, item.AvailableUnitCount);
        Assert.Equal(-26.25m, item.Latitude);
        Assert.DoesNotContain("PRIVATE ADDRESS", JsonSerializer.Serialize(publicResult));
        var privateResult = await repository.SearchAsync(new() { Location = location, South = -30, North = -29, West = 31, East = 32 }, CancellationToken.None);
        Assert.Empty(privateResult.Items);
        property.Status = ListingStatus.PendingApproval;
        await db.SaveChangesAsync();
        Assert.Empty((await repository.SearchAsync(new() { Location = location }, CancellationToken.None)).Items);
    }

    [Fact]
    public async Task Production_visibility_never_includes_demo_properties()
    {
        await using var db = fixture.CreateContext();
        var result = await new ListingRepository(db, new PublicListingVisibility(false)).SearchAsync(new() { Location = "Durban" }, CancellationToken.None);
        Assert.Empty(result.Items);
        Assert.Empty(result.Markers);
    }

    [Fact]
    public async Task Province_type_verified_and_furnishing_filters_are_applied()
    {
        await using var db = fixture.CreateContext();
        var repository = new ListingRepository(db, new PublicListingVisibility(true));
        var kzn = await repository.SearchAsync(new() { ProvinceId = 1, AccommodationTypeId = 1 }, CancellationToken.None);
        Assert.Equal("Durban", Assert.Single(kzn.Items).Area);
        Assert.Empty((await repository.SearchAsync(new() { Location = "Durban", VerifiedOnly = true }, CancellationToken.None)).Items);
        Assert.Empty((await repository.SearchAsync(new() { Location = "Durban", IsFurnished = true }, CancellationToken.None)).Items);
    }

    [Fact]
    public async Task Pagination_and_sorting_are_stable_while_markers_cover_all_matching_properties()
    {
        await using var db = fixture.CreateContext();
        var repository = new ListingRepository(db, new PublicListingVisibility(true));
        var first = await repository.SearchAsync(new() { PageSize = 2, ProvinceId = 1 }, CancellationToken.None);
        var next = await repository.SearchAsync(new() { PageSize = 2, Page = 2, ProvinceId = 1 }, CancellationToken.None);
        Assert.Equal(4, first.TotalCount);
        Assert.Equal(2, first.Items.Count);
        Assert.Equal(4, first.Markers.Count);
        Assert.Empty(first.Items.Select(x => x.PropertyId).Intersect(next.Items.Select(x => x.PropertyId)));
        var descending = await repository.SearchAsync(new() { ProvinceId = 1, Sort = ListingSort.RentDescending }, CancellationToken.None);
        Assert.Equal(5400m, descending.Items[0].MonthlyRent);
    }

    [Theory]
    [InlineData(3000, 2000, null, null, null, null)]
    [InlineData(0, 5000, -30, null, null, null)]
    [InlineData(0, 5000, -29, -30, 30, 32)]
    public async Task Invalid_filter_combinations_are_rejected_by_the_service(decimal min, decimal max,
        int? south, int? north, int? west, int? east)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IListingService>();
        await Assert.ThrowsAsync<ValidationException>(() => service.SearchAsync(new()
        {
            MinRent = min, MaxRent = max, South = south, North = north, West = west, East = east
        }, CancellationToken.None));
    }

    [Fact]
    public async Task Map_only_query_is_bounded_even_when_many_properties_match()
    {
        await using var db = fixture.CreateContext();
        var location = "Map-limit-" + Guid.NewGuid().ToString("N");
        var landlordId = await db.LandlordProfiles.Where(x => x.UserId == "khayamap-development-demo-landlord")
            .Select(x => x.Id).SingleAsync();
        var addresses = Enumerable.Range(0, 201).Select(_ => new Address
        {
            LocalityText = location, Latitude = -29m, Longitude = 31m
        }).ToArray();
        db.Addresses.AddRange(addresses);
        await db.SaveChangesAsync();
        var properties = addresses.Select(address => new Property
        {
            AddressId = address.Id, LandlordProfileId = landlordId, Title = "Map bound test",
            PublicLatitude = -29m, PublicLongitude = 31m, Status = ListingStatus.Published,
            PublishedAt = DateTimeOffset.UtcNow
        }).ToArray();
        db.Properties.AddRange(properties);
        await db.SaveChangesAsync();
        db.RentalUnits.AddRange(properties.Select(property => new RentalUnit
        {
            PropertyId = property.Id, AccommodationTypeId = 1, UnitName = "Map test unit",
            MonthlyRent = 1000m, Status = UnitStatus.Published, IsAvailable = true
        }));
        await db.SaveChangesAsync();
        var result = await new ListingRepository(db, new PublicListingVisibility(true))
            .SearchMapAsync(new() { Location = location }, CancellationToken.None);
        Assert.Equal(200, result.Markers.Count);
        Assert.True(result.MapLimitReached);
    }

    [Fact]
    public async Task Reference_data_uses_database_areas_and_public_coordinates()
    {
        await using var db = fixture.CreateContext();
        var filters = await new ListingRepository(db, new PublicListingVisibility(true)).GetFiltersAsync(CancellationToken.None);
        Assert.Equal(9, filters.Provinces.Count);
        Assert.Equal(10, filters.AccommodationTypes.Count);
        var durban = Assert.Single(filters.Areas, x => x.Name == "Durban");
        Assert.Equal(-29.86m, durban.Latitude);
    }
}
