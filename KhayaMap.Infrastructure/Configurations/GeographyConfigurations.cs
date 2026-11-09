using KhayaMap.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KhayaMap.Infrastructure.Configurations;

public sealed class ProvinceConfiguration : IEntityTypeConfiguration<Province>
{
    public void Configure(EntityTypeBuilder<Province> b)
    {
        ConfigurationRules.Entity(b, "Provinces");
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Code).HasMaxLength(3).IsRequired();
        b.HasIndex(x => x.Name).IsUnique();
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class MunicipalityConfiguration : IEntityTypeConfiguration<Municipality>
{
    public void Configure(EntityTypeBuilder<Municipality> b)
    {
        ConfigurationRules.Entity(b, "Municipalities");
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.HasIndex(x => new { x.ProvinceId, x.Name }).IsUnique();
        b.HasOne<Province>().WithMany().HasForeignKey(x => x.ProvinceId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class SuburbConfiguration : IEntityTypeConfiguration<Suburb>
{
    public void Configure(EntityTypeBuilder<Suburb> b)
    {
        ConfigurationRules.Entity(b, "Suburbs");
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.HasIndex(x => new { x.MunicipalityId, x.Name }).IsUnique();
        b.HasOne<Municipality>().WithMany().HasForeignKey(x => x.MunicipalityId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class AddressConfiguration : IEntityTypeConfiguration<Address>
{
    public void Configure(EntityTypeBuilder<Address> b)
    {
        ConfigurationRules.Entity(b, "Addresses");
        b.Property(x => x.AddressLine1).HasMaxLength(200);
        b.Property(x => x.AddressLine2).HasMaxLength(200);
        b.Property(x => x.LocalityText).HasMaxLength(200).IsRequired();
        b.Property(x => x.PostalCode).HasMaxLength(10);
        b.Property(x => x.Latitude).HasPrecision(9, 6);
        b.Property(x => x.Longitude).HasPrecision(9, 6);
        ConfigurationRules.Enum(b, x => x.LocationAccuracy);
        b.ToTable(t => t.HasCheckConstraint("CK_Address_Coordinates",
            "[Latitude] BETWEEN -90 AND 90 AND [Longitude] BETWEEN -180 AND 180"));
        b.HasOne<Suburb>().WithMany().HasForeignKey(x => x.SuburbId).OnDelete(DeleteBehavior.NoAction);
    }
}
