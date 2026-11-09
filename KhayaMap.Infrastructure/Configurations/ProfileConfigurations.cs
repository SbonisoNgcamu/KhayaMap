using KhayaMap.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KhayaMap.Infrastructure.Configurations;

public sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> b)
    {
        b.Property(x => x.PhoneNumber).HasMaxLength(32);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        b.HasIndex(x => x.NormalizedEmail).HasDatabaseName("EmailIndex")
            .IsUnique().HasFilter("[NormalizedEmail] IS NOT NULL");
    }
}

public sealed class UserProfileConfiguration : IEntityTypeConfiguration<UserProfile>
{
    public void Configure(EntityTypeBuilder<UserProfile> b)
    {
        ConfigurationRules.Entity(b, "UserProfiles");
        b.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.FirstName).HasMaxLength(100).IsRequired();
        b.Property(x => x.LastName).HasMaxLength(100).IsRequired();
        b.Property(x => x.ProfileImageUrl).HasMaxLength(1024);
        b.HasOne<ApplicationUser>().WithOne().HasForeignKey<UserProfile>(x => x.UserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class LandlordProfileConfiguration : IEntityTypeConfiguration<LandlordProfile>
{
    public void Configure(EntityTypeBuilder<LandlordProfile> b)
    {
        ConfigurationRules.Entity(b, "LandlordProfiles");
        b.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.DisplayName).HasMaxLength(150).IsRequired();
        b.Property(x => x.ContactPhone).HasMaxLength(32);
        b.Property(x => x.Description).HasMaxLength(2000);
        ConfigurationRules.Enum(b, x => x.VerificationStatus);
        b.HasOne<ApplicationUser>().WithOne().HasForeignKey<LandlordProfile>(x => x.UserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
