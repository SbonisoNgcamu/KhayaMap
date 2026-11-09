using System.Linq.Expressions;
using KhayaMap.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KhayaMap.Infrastructure.Configurations;

internal static class ConfigurationRules
{
    public static void Entity<T>(EntityTypeBuilder<T> builder, string table) where T : Entity
    {
        builder.ToTable(table);
        builder.HasKey(x => x.Id);
        if (typeof(ConcurrentEntity).IsAssignableFrom(typeof(T)))
            builder.Property<byte[]>(nameof(ConcurrentEntity.RowVersion)).IsRowVersion();
        if (typeof(T).GetProperty("CreatedAt") is not null)
            builder.Property<DateTimeOffset>("CreatedAt").HasDefaultValueSql("SYSUTCDATETIME()");
        if (typeof(MutableEntity).IsAssignableFrom(typeof(T)))
            builder.Property<DateTimeOffset>("UpdatedAt").HasDefaultValueSql("SYSUTCDATETIME()");
    }

    public static void User<T>(EntityTypeBuilder<T> builder, Expression<Func<T, object?>> foreignKey)
        where T : class => builder.HasOne<ApplicationUser>().WithMany()
            .HasForeignKey(foreignKey).OnDelete(DeleteBehavior.NoAction);

    public static void Enum<T, TEnum>(EntityTypeBuilder<T> builder,
        Expression<Func<T, TEnum>> property) where T : class where TEnum : struct, Enum
    {
        var name = ((MemberExpression)property.Body).Member.Name;
        builder.Property(property).HasConversion<int>();
        var values = string.Join(",", System.Enum.GetValues<TEnum>().Select(x => Convert.ToInt32(x)));
        builder.ToTable(table => table.HasCheckConstraint($"CK_{typeof(T).Name}_{name}", $"[{name}] IN ({values})"));
    }
}
