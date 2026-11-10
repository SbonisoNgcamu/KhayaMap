using System.Security.Claims;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Identity;

public sealed class AccountService(KhayaMapDbContext db, UserManager<ApplicationUser> users,
    IUserClaimsPrincipalFactory<ApplicationUser> principals) : IAccountService
{
    public async Task<bool> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        try { return await RegisterCoreAsync(request, cancellationToken); }
        catch (DbUpdateException exception) when (exception.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        { return false; }
    }

    private async Task<bool> RegisterCoreAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.AccountType) || string.IsNullOrWhiteSpace(request.FirstName)
            || string.IsNullOrWhiteSpace(request.LastName)) return false;
        var role = request.AccountType == RegistrationAccountType.Landlord ? "Landlord" : "Tenant";
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var email = request.Email.Trim();
        var user = new ApplicationUser { UserName = email, Email = email };
        // Identity validates and hashes passwords; an existing address has the same public failure as other failures.
        if (!(await users.CreateAsync(user, request.Password)).Succeeded) return false;
        if (!(await users.AddToRoleAsync(user, role)).Succeeded) return false;
        db.UserProfiles.Add(new UserProfile
        {
            UserId = user.Id, FirstName = request.FirstName.Trim(), LastName = request.LastName.Trim()
        });
        if (role == "Landlord") db.LandlordProfiles.Add(new LandlordProfile
        {
            UserId = user.Id, DisplayName = request.FirstName.Trim() + " " + request.LastName.Trim()
        });
        // DisplayName has a smaller limit than the combined name fields.
        foreach (var entry in db.ChangeTracker.Entries<LandlordProfile>().Where(x => x.State == EntityState.Added))
            entry.Entity.DisplayName = entry.Entity.DisplayName[..Math.Min(150, entry.Entity.DisplayName.Length)];
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<ClaimsPrincipal?> AuthenticateAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            // Perform a password hash check even when the address does not exist.
            _ = users.PasswordHasher.VerifyHashedPassword(new ApplicationUser(), DummyPasswordHash.Value, request.Password);
            return null;
        }
        if (await users.IsLockedOutAsync(user) || user.TwoFactorEnabled) return null;
        if (!await users.CheckPasswordAsync(user, request.Password))
        {
            await users.AccessFailedAsync(user);
            return null;
        }
        if (!(await users.ResetAccessFailedCountAsync(user)).Succeeded) return null;
        return await principals.CreateAsync(user);
    }

    private static readonly Lazy<string> DummyPasswordHash = new(() =>
        new PasswordHasher<ApplicationUser>().HashPassword(new ApplicationUser(), Guid.NewGuid().ToString("N")));

    public async Task<ClaimsPrincipal?> ValidateAsync(ClaimsPrincipal principal)
    {
        var user = await users.GetUserAsync(principal);
        if (user is null || await users.IsLockedOutAsync(user)) return null;
        var stampType = users.Options.ClaimsIdentity.SecurityStampClaimType;
        if (principal.FindFirstValue(stampType) != await users.GetSecurityStampAsync(user)) return null;
        // Always rebuild roles from Identity, including after an administrator changes an assignment.
        return await principals.CreateAsync(user);
    }

    public async Task<AccountResponse?> GetAsync(string userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null) return null;
        var profile = await db.UserProfiles.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        var landlord = await db.LandlordProfiles.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        return new AccountResponse(user.Id, user.Email!, profile?.FirstName ?? "", profile?.LastName ?? "",
            user.PhoneNumber, (await users.GetRolesAsync(user)).ToArray(),
            profile is null ? "" : Convert.ToBase64String(profile.RowVersion),
            landlord is null ? null : new LandlordAccountResponse(landlord.DisplayName, landlord.Description,
                landlord.ContactPhone, landlord.VerificationStatus.ToString(), Convert.ToBase64String(landlord.RowVersion)));
    }

    public async Task<AccountUpdateResult> UpdateAsync(string userId, UpdateProfileRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.FirstName) || string.IsNullOrWhiteSpace(request.LastName))
            return AccountUpdateResult.Invalid;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var user = await users.FindByIdAsync(userId);
        if (user is null) return AccountUpdateResult.NotFound;
        var profile = await db.UserProfiles.SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        var landlord = await db.LandlordProfiles.SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        // Seeded administrators may not yet have a personal profile.
        if (profile is null)
        {
            if (request.Version != "new") return AccountUpdateResult.Conflict;
            profile = new UserProfile { UserId = userId };
            db.UserProfiles.Add(profile);
        }
        else if (!Matches(profile.RowVersion, request.Version)) return AccountUpdateResult.Conflict;
        if (landlord is not null)
        {
            if (string.IsNullOrWhiteSpace(request.LandlordDisplayName)) return AccountUpdateResult.Invalid;
            if (!Matches(landlord.RowVersion, request.LandlordVersion)) return AccountUpdateResult.Conflict;
            var verificationDetailsChanged = landlord.DisplayName != request.LandlordDisplayName.Trim() ||
                landlord.Description != TrimOrNull(request.LandlordDescription) || landlord.ContactPhone != TrimOrNull(request.LandlordContactPhone);
            if (verificationDetailsChanged && landlord.VerificationStatus is VerificationStatus.Pending or VerificationStatus.Verified)
            {
                // A badge/queued decision applies to the checked profile, not to later replacement details.
                landlord.VerificationStatus = VerificationStatus.Unverified;
                var requests = await db.LandlordVerificationRequests.Where(x => x.LandlordProfileId == landlord.Id &&
                    (x.Status == VerificationStatus.Pending || x.Status == VerificationStatus.Verified)).ToListAsync(cancellationToken);
                foreach (var verification in requests)
                {
                    verification.Status = VerificationStatus.Unverified; verification.ReviewedAt = DateTimeOffset.UtcNow;
                    verification.ReviewedByUserId = null; verification.RejectionReason = "Landlord profile details changed. Request independent verification again.";
                }
                db.AuditLogs.Add(new AuditLog { ActorUserId = userId, Action = "VerificationResetByProfileChange", EntityType = "LandlordProfile", EntityId = landlord.Id.ToString() });
            }
            landlord.DisplayName = request.LandlordDisplayName.Trim();
            landlord.Description = TrimOrNull(request.LandlordDescription);
            landlord.ContactPhone = TrimOrNull(request.LandlordContactPhone);
        }
        profile.FirstName = request.FirstName.Trim();
        profile.LastName = request.LastName.Trim();
        // Mark the profile modified even if only the phone changed so its rowversion covers the entire form.
        if (db.Entry(profile).State != EntityState.Added) db.Entry(profile).Property(x => x.FirstName).IsModified = true;
        user.PhoneNumber = TrimOrNull(request.PhoneNumber);
        user.PhoneNumberConfirmed = false;
        try
        {
            if (!(await users.UpdateAsync(user)).Succeeded) return AccountUpdateResult.Conflict;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return AccountUpdateResult.Updated;
        }
        catch (DbUpdateConcurrencyException) { return AccountUpdateResult.Conflict; }
        catch (DbUpdateException exception) when (exception.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        { return AccountUpdateResult.Conflict; }
    }

    public async Task RevokeAsync(string userId)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is not null && !(await users.UpdateSecurityStampAsync(user)).Succeeded)
            throw new InvalidOperationException("Session revocation could not be saved.");
    }

    private static bool Matches(byte[] version, string? supplied) => Convert.ToBase64String(version) == supplied;
    private static string? TrimOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
