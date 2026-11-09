using KhayaMap.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KhayaMap.Infrastructure.Configurations;

public sealed class PropertyImageConfiguration : IEntityTypeConfiguration<PropertyImage>
{
    public void Configure(EntityTypeBuilder<PropertyImage> b)
    {
        ConfigurationRules.Entity(b, "PropertyImages");
        b.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
        b.Property(x => x.AltText).HasMaxLength(250).IsRequired();
        b.ToTable(t => t.HasCheckConstraint("CK_PropertyImage_Order", "[DisplayOrder] >= 0"));
        b.HasIndex(x => new { x.PropertyId, x.DisplayOrder }).IsUnique();
        b.HasIndex(x => x.PropertyId).IsUnique().HasFilter("[IsCoverImage] = 1");
        b.HasOne<Property>().WithMany().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class RentalUnitImageConfiguration : IEntityTypeConfiguration<RentalUnitImage>
{
    public void Configure(EntityTypeBuilder<RentalUnitImage> b)
    {
        ConfigurationRules.Entity(b, "RentalUnitImages");
        b.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
        b.Property(x => x.AltText).HasMaxLength(250).IsRequired();
        b.ToTable(t => t.HasCheckConstraint("CK_RentalUnitImage_Order", "[DisplayOrder] >= 0"));
        b.HasIndex(x => new { x.RentalUnitId, x.DisplayOrder }).IsUnique();
        b.HasIndex(x => x.RentalUnitId).IsUnique().HasFilter("[IsCoverImage] = 1");
        b.HasOne<RentalUnit>().WithMany().HasForeignKey(x => x.RentalUnitId).OnDelete(DeleteBehavior.NoAction);
    }
}
