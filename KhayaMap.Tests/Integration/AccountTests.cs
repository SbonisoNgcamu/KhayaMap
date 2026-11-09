using System.Security.Claims;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KhayaMap.Tests.Integration;

[Collection("SqlServer")]
public sealed class AccountTests(SqlServerFixture fixture)
{
    private const string Password = "Test-Only-Password42!";
    private static RegisterRequest Request(RegistrationAccountType type = RegistrationAccountType.Tenant) => new()
    {
        Email = $"account-{Guid.NewGuid():N}@example.invalid", Password = Password,
        FirstName = "Lerato", LastName = "Mokoena", AccountType = type
    };

    [Theory]
    [InlineData(RegistrationAccountType.Tenant, "Tenant")]
    [InlineData(RegistrationAccountType.Landlord, "Landlord")]
    public async Task Registration_hashes_password_and_creates_only_the_selected_role_and_profiles(RegistrationAccountType type, string role)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountService>();
        var request = Request(type);
        Assert.True(await accounts.RegisterAsync(request, default));
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByEmailAsync(request.Email))!;
        Assert.NotEqual(Password, user.PasswordHash);
        Assert.True(await users.CheckPasswordAsync(user, Password));
        Assert.Equal(new[] { role }, await users.GetRolesAsync(user));
        var profile = (await accounts.GetAsync(user.Id, default))!;
        Assert.Equal("Lerato", profile.FirstName);
        Assert.NotEmpty(profile.Version);
        if (type == RegistrationAccountType.Landlord)
        {
            Assert.NotNull(profile.Landlord);
            Assert.Equal("Unverified", profile.Landlord.VerificationStatus);
        }
        else Assert.Null(profile.Landlord);
    }

    [Fact]
    public async Task Invalid_roles_weak_passwords_and_duplicate_email_cannot_create_partial_accounts()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountService>();
        var db = scope.ServiceProvider.GetRequiredService<KhayaMapDbContext>();
        var invalid = Request((RegistrationAccountType)2);
        Assert.False(await accounts.RegisterAsync(invalid, default));
        Assert.False(await db.Users.AnyAsync(x => x.Email == invalid.Email));
        var weak = Request(); weak.Password = "weak";
        Assert.False(await accounts.RegisterAsync(weak, default));
        Assert.False(await db.Users.AnyAsync(x => x.Email == weak.Email));
        var request = Request();
        Assert.True(await accounts.RegisterAsync(request, default));
        request.Email = request.Email.ToUpperInvariant();
        Assert.False(await accounts.RegisterAsync(request, default));
        Assert.Equal(1, await db.Users.CountAsync(x => x.NormalizedEmail == request.Email));
        Assert.False(await db.UserRoles.Join(db.Users.Where(x => x.NormalizedEmail == request.Email), x => x.UserId,
            x => x.Id, (r, u) => r).Join(db.Roles.Where(x => x.Name == "Administrator"), x => x.RoleId, x => x.Id, (r, role) => r).AnyAsync());
    }

    [Fact]
    public async Task Five_bad_passwords_lock_the_account_and_correct_password_does_not_bypass_lockout()
    {
        var request = Request();
        await using (var scope = fixture.Services.CreateAsyncScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<IAccountService>().RegisterAsync(request, default));
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await using var scope = fixture.Services.CreateAsyncScope();
            Assert.Null(await scope.ServiceProvider.GetRequiredService<IAccountService>().AuthenticateAsync(
                new LoginRequest { Email = request.Email, Password = "Wrong-Password42!" }, default));
        }
        await using var final = fixture.Services.CreateAsyncScope();
        var accounts = final.ServiceProvider.GetRequiredService<IAccountService>();
        Assert.Null(await accounts.AuthenticateAsync(request, default));
        var users = final.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True(await users.IsLockedOutAsync((await users.FindByEmailAsync(request.Email))!));
    }

    [Fact]
    public async Task Successful_login_resets_failures_and_revocation_invalidates_existing_principals()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountService>();
        var request = Request();
        Assert.True(await accounts.RegisterAsync(request, default));
        Assert.Null(await accounts.AuthenticateAsync(new() { Email = request.Email, Password = "wrong" }, default));
        request.Email = request.Email.ToUpperInvariant();
        var principal = await accounts.AuthenticateAsync(request, default);
        Assert.NotNull(principal);
        Assert.NotNull(await accounts.ValidateAsync(principal));
        var id = principal.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(id))!;
        Assert.Equal(0, user.AccessFailedCount);
        await accounts.RevokeAsync(id);
        Assert.Null(await accounts.ValidateAsync(principal));
        Assert.NotNull(await accounts.AuthenticateAsync(request, default));
    }

    [Fact]
    public async Task Authorization_reloads_current_roles_instead_of_trusting_old_token_roles()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountService>();
        var request = Request(RegistrationAccountType.Landlord);
        Assert.True(await accounts.RegisterAsync(request, default));
        var principal = (await accounts.AuthenticateAsync(request, default))!;
        Assert.True(principal.IsInRole("Landlord"));
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.GetUserAsync(principal))!;
        Assert.True((await users.RemoveFromRoleAsync(user, "Landlord")).Succeeded);
        Assert.False((await accounts.ValidateAsync(principal))!.IsInRole("Landlord"));
        Assert.True(principal.IsInRole("Landlord")); // The original signed ticket really was stale.
    }

    [Fact]
    public async Task Profile_updates_are_isolated_and_reject_stale_versions_without_changing_verification()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountService>();
        var one = Request(RegistrationAccountType.Landlord); var two = Request();
        Assert.True(await accounts.RegisterAsync(one, default)); Assert.True(await accounts.RegisterAsync(two, default));
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var id = (await users.FindByEmailAsync(one.Email))!.Id;
        var otherId = (await users.FindByEmailAsync(two.Email))!.Id;
        var original = (await accounts.GetAsync(id, default))!;
        var edit = Edit(original); edit.FirstName = "Updated"; edit.LandlordDisplayName = "Lerato's homes";
        edit.LandlordDescription = "<script>alert('stored text')</script>";
        Assert.Equal(AccountUpdateResult.Updated, await accounts.UpdateAsync(id, edit, default));
        var updated = (await accounts.GetAsync(id, default))!;
        Assert.Equal("Updated", updated.FirstName); Assert.Equal("Unverified", updated.Landlord!.VerificationStatus);
        Assert.Equal("Lerato", (await accounts.GetAsync(otherId, default))!.FirstName);
        Assert.Equal(AccountUpdateResult.Conflict, await accounts.UpdateAsync(id, edit, default));
        Assert.Equal(AccountUpdateResult.Conflict, await accounts.UpdateAsync(otherId, Edit(updated), default));
    }

    [Fact]
    public async Task Seeded_accounts_can_create_a_missing_personal_profile_without_changing_their_roles()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"seeded-{Guid.NewGuid():N}@example.invalid";
        var user = new ApplicationUser { UserName = email, Email = email };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, "Administrator")).Succeeded);
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountService>();
        Assert.Empty((await accounts.GetAsync(user.Id, default))!.Version);
        var edit = new UpdateProfileRequest { FirstName = "Admin", LastName = "Profile", Version = "new" };
        Assert.Equal(AccountUpdateResult.Updated, await accounts.UpdateAsync(user.Id, edit, default));
        var profile = (await accounts.GetAsync(user.Id, default))!;
        Assert.Equal("Admin", profile.FirstName);
        Assert.NotEmpty(profile.Version);
        Assert.Equal(new[] { "Administrator" }, profile.Roles);
    }

    [Fact]
    public async Task Demo_landlord_stays_locked_and_unverified()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountService>();
        Assert.Null(await accounts.AuthenticateAsync(new() { Email = "demo-landlord@example.invalid", Password = Password }, default));
        var demo = (await accounts.GetAsync("khayamap-development-demo-landlord", default))!;
        Assert.Equal("Unverified", demo.Landlord!.VerificationStatus);
    }

    private static UpdateProfileRequest Edit(AccountResponse profile) => new()
    {
        FirstName = profile.FirstName, LastName = profile.LastName, PhoneNumber = profile.PhoneNumber,
        Version = profile.Version, LandlordVersion = profile.Landlord?.Version,
        LandlordDisplayName = profile.Landlord?.DisplayName, LandlordDescription = profile.Landlord?.Description,
        LandlordContactPhone = profile.Landlord?.ContactPhone
    };
}
