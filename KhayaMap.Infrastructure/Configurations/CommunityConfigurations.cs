using KhayaMap.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KhayaMap.Infrastructure.Configurations;

public sealed class FavouriteConfiguration : IEntityTypeConfiguration<Favourite>
{
    public void Configure(EntityTypeBuilder<Favourite> b)
    {
        ConfigurationRules.Entity(b, "Favourites");
        b.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        ConfigurationRules.User(b, x => x.UserId);
        b.HasOne<RentalUnit>().WithMany().HasForeignKey(x => x.RentalUnitId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.UserId, x.RentalUnitId }).IsUnique();
    }
}

public sealed class ViewingRequestConfiguration : IEntityTypeConfiguration<ViewingRequest>
{
    public void Configure(EntityTypeBuilder<ViewingRequest> b)
    {
        ConfigurationRules.Entity(b, "ViewingRequests");
        b.Property(x => x.TenantUserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.TenantMessage).HasMaxLength(2000);
        b.Property(x => x.LandlordResponse).HasMaxLength(2000);
        ConfigurationRules.Enum(b, x => x.Status);
        ConfigurationRules.User(b, x => x.TenantUserId);
        b.HasOne<RentalUnit>().WithMany().HasForeignKey(x => x.RentalUnitId).OnDelete(DeleteBehavior.NoAction);
        b.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Viewing_PreferredTimes", "[PreferredEndTime] > [PreferredStartTime]");
            t.HasCheckConstraint("CK_Viewing_ConfirmedTimes",
                "([ConfirmedStartTime] IS NULL AND [ConfirmedEndTime] IS NULL) OR " +
                "([ConfirmedStartTime] IS NOT NULL AND [ConfirmedEndTime] IS NOT NULL AND [ConfirmedEndTime] > [ConfirmedStartTime])");
            t.HasCheckConstraint("CK_Viewing_ConfirmationRequired", "[Status] NOT IN (1,4) OR [ConfirmedStartTime] IS NOT NULL");
        });
        b.HasIndex(x => new { x.TenantUserId, x.Status, x.PreferredStartTime });
        b.HasIndex(x => new { x.RentalUnitId, x.Status, x.ConfirmedStartTime, x.ConfirmedEndTime });
    }
}

public sealed class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> b)
    {
        ConfigurationRules.Entity(b, "Reviews");
        b.Property(x => x.Comment).HasMaxLength(3000).IsRequired();
        ConfigurationRules.Enum(b, x => x.Status);
        b.ToTable(t => t.HasCheckConstraint("CK_Review_Rating", "[Rating] BETWEEN 1 AND 5"));
        b.HasOne<ViewingRequest>().WithOne().HasForeignKey<Review>(x => x.ViewingRequestId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.Status, x.CreatedAt });
    }
}

public sealed class ReviewResponseConfiguration : IEntityTypeConfiguration<ReviewResponse>
{
    public void Configure(EntityTypeBuilder<ReviewResponse> b)
    {
        ConfigurationRules.Entity(b, "ReviewResponses");
        b.Property(x => x.LandlordUserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.ResponseText).HasMaxLength(2000).IsRequired();
        ConfigurationRules.User(b, x => x.LandlordUserId);
        ConfigurationRules.Enum(b, x => x.Status);
        b.HasOne<Review>().WithOne().HasForeignKey<ReviewResponse>(x => x.ReviewId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class PropertyQuestionConfiguration : IEntityTypeConfiguration<PropertyQuestion>
{
    public void Configure(EntityTypeBuilder<PropertyQuestion> b)
    {
        ConfigurationRules.Entity(b, "PropertyQuestions");
        b.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.QuestionText).HasMaxLength(1500).IsRequired();
        ConfigurationRules.User(b, x => x.UserId);
        ConfigurationRules.Enum(b, x => x.Status);
        b.HasOne<Property>().WithMany().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.PropertyId, x.Status, x.CreatedAt });
    }
}

public sealed class PropertyAnswerConfiguration : IEntityTypeConfiguration<PropertyAnswer>
{
    public void Configure(EntityTypeBuilder<PropertyAnswer> b)
    {
        ConfigurationRules.Entity(b, "PropertyAnswers");
        b.Property(x => x.LandlordUserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.AnswerText).HasMaxLength(2000).IsRequired();
        ConfigurationRules.User(b, x => x.LandlordUserId);
        ConfigurationRules.Enum(b, x => x.Status);
        b.HasOne<PropertyQuestion>().WithOne().HasForeignKey<PropertyAnswer>(x => x.QuestionId).OnDelete(DeleteBehavior.NoAction);
    }
}
