using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Data;

internal static class ReferenceDataSeed
{
    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<Province>().HasData(
            new Province { Id = 1, Name = "KwaZulu-Natal", Code = "KZN" },
            new Province { Id = 2, Name = "Gauteng", Code = "GP" },
            new Province { Id = 3, Name = "Western Cape", Code = "WC" },
            new Province { Id = 4, Name = "Eastern Cape", Code = "EC" },
            new Province { Id = 5, Name = "Free State", Code = "FS" },
            new Province { Id = 6, Name = "Limpopo", Code = "LP" },
            new Province { Id = 7, Name = "Mpumalanga", Code = "MP" },
            new Province { Id = 8, Name = "Northern Cape", Code = "NC" },
            new Province { Id = 9, Name = "North West", Code = "NW" });
        builder.Entity<Municipality>().HasData(
            new Municipality { Id = 1, ProvinceId = 1, Name = "eThekwini" },
            new Municipality { Id = 2, ProvinceId = 1, Name = "Msunduzi" },
            new Municipality { Id = 3, ProvinceId = 2, Name = "City of Johannesburg" },
            new Municipality { Id = 4, ProvinceId = 2, Name = "City of Tshwane" });
        builder.Entity<Suburb>().HasData(
            new Suburb { Id = 1, MunicipalityId = 1, Name = "Durban Central" },
            new Suburb { Id = 2, MunicipalityId = 1, Name = "Umhlanga" },
            new Suburb { Id = 3, MunicipalityId = 1, Name = "Pinetown" },
            new Suburb { Id = 4, MunicipalityId = 2, Name = "Scottsville" },
            new Suburb { Id = 5, MunicipalityId = 3, Name = "Braamfontein" },
            new Suburb { Id = 6, MunicipalityId = 3, Name = "Orlando East" },
            new Suburb { Id = 7, MunicipalityId = 4, Name = "Hatfield" });

        string[] types = ["Back Room", "Single Room", "Shared Room", "Bachelor", "Cottage",
            "Granny Flat", "Apartment", "Townhouse", "House", "Student Accommodation"];
        builder.Entity<AccommodationType>().HasData(types.Select((name, index) =>
            new AccommodationType { Id = index + 1, Name = name, Description = name, IsActive = true }));

        (string Name, string Icon, AmenityCategory Category)[] amenities =
        [
            ("Wi-Fi", "wifi", AmenityCategory.Connectivity),
            ("Parking", "car-front", AmenityCategory.Facilities),
            ("Security Gate", "shield-lock", AmenityCategory.Security),
            ("CCTV", "camera-video", AmenityCategory.Security),
            ("Water Included", "droplet", AmenityCategory.Utilities),
            ("Electricity Included", "lightning", AmenityCategory.Utilities),
            ("Prepaid Electricity", "lightning-charge", AmenityCategory.Utilities),
            ("Private Bathroom", "door-closed", AmenityCategory.Facilities),
            ("Shared Bathroom", "people", AmenityCategory.Facilities),
            ("Kitchen", "cup-hot", AmenityCategory.Facilities),
            ("Hot Water", "thermometer-half", AmenityCategory.Utilities),
            ("Furnished", "lamp", AmenityCategory.Facilities),
            ("Laundry", "basket", AmenityCategory.Facilities),
            ("Pet Friendly", "heart", AmenityCategory.Lifestyle),
            ("Near Public Transport", "bus-front", AmenityCategory.Accessibility)
        ];
        builder.Entity<Amenity>().HasData(amenities.Select((item, index) => new Amenity
        {
            Id = index + 1, Name = item.Name, IconName = item.Icon, Category = item.Category, IsActive = true
        }));
    }
}
