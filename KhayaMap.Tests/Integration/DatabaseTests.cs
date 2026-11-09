using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KhayaMap.Tests.Integration;

[Collection("SqlServer")]
public sealed class DatabaseTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Migrations_and_reference_seed_are_complete()
    {
        await using var db = fixture.CreateContext();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());
        Assert.Equal(9, await db.Provinces.CountAsync());
        Assert.Equal(10, await db.AccommodationTypes.CountAsync());
        Assert.Equal(15, await db.Amenities.CountAsync());
        Assert.Equal(3, await db.Roles.CountAsync());
    }

    [Fact]
    public async Task Initializer_is_repeatable_and_demo_landlord_is_not_verified_or_login_enabled()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>().InitializeAsync(CancellationToken.None);
        await using var db = fixture.CreateContext();
        Assert.Equal(7, await db.Properties.CountAsync(x => x.IsDemonstration));
        var landlord = await db.LandlordProfiles.SingleAsync(x => x.UserId == "khayamap-development-demo-landlord");
        Assert.Equal(VerificationStatus.Unverified, landlord.VerificationStatus);
        var user = await db.Users.SingleAsync(x => x.Id == landlord.UserId);
        Assert.Null(user.PasswordHash);
        Assert.True(user.LockoutEnd > DateTimeOffset.UtcNow);
        Assert.Equal(2, await (from unit in db.RentalUnits join property in db.Properties on unit.PropertyId equals property.Id
            where property.Title == "DEMO: Durban accommodation" select unit).CountAsync());
    }

    [Fact]
    public async Task Demo_seeding_is_refused_outside_development()
    {
        await using var services = fixture.CreateServices(development: false);
        await using var scope = services.CreateAsyncScope();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>().InitializeAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Admin_seed_requires_explicit_secret_configuration()
    {
        await using var services = fixture.CreateServices(overrides: new() { ["DevelopmentSeed:Admin:Enabled"] = "true" });
        await using var scope = services.CreateAsyncScope();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>().InitializeAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Opt_in_admin_seed_uses_identity_password_hashing_and_is_repeatable()
    {
        var email = $"test-admin-{Guid.NewGuid():N}@example.invalid";
        var password = Guid.NewGuid().ToString("N") + "!aA9";
        await using var services = fixture.CreateServices(overrides: new()
        {
            ["DevelopmentSeed:IncludeDemoListings"] = "false",
            ["DevelopmentSeed:Admin:Enabled"] = "true",
            ["DevelopmentSeed:Admin:Email"] = email,
            ["DevelopmentSeed:Admin:Password"] = password
        });
        await using var scope = services.CreateAsyncScope();
        var initializer = scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>();
        await initializer.InitializeAsync(CancellationToken.None);
        await initializer.InitializeAsync(CancellationToken.None);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await users.FindByEmailAsync(email);
        Assert.NotNull(admin);
        Assert.True(await users.IsInRoleAsync(admin, "Administrator"));
        Assert.True(await users.CheckPasswordAsync(admin, password));
    }

    [Fact]
    public async Task Readiness_service_checks_migrations_and_database_through_its_repository()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IDatabaseReadinessService>().CheckAsync(CancellationToken.None);
        Assert.True(result.IsReady);
        Assert.Equal("Ready", result.Status);
    }

    [Fact]
    public async Task Duplicate_favourites_are_rejected_by_sql_server()
    {
        await using var db = fixture.CreateContext();
        var (unitId, userId) = await AddUnitAsync(db);
        db.Favourites.Add(new Favourite { UserId = userId, RentalUnitId = unitId });
        await db.SaveChangesAsync();
        db.Favourites.Add(new Favourite { UserId = userId, RentalUnitId = unitId });
        await AssertSqlConstraintAsync(db, 2601, 2627);
    }

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(0, 0, 0)]
    [InlineData(1500, -1, 0)]
    [InlineData(1500, 0, -1)]
    public async Task Invalid_rental_costs_are_rejected(decimal rent, decimal deposit, decimal charges)
    {
        await using var db = fixture.CreateContext();
        var (unitId, _) = await AddUnitAsync(db);
        var unit = await db.RentalUnits.SingleAsync(x => x.Id == unitId);
        unit.MonthlyRent = rent;
        unit.DepositAmount = deposit;
        unit.AdditionalMonthlyCharges = charges;
        await AssertSqlConstraintAsync(db, 547);
    }

    [Fact]
    public async Task Unmatched_locality_can_be_stored_without_a_suburb_or_street()
    {
        await using var db = fixture.CreateContext();
        var address = new Address { LocalityText = "Unmatched development locality", Latitude = -29m, Longitude = 31m };
        db.Addresses.Add(address);
        await db.SaveChangesAsync();
        Assert.Null(address.SuburbId);
        Assert.Null(address.AddressLine1);
    }

    [Theory]
    [InlineData(91, 31)]
    [InlineData(-91, 31)]
    [InlineData(-29, 181)]
    public async Task Invalid_coordinates_are_rejected(decimal latitude, decimal longitude)
    {
        await using var db = fixture.CreateContext();
        db.Addresses.Add(new Address { LocalityText = "Invalid test location", Latitude = latitude, Longitude = longitude });
        await AssertSqlConstraintAsync(db, 547);
    }

    [Fact]
    public async Task Unit_foreign_key_is_enforced()
    {
        await using var db = fixture.CreateContext();
        db.RentalUnits.Add(new RentalUnit { PropertyId = long.MaxValue, AccommodationTypeId = 1,
            UnitName = "Orphan test", MonthlyRent = 1500m });
        await AssertSqlConstraintAsync(db, 547);
    }

    [Fact]
    public async Task Delete_cannot_silently_remove_a_property_with_units()
    {
        await using var db = fixture.CreateContext();
        var (unitId, _) = await AddUnitAsync(db);
        var propertyId = await db.RentalUnits.Where(x => x.Id == unitId).Select(x => x.PropertyId).SingleAsync();
        db.ChangeTracker.Clear();
        db.Properties.Remove(await db.Properties.SingleAsync(x => x.Id == propertyId));
        await AssertSqlConstraintAsync(db, 547);
    }

    [Fact]
    public async Task Rowversion_rejects_a_stale_update()
    {
        await using var firstDb = fixture.CreateContext();
        var (unitId, _) = await AddUnitAsync(firstDb);
        var first = await firstDb.RentalUnits.SingleAsync(x => x.Id == unitId);
        await using var secondDb = fixture.CreateContext();
        var second = await secondDb.RentalUnits.SingleAsync(x => x.Id == unitId);
        first.MonthlyRent = 2300m;
        await firstDb.SaveChangesAsync();
        second.MonthlyRent = 2400m;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => secondDb.SaveChangesAsync());
    }

    [Fact]
    public async Task Only_one_cover_image_per_unit_is_allowed()
    {
        await using var db = fixture.CreateContext();
        var (unitId, _) = await AddUnitAsync(db);
        db.RentalUnitImages.Add(new RentalUnitImage { RentalUnitId = unitId, StorageKey = "test/a.webp",
            AltText = "Test image A", DisplayOrder = 0, IsCoverImage = true });
        await db.SaveChangesAsync();
        db.RentalUnitImages.Add(new RentalUnitImage { RentalUnitId = unitId, StorageKey = "test/b.webp",
            AltText = "Test image B", DisplayOrder = 1, IsCoverImage = true });
        await AssertSqlConstraintAsync(db, 2601, 2627);
    }

    [Fact]
    public async Task Duplicate_profile_is_rejected()
    {
        await using var db = fixture.CreateContext();
        var (_, userId) = await AddUnitAsync(db);
        db.UserProfiles.Add(new UserProfile { UserId = userId, FirstName = "Test", LastName = "One" });
        await db.SaveChangesAsync();
        // A second request/context must reach the SQL unique index, rather than EF relationship fixup.
        db.ChangeTracker.Clear();
        db.UserProfiles.Add(new UserProfile { UserId = userId, FirstName = "Test", LastName = "Two" });
        await AssertSqlConstraintAsync(db, 2601, 2627);
    }

    [Fact]
    public async Task Review_is_unique_per_viewing()
    {
        await using var db = fixture.CreateContext();
        var viewingId = await AddCompletedViewingAsync(db);
        db.Reviews.Add(new Review { ViewingRequestId = viewingId, Rating = 4, Comment = "Test viewing review" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        db.Reviews.Add(new Review { ViewingRequestId = viewingId, Rating = 3, Comment = "Duplicate" });
        await AssertSqlConstraintAsync(db, 2601, 2627);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task Invalid_review_rating_is_rejected(int rating)
    {
        await using var db = fixture.CreateContext();
        var viewingId = await AddCompletedViewingAsync(db);
        db.Reviews.Add(new Review { ViewingRequestId = viewingId, Rating = rating, Comment = "Invalid rating" });
        await AssertSqlConstraintAsync(db, 547);
    }

    [Fact]
    public async Task Confirmed_viewing_requires_a_valid_time_interval()
    {
        await using var db = fixture.CreateContext();
        var (unitId, userId) = await AddUnitAsync(db);
        db.ViewingRequests.Add(new ViewingRequest
        {
            RentalUnitId = unitId, TenantUserId = userId, Status = ViewingStatus.Confirmed,
            PreferredStartTime = DateTimeOffset.UtcNow.AddDays(1), PreferredEndTime = DateTimeOffset.UtcNow.AddDays(1).AddHours(1)
        });
        await AssertSqlConstraintAsync(db, 547);
    }

    [Fact]
    public async Task Invalid_enum_state_is_rejected()
    {
        await using var db = fixture.CreateContext();
        var (unitId, _) = await AddUnitAsync(db);
        (await db.RentalUnits.SingleAsync(x => x.Id == unitId)).Status = (UnitStatus)999;
        await AssertSqlConstraintAsync(db, 547);
    }

    private static async Task AssertSqlConstraintAsync(KhayaMapDbContext db, params int[] expectedNumbers)
    {
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var sql = Assert.IsType<SqlException>(exception.InnerException);
        Assert.Contains(sql.Number, expectedNumbers);
    }

    private static async Task<(long UnitId, string UserId)> AddUnitAsync(KhayaMapDbContext db)
    {
        var key = Guid.NewGuid().ToString("N");
        var user = new ApplicationUser { Id = key, UserName = key, NormalizedUserName = key.ToUpperInvariant() };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var landlord = new LandlordProfile { UserId = key, DisplayName = "Test landlord" };
        var address = new Address { LocalityText = "Test locality", Latitude = -29m, Longitude = 31m };
        db.AddRange(landlord, address);
        await db.SaveChangesAsync();
        var property = new Property { LandlordProfileId = landlord.Id, AddressId = address.Id,
            Title = "Test property", Description = "Integration test", PublicLatitude = -29m, PublicLongitude = 31m };
        db.Properties.Add(property);
        await db.SaveChangesAsync();
        var unit = new RentalUnit { PropertyId = property.Id, AccommodationTypeId = 1,
            UnitName = "Test unit", Description = "Test unit", MonthlyRent = 2000m, MaximumOccupants = 1 };
        db.RentalUnits.Add(unit);
        await db.SaveChangesAsync();
        return (unit.Id, key);
    }

    private static async Task<long> AddCompletedViewingAsync(KhayaMapDbContext db)
    {
        var (unitId, userId) = await AddUnitAsync(db);
        var start = DateTimeOffset.UtcNow.AddDays(-1);
        var viewing = new ViewingRequest { RentalUnitId = unitId, TenantUserId = userId,
            PreferredStartTime = start, PreferredEndTime = start.AddHours(1), ConfirmedStartTime = start,
            ConfirmedEndTime = start.AddHours(1), Status = ViewingStatus.Completed };
        db.ViewingRequests.Add(viewing);
        await db.SaveChangesAsync();
        return viewing.Id;
    }
}
