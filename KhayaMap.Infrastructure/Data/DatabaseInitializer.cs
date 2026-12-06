using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KhayaMap.Infrastructure.Data;

public sealed class DatabaseInitializer(
    KhayaMapDbContext db,
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole> roles,
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<DatabaseInitializer> logger) : IDatabaseInitializer
{
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        var includeDemo = ReadFlag("DevelopmentSeed:IncludeDemoListings");
        var developmentAdmin = ReadFlag("DevelopmentSeed:Admin:Enabled");
        var productionAdmin = ReadFlag("AdminSeed:Enabled");
        if (productionAdmin && !environment.IsProduction())
            throw new InvalidOperationException("Production admin bootstrap requires Production.");
        var includeAdmin = developmentAdmin || productionAdmin;
        if ((includeDemo || developmentAdmin) && !environment.IsDevelopment())
            throw new InvalidOperationException("Development seeding is permitted only in Development.");

        var adminEmail = configuration[productionAdmin ? "AdminSeed:Email" : "DevelopmentSeed:Admin:Email"];
        var adminPassword = configuration[productionAdmin ? "AdminSeed:Password" : "DevelopmentSeed:Admin:Password"];
        if (includeAdmin && (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword)))
            throw new InvalidOperationException("Enabled admin seeding requires an email and password from secrets or environment configuration.");

        await db.Database.MigrateAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var role in new[] { "Tenant", "Landlord", "Administrator" })
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await roles.RoleExistsAsync(role))
                EnsureSucceeded(await roles.CreateAsync(new IdentityRole(role)));
        }

        if (includeDemo)
            await DevelopmentDemoSeed.SeedAsync(db, users, cancellationToken);

        if (includeAdmin)
        {
            var existing = await users.FindByEmailAsync(adminEmail!);
            if (existing is null)
            {
                if (productionAdmin && (await users.GetUsersInRoleAsync("Administrator")).Count != 0)
                    throw new InvalidOperationException("Production bootstrap is limited to the first administrator.");
                var admin = new ApplicationUser { UserName = adminEmail, Email = adminEmail };
                EnsureSucceeded(await users.CreateAsync(admin, adminPassword!));
                EnsureSucceeded(await users.AddToRoleAsync(admin, "Administrator"));
            }
            else if (!await users.IsInRoleAsync(existing, "Administrator"))
            {
                throw new InvalidOperationException("Admin seeding will not elevate an existing ordinary account.");
            }
        }

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Database initialized. Reference data and roles are ready. Demo listings enabled: {IncludeDemo}.", includeDemo);
    }

    private bool ReadFlag(string key)
    {
        var value = configuration[key];
        if (value is null) return false;
        return bool.TryParse(value, out var enabled) ? enabled
            : throw new InvalidOperationException($"{key} must be true or false.");
    }

    internal static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException("Identity seed failed: " + string.Join(", ", result.Errors.Select(x => x.Code)));
    }
}
