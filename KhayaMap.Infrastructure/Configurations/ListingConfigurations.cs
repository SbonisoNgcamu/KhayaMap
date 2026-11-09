using KhayaMap.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KhayaMap.Infrastructure.Configurations;

public sealed class PropertyConfiguration : IEntityTypeConfiguration<Property>
{
    public void Configure(EntityTypeBuilder<Property> b)
    {
        ConfigurationRules.Entity(b, "Properties");
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Description).HasMaxLength(6000).IsRequired();
        b.Property(x => x.PublicLatitude).HasPrecision(9, 6);
        b.Property(x => x.PublicLongitude).HasPrecision(9, 6);
        ConfigurationRules.Enum(b, x => x.Status);
        ConfigurationRules.Enum(b, x => x.PublicLocationVisibility);
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Property_PublicCoordinates",
                "[PublicLatitude] BETWEEN -90 AND 90 AND [PublicLongitude] BETWEEN -180 AND 180");
            t.HasCheckConstraint("CK_Property_PublishedAt", "[Status] <> 2 OR [PublishedAt] IS NOT NULL");
        });
        b.HasOne<LandlordProfile>().WithMany().HasForeignKey(x => x.LandlordProfileId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Address>().WithOne().HasForeignKey<Property>(x => x.AddressId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.Status, x.PublicLatitude, x.PublicLongitude });
        b.HasIndex(x => new { x.LandlordProfileId, x.Status });
    }
}

public sealed class RentalUnitConfiguration : IEntityTypeConfiguration<RentalUnit>
{
    public void Configure(EntityTypeBuilder<RentalUnit> b)
    {
        ConfigurationRules.Entity(b, "RentalUnits");
        b.Property(x => x.UnitName).HasMaxLength(150).IsRequired();
        b.Property(x => x.Description).HasMaxLength(4000).IsRequired();
        b.Property(x => x.MonthlyRent).HasPrecision(18, 2);
        b.Property(x => x.DepositAmount).HasPrecision(18, 2);
        b.Property(x => x.AdditionalMonthlyCharges).HasPrecision(18, 2);
        ConfigurationRules.Enum(b, x => x.Status);
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_RentalUnit_Costs",
                "[MonthlyRent] > 0 AND [DepositAmount] >= 0 AND [AdditionalMonthlyCharges] >= 0");
            t.HasCheckConstraint("CK_RentalUnit_Occupancy",
                "[Bedrooms] >= 0 AND [Bathrooms] >= 0 AND [MaximumOccupants] > 0");
        });
        b.HasOne<Property>().WithMany().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<AccommodationType>().WithMany().HasForeignKey(x => x.AccommodationTypeId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.PropertyId, x.UnitName }).IsUnique();
        b.HasIndex(x => new { x.Status, x.IsAvailable, x.MonthlyRent });
        b.HasIndex(x => new { x.AccommodationTypeId, x.Status, x.IsAvailable, x.MonthlyRent });
    }
}

public sealed class AccommodationTypeConfiguration : IEntityTypeConfiguration<AccommodationType>
{
    public void Configure(EntityTypeBuilder<AccommodationType> b)
    {
        ConfigurationRules.Entity(b, "AccommodationTypes");
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Description).HasMaxLength(500).IsRequired();
        b.HasIndex(x => x.Name).IsUnique();
    }
}

public sealed class AmenityConfiguration : IEntityTypeConfiguration<Amenity>
{
    public void Configure(EntityTypeBuilder<Amenity> b)
    {
        ConfigurationRules.Entity(b, "Amenities");
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.IconName).HasMaxLength(64).IsRequired();
        ConfigurationRules.Enum(b, x => x.Category);
        b.HasIndex(x => x.Name).IsUnique();
    }
}

public sealed class PropertyAmenityConfiguration : IEntityTypeConfiguration<PropertyAmenity>
{
    public void Configure(EntityTypeBuilder<PropertyAmenity> b)
    {
        b.ToTable("PropertyAmenities");
        b.HasKey(x => new { x.PropertyId, x.AmenityId });
        b.HasOne<Property>().WithMany().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Amenity>().WithMany().HasForeignKey(x => x.AmenityId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class RentalUnitAmenityConfiguration : IEntityTypeConfiguration<RentalUnitAmenity>
{
    public void Configure(EntityTypeBuilder<RentalUnitAmenity> b)
    {
        b.ToTable("RentalUnitAmenities");
        b.HasKey(x => new { x.RentalUnitId, x.AmenityId });
        b.HasOne<RentalUnit>().WithMany().HasForeignKey(x => x.RentalUnitId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Amenity>().WithMany().HasForeignKey(x => x.AmenityId).OnDelete(DeleteBehavior.NoAction);
    }
}
