using KhayaMap.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KhayaMap.Infrastructure.Configurations;

public sealed class ListingReportConfiguration : IEntityTypeConfiguration<ListingReport>
{
    public void Configure(EntityTypeBuilder<ListingReport> b)
    {
        ConfigurationRules.Entity(b, "ListingReports");
        b.Property(x => x.ReportedByUserId).HasMaxLength(450);
        b.Property(x => x.ResolvedByUserId).HasMaxLength(450);
        b.Property(x => x.Description).HasMaxLength(3000).IsRequired();
        ConfigurationRules.User(b, x => x.ReportedByUserId);
        ConfigurationRules.User(b, x => x.ResolvedByUserId);
        ConfigurationRules.Enum(b, x => x.Reason);
        ConfigurationRules.Enum(b, x => x.Status);
        b.HasOne<Property>().WithMany().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.Status, x.CreatedAt });
    }
}

public sealed class LandlordVerificationRequestConfiguration : IEntityTypeConfiguration<LandlordVerificationRequest>
{
    public void Configure(EntityTypeBuilder<LandlordVerificationRequest> b)
    {
        ConfigurationRules.Entity(b, "LandlordVerificationRequests");
        b.Property(x => x.ReviewedByUserId).HasMaxLength(450);
        b.Property(x => x.RejectionReason).HasMaxLength(2000);
        b.Property(x => x.SubmittedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        ConfigurationRules.User(b, x => x.ReviewedByUserId);
        ConfigurationRules.Enum(b, x => x.Status);
        b.HasOne<LandlordProfile>().WithMany().HasForeignKey(x => x.LandlordProfileId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => x.LandlordProfileId).IsUnique().HasFilter("[Status] = 1");
        b.HasIndex(x => new { x.Status, x.SubmittedAt });
    }
}

public sealed class ListingModerationHistoryConfiguration : IEntityTypeConfiguration<ListingModerationHistory>
{
    public void Configure(EntityTypeBuilder<ListingModerationHistory> b)
    {
        ConfigurationRules.Entity(b, "ListingModerationHistory");
        b.Property(x => x.ActionByUserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(2000).IsRequired();
        ConfigurationRules.User(b, x => x.ActionByUserId);
        ConfigurationRules.Enum(b, x => x.PreviousStatus);
        ConfigurationRules.Enum(b, x => x.NewStatus);
        b.HasOne<Property>().WithMany().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.PropertyId, x.CreatedAt });
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        ConfigurationRules.Entity(b, "AuditLogs");
        b.Property(x => x.ActorUserId).HasMaxLength(450);
        b.Property(x => x.Action).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntityType).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntityId).HasMaxLength(100).IsRequired();
        b.Property(x => x.MetadataJson).HasMaxLength(4000);
        b.Property(x => x.Timestamp).HasDefaultValueSql("SYSUTCDATETIME()");
        b.ToTable(t => t.HasCheckConstraint("CK_AuditLog_Metadata", "[MetadataJson] IS NULL OR ISJSON([MetadataJson]) = 1"));
        ConfigurationRules.User(b, x => x.ActorUserId);
        b.HasIndex(x => new { x.EntityType, x.EntityId, x.Timestamp });
        b.HasIndex(x => x.Timestamp);
    }
}

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        ConfigurationRules.Entity(b, "Notifications");
        b.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Message).HasMaxLength(2000).IsRequired();
        b.Property(x => x.RelatedEntityType).HasMaxLength(100);
        b.Property(x => x.RelatedEntityId).HasMaxLength(100);
        ConfigurationRules.Enum(b, x => x.Type);
        ConfigurationRules.User(b, x => x.UserId);
        b.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAt });
    }
}
