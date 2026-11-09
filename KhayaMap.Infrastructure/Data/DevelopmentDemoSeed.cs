using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Data;

// Invoked only by the explicit initializer after its Development environment guard.
internal static class DevelopmentDemoSeed
{
    private const string DemoUserId = "khayamap-development-demo-landlord";

    public static async Task SeedAsync(KhayaMapDbContext db, UserManager<ApplicationUser> users,
        CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(DemoUserId);
        if (user is null)
        {
            user = new ApplicationUser
            {
                Id = DemoUserId,
                UserName = "demo-landlord@example.invalid",
                Email = "demo-landlord@example.invalid",
                LockoutEnabled = true,
                LockoutEnd = DateTimeOffset.MaxValue
            };
            // No password or login credential is created for fictional people.
            DatabaseInitializer.EnsureSucceeded(await users.CreateAsync(user));
            DatabaseInitializer.EnsureSucceeded(await users.AddToRoleAsync(user, "Landlord"));
        }

        var landlord = await db.LandlordProfiles.SingleOrDefaultAsync(x => x.UserId == DemoUserId, cancellationToken);
        if (landlord is null)
        {
            landlord = new LandlordProfile
            {
                UserId = DemoUserId,
                DisplayName = "Fictional demonstration landlord",
                Description = "Development fixture. This is not a real landlord or an offer to rent.",
                VerificationStatus = VerificationStatus.Unverified
            };
            db.LandlordProfiles.Add(landlord);
            await db.SaveChangesAsync(cancellationToken);
        }

        (string Area, long SuburbId, decimal Latitude, decimal Longitude, long TypeId, decimal Rent)[] fixtures =
        [
            ("Durban", 1, -29.858700m, 31.021800m, 1, 2200m),
            ("Umhlanga", 2, -29.726400m, 31.084400m, 4, 5400m),
            ("Pinetown", 3, -29.816700m, 30.866700m, 5, 3800m),
            ("Pietermaritzburg", 4, -29.617000m, 30.403000m, 10, 2600m),
            ("Johannesburg", 5, -26.192900m, 28.031600m, 7, 4800m),
            ("Soweto", 6, -26.238000m, 27.922000m, 2, 1800m),
            ("Pretoria", 7, -25.748000m, 28.238000m, 3, 2100m)
        ];
        var now = DateTimeOffset.UtcNow;
        foreach (var fixture in fixtures)
        {
            var title = $"DEMO: {fixture.Area} accommodation";
            if (await db.Properties.AnyAsync(x => x.LandlordProfileId == landlord.Id && x.Title == title, cancellationToken))
                continue;

            var address = new Address
            {
                SuburbId = fixture.SuburbId, LocalityText = fixture.Area,
                Latitude = fixture.Latitude, Longitude = fixture.Longitude,
                LocationAccuracy = LocationAccuracy.Approximate
            };
            db.Addresses.Add(address);
            await db.SaveChangesAsync(cancellationToken);
            var property = new Property
            {
                LandlordProfileId = landlord.Id, AddressId = address.Id,
                Title = title,
                Description = "Fictional development demonstration only. Not a real rental offer. No viewings or payments are accepted.",
                PublicLatitude = decimal.Round(fixture.Latitude, 2),
                PublicLongitude = decimal.Round(fixture.Longitude, 2),
                PublicLocationVisibility = LocationVisibility.Approximate,
                Status = ListingStatus.Published, PublishedAt = now, IsDemonstration = true
            };
            db.Properties.Add(property);
            await db.SaveChangesAsync(cancellationToken);
            db.RentalUnits.Add(new RentalUnit
            {
                PropertyId = property.Id, AccommodationTypeId = fixture.TypeId,
                UnitName = "Demo unit A", Description = "Fictional unit for local development.",
                MonthlyRent = fixture.Rent, DepositAmount = fixture.Rent,
                AdditionalMonthlyCharges = 150m, Bedrooms = 1, Bathrooms = 1, MaximumOccupants = 2,
                IsAvailable = true, AvailableFrom = now, LastAvailabilityConfirmedAt = now,
                Status = UnitStatus.Published
            });
            if (fixture.Area == "Durban")
                db.RentalUnits.Add(new RentalUnit
                {
                    PropertyId = property.Id, AccommodationTypeId = fixture.TypeId,
                    UnitName = "Demo unit B", Description = "Second fictional unit at the same property.",
                    MonthlyRent = 2500m, DepositAmount = 2500m, Bedrooms = 1, Bathrooms = 1,
                    MaximumOccupants = 2, IsAvailable = true, AvailableFrom = now,
                    LastAvailabilityConfirmedAt = now, Status = UnitStatus.Published
                });
            db.PropertyAmenities.Add(new PropertyAmenity { PropertyId = property.Id, AmenityId = 15 });
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
