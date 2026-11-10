using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Application.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using KhayaMap.Infrastructure.Storage;
using Microsoft.Extensions.Hosting;

namespace KhayaMap.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration,
        bool isDevelopment = false)
    {
        var connectionString = configuration.GetConnectionString("KhayaMap")
            ?? throw new InvalidOperationException("Configure ConnectionStrings:KhayaMap before starting the API.");
        var connection = new SqlConnectionStringBuilder(connectionString);
        if (connection.TrustServerCertificate)
            throw new InvalidOperationException("SQL Server certificate validation must not be bypassed.");
        if (connection.Encrypt.Equals(SqlConnectionEncryptOption.Optional) &&
            (!isDevelopment || !connection.DataSource.StartsWith("lpc:", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Optional SQL encryption is allowed only for explicit local shared-memory connections in Development.");
        services.AddDbContext<KhayaMapDbContext>(options => options.UseSqlServer(connectionString,
            sql => sql.CommandTimeout(15)));
        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 12;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.AllowedForNewUsers = true;
        }).AddRoles<IdentityRole>().AddEntityFrameworkStores<KhayaMapDbContext>();
        services.AddScoped<IAccountService, KhayaMap.Infrastructure.Identity.AccountService>();
        services.AddScoped<IDatabaseReadinessRepository, DatabaseReadinessRepository>();
        services.AddScoped<IDatabaseReadinessService, DatabaseReadinessService>();
        services.AddScoped<IDatabaseInitializer, DatabaseInitializer>();
        services.AddSingleton(new PublicListingVisibility(isDevelopment));
        services.AddScoped<IListingRepository, ListingRepository>();
        services.AddScoped<IListingService, ListingService>();
        services.AddScoped<IPropertyDetailsRepository, PropertyDetailsRepository>();
        services.AddScoped<IPropertyDetailsService, PropertyDetailsService>();
        services.AddSingleton(provider =>
        {
            var configuredRoot = configuration["PublicImages:RootPath"];
            var environment = provider.GetRequiredService<IHostEnvironment>();
            var root = string.IsNullOrWhiteSpace(configuredRoot)
                ? Path.Combine(environment.ContentRootPath, "App_Data", "listing-images") : configuredRoot;
            if (!Path.IsPathFullyQualified(root)) throw new InvalidOperationException("PublicImages:RootPath must be an absolute path.");
            var maximum = PublicImageStorageOptions.MaximumBytes;
            if (configuration["PublicImages:MaximumUploadBytes"] is { } configured && !int.TryParse(configured, out maximum))
                throw new InvalidOperationException("PublicImages:MaximumUploadBytes must be an integer.");
            if (maximum is < 1024 or > PublicImageStorageOptions.MaximumBytes)
                throw new InvalidOperationException("PublicImages:MaximumUploadBytes must be between 1024 and 6291456.");
            return new PublicImageStorageOptions(Path.GetFullPath(root)) { MaximumUploadBytes = maximum };
        });
        services.AddScoped<IFileStorageService, LocalFileStorageService>();
        services.AddScoped<ILandlordService, KhayaMap.Infrastructure.Listings.LandlordService>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IViewingRepository, ViewingRepository>();
        services.AddScoped<IViewingService, ViewingService>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<ICommunityRepository, CommunityRepository>();
        services.AddScoped<ICommunityService, CommunityService>();
        services.AddScoped<IAdminListingService, KhayaMap.Infrastructure.Listings.AdminListingService>();
        services.AddScoped<IAdminRepository, AdminRepository>();
        services.AddScoped<IAdminService, AdminService>();
        return services;
    }
}
