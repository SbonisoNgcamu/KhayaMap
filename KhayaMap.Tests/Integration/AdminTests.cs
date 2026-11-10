using System.Security.Claims;
using System.Text.Json;
using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using KhayaMap.Tests.Unit;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KhayaMap.Tests.Integration;

[Collection("SqlServer")]
public sealed class AdminTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Approval_publishes_valid_units_with_history_and_notification_and_stale_decisions_do_not_partially_save()
    {
        await using var s = await Session.CreateAsync(fixture); var id = await s.ReadyPropertyAsync();
        Assert.Null(await s.Public.GetAsync(id, new(), default));
        var before = (await s.Admin.PropertyAsync(s.Moderator, id, default))!;
        await s.DecideAsync(id, ListingAdminDecision.Approve);
        Assert.NotNull(await s.Public.GetAsync(id, new(), default));
        Assert.All(await s.Db.RentalUnits.Where(x => x.PropertyId == id).ToListAsync(), x => Assert.Equal(UnitStatus.Published, x.Status));
        var notifications = await s.Db.Notifications.CountAsync(x => x.UserId == s.Landlord);
        await Failure(409, () => s.Admin.ModeratePropertyAsync(s.Moderator, id, new() { Version = before.Property.Info.Version, Decision = ListingAdminDecision.Suspend, Reason = Session.Reason }, default));
        Assert.Equal(notifications, await s.Db.Notifications.CountAsync(x => x.UserId == s.Landlord));
        Assert.Equal(2, await s.Db.ListingModerationHistory.CountAsync(x => x.PropertyId == id));
        await s.DecideAsync(id, ListingAdminDecision.Suspend); Assert.Null(await s.Public.GetAsync(id, new(), default));
        await s.DecideAsync(id, ListingAdminDecision.ReturnToDraft);
        Assert.Equal("Draft", (await s.Admin.PropertyAsync(s.Moderator, id, default))!.Property.Status);
    }
    [Fact]
    public async Task Approval_rechecks_cover_storage_and_blocks_self_approval_and_ordinary_accounts()
    {
        await using var s = await Session.CreateAsync(fixture); var id = await s.ReadyPropertyAsync();
        await Failure(403, () => s.Admin.DashboardAsync(s.Tenant, default));
        await Failure(403, () => s.Admin.AuditAsync(s.Tenant, new(), default));
        await s.GrantAdminAsync(s.Landlord);
        var p = (await s.Admin.PropertyAsync(s.Moderator, id, default))!;
        await Failure(403, () => s.Admin.ModeratePropertyAsync(s.Landlord, id, new() { Version = p.Property.Info.Version, Decision = ListingAdminDecision.Approve, Reason = Session.Reason }, default));
        var key = await s.Db.PropertyImages.Where(x => x.PropertyId == id && x.IsCoverImage).Select(x => x.StorageKey).SingleAsync();
        await s.Provider.GetRequiredService<IFileStorageService>().DeleteImageAsync(key, default);
        await Failure(409, () => s.DecideAsync(id, ListingAdminDecision.Approve));
        Assert.Equal(ListingStatus.PendingApproval, (await s.Db.Properties.AsNoTracking().SingleAsync(x => x.Id == id)).Status);
    }
    [Fact]
    public async Task Admin_editor_reuses_upload_location_and_content_rules_without_expanding_landlord_ownership()
    {
        await using var s = await Session.CreateAsync(fixture);
        var landlordId = await s.Db.LandlordProfiles.Where(x => x.UserId == s.Landlord).Select(x => x.Id).SingleAsync();
        var id = await s.Admin.CreatePropertyAsync(s.Moderator, new() { LandlordProfileId = landlordId, Title = s.Tag + " admin draft", Description = "A clearly described administrative test property." }, default); s.Properties.Add(id);
        Assert.NotNull(await s.Editor.GetAsync(s.Moderator, id, default));
        Assert.Null(await s.Landlords.GetAsync(s.Tenant, id, default));
        var p = (await s.Editor.GetAsync(s.Moderator, id, default))!;
        await s.Editor.UpdateLocationAsync(s.Moderator, id, new() { Version = p.Info.Version, AddressLine1 = "PRIVATE ADMIN ADDRESS", LocalityText = s.Tag, Latitude = -29.853456m, Longitude = 30.987654m }, default);
        p = (await s.Editor.GetAsync(s.Moderator, id, default))!;
        await s.UploadAsync(s.Editor, s.Moderator, id, p.Info.Version);
        Assert.True(await s.Db.AuditLogs.AnyAsync(x => x.ActorUserId == s.Moderator && x.Action == "PropertyLocationUpdated" && x.EntityId == id.ToString()));
        Assert.Empty(await s.Db.AuditLogs.Where(x => x.ActorUserId == s.Landlord && x.EntityId == id.ToString() && x.Action == "PropertyLocationUpdated").ToListAsync());
        Assert.Null(await s.Editor.GetAsync(s.Tenant, id, default));
    }
    [Fact]
    public async Task Verification_requests_are_pending_owned_and_only_independent_admin_decisions_create_badges()
    {
        await using var s = await Session.CreateAsync(fixture);
        await s.Admin.RequestVerificationAsync(s.Landlord, default);
        Assert.Equal("Pending", (await s.Admin.MyVerificationAsync(s.Landlord, default)).Status);
        await Failure(409, () => s.Admin.RequestVerificationAsync(s.Landlord, default));
        var row = Assert.Single((await s.Admin.VerificationsAsync(s.Moderator, new() { Search = s.Tag }, default)).Items);
        await Failure(409, () => s.Admin.VerifyAsync(s.Moderator, row.Id, new() { Version = row.Version, Decision = VerificationAdminDecision.Approve, Reason = Session.Reason }, default));
        await s.Admin.VerifyAsync(s.Moderator, row.Id, new() { Version = row.Version, Decision = VerificationAdminDecision.Approve, IndependentlyChecked = true, Reason = Session.Reason }, default);
        Assert.Equal("Verified", (await s.Admin.MyVerificationAsync(s.Landlord, default)).Status);
        var verified = Assert.Single((await s.Admin.VerificationsAsync(s.Moderator, new() { Search = s.Tag }, default)).Items);
        await s.Admin.VerifyAsync(s.Moderator, row.Id, new() { Version = verified.Version, Decision = VerificationAdminDecision.Revoke, Reason = Session.Reason }, default);
        Assert.Equal("Unverified", (await s.Admin.MyVerificationAsync(s.Landlord, default)).Status);
    }
    [Fact]
    public async Task Report_resolution_is_private_versioned_and_does_not_implicitly_suspend_a_property()
    {
        await using var s = await Session.CreateAsync(fixture); var id = await s.ReadyPropertyAsync(); await s.DecideAsync(id, ListingAdminDecision.Approve);
        var community = s.Provider.GetRequiredService<ICommunityService>();
        await community.ReportAsync(s.Tenant, id, new() { Reason = ListingReportReason.IncorrectPrice, Description = "The displayed price needs independent confirmation." }, default);
        var report = Assert.Single((await s.Admin.ReportsAsync(s.Moderator, new() { Search = s.Tag }, default)).Items);
        await s.Admin.ResolveAsync(s.Moderator, report.Id, new() { Version = report.Version, Decision = ReportAdminDecision.Investigate, Reason = Session.Reason }, default);
        await Failure(409, () => s.Admin.ResolveAsync(s.Moderator, report.Id, new() { Version = report.Version, Decision = ReportAdminDecision.Resolve, Reason = Session.Reason }, default));
        report = Assert.Single((await s.Admin.ReportsAsync(s.Moderator, new() { Search = s.Tag }, default)).Items);
        await s.Admin.ResolveAsync(s.Moderator, report.Id, new() { Version = report.Version, Decision = ReportAdminDecision.Resolve, Reason = Session.Reason }, default);
        Assert.Equal("Resolved", Assert.Single((await community.ActivityAsync(s.Tenant, "Report", 1, default)).Items).Status);
        Assert.Equal(ListingStatus.Published, (await s.Db.Properties.AsNoTracking().SingleAsync(x => x.Id == id)).Status);
        Assert.DoesNotContain(s.Tenant, JsonSerializer.Serialize(report));
    }
    [Fact]
    public async Task User_suspension_revokes_existing_principals_hides_listings_and_restore_does_not_republish()
    {
        await using var s = await Session.CreateAsync(fixture); var id = await s.ReadyPropertyAsync(); await s.DecideAsync(id, ListingAdminDecision.Approve);
        var principal = await s.Provider.GetRequiredService<IAccountService>().AuthenticateAsync(new() { Email = s.Emails[s.Landlord], Password = Session.Password }, default);
        Assert.NotNull(principal);
        var user = Assert.Single((await s.Admin.UsersAsync(s.Moderator, new() { Search = s.Emails[s.Landlord] }, default)).Items);
        await s.Admin.ModerateUserAsync(s.Moderator, user.Id, new() { Version = user.Version, Suspend = true, Reason = Session.Reason }, default);
        Assert.Null(await s.Provider.GetRequiredService<IAccountService>().ValidateAsync(principal!));
        Assert.Null(await s.Public.GetAsync(id, new(), default));
        user = Assert.Single((await s.Admin.UsersAsync(s.Moderator, new() { Search = s.Emails[s.Landlord] }, default)).Items);
        await s.Admin.ModerateUserAsync(s.Moderator, user.Id, new() { Version = user.Version, Suspend = false, Reason = Session.Reason }, default);
        Assert.Null(await s.Public.GetAsync(id, new(), default));
        var moderator = Assert.Single((await s.Admin.UsersAsync(s.Moderator, new() { Search = s.Emails[s.Moderator] }, default)).Items);
        await Failure(403, () => s.Admin.ModerateUserAsync(s.Moderator, moderator.Id, new() { Version = moderator.Version, Suspend = true, Reason = Session.Reason }, default));
        var json = JsonSerializer.Serialize(user); Assert.DoesNotContain("PasswordHash", json); Assert.DoesNotContain("SecurityStamp", json);
    }
    [Fact]
    public async Task Reference_updates_validate_parents_and_versions_and_preserve_unique_names()
    {
        await using var s = await Session.CreateAsync(fixture);
        await s.Admin.SaveReferenceAsync(s.Moderator, AdminReferenceKind.Municipality, null, new() { Name = s.Tag, ParentId = 1 }, default);
        var municipality = Assert.Single((await s.Admin.ReferencesAsync(s.Moderator, AdminReferenceKind.Municipality, new() { Search = s.Tag }, default)).Items); s.Municipalities.Add(municipality.Id);
        await Failure(409, () => s.Admin.SaveReferenceAsync(s.Moderator, AdminReferenceKind.Municipality, null, new() { Name = s.Tag, ParentId = 1 }, default));
        await Failure(400, () => s.Admin.SaveReferenceAsync(s.Moderator, AdminReferenceKind.Suburb, null, new() { Name = s.Tag, ParentId = long.MaxValue }, default));
        await s.Admin.SaveReferenceAsync(s.Moderator, AdminReferenceKind.Municipality, municipality.Id, new() { Version = municipality.Version, Name = s.Tag + " renamed", ParentId = 1 }, default);
        await Failure(409, () => s.Admin.SaveReferenceAsync(s.Moderator, AdminReferenceKind.Municipality, municipality.Id, new() { Version = municipality.Version, Name = s.Tag + " stale", ParentId = 1 }, default));
    }
    [Fact]
    public async Task Dashboard_counts_and_private_audit_are_available_only_to_administrators()
    {
        await using var s = await Session.CreateAsync(fixture); var id = await s.ReadyPropertyAsync();
        var before = await s.Admin.DashboardAsync(s.Moderator, default); Assert.True(before.PendingListings > 0);
        await s.DecideAsync(id, ListingAdminDecision.Reject);
        Assert.Contains(await s.Db.Notifications.Where(x => x.UserId == s.Landlord).Select(x => x.Message).ToListAsync(), x => x.Contains(Session.Reason));
        var after = await s.Admin.DashboardAsync(s.Moderator, default); Assert.Equal(before.PendingListings - 1, after.PendingListings);
        var audit = await s.Admin.AuditAsync(s.Moderator, new() { Search = id.ToString() }, default);
        Assert.Contains(audit.Items, x => x.ActorId == s.Moderator && x.Action == "ListingModerated");
        await Failure(403, () => s.Admin.PropertiesAsync(s.Tenant, new(), default));
    }
    private static async Task Failure(int status, Func<Task> operation) => Assert.Equal(status, (await Assert.ThrowsAsync<OperationException>(operation)).StatusCode);

    [Fact]
    public async Task Concurrent_listing_decisions_commit_one_outcome_and_one_notification()
    {
        await using var s = await Session.CreateAsync(fixture); var id = await s.ReadyPropertyAsync();
        var version = (await s.Admin.PropertyAsync(s.Moderator, id, default))!.Property.Info.Version;
        async Task<int> ApproveAsync()
        {
            await using var scope = s.Provider.CreateAsyncScope();
            try { await scope.ServiceProvider.GetRequiredService<IAdminService>().ModeratePropertyAsync(s.Moderator, id, new() { Version = version, Decision = ListingAdminDecision.Approve, Reason = Session.Reason }, default); return 204; }
            catch (OperationException e) { return e.StatusCode; }
        }
        var results = await Task.WhenAll(ApproveAsync(), ApproveAsync());
        Assert.Equal(new[] { 204, 409 }, results.Order().ToArray());
        Assert.Equal(1, await s.Db.Notifications.CountAsync(x => x.UserId == s.Landlord));
        Assert.Equal(1, await s.Db.AuditLogs.CountAsync(x => x.ActorUserId == s.Moderator && x.Action == "ListingModerated" && x.EntityId == id.ToString()));
    }

    [Fact]
    public async Task Changing_checked_landlord_details_resets_the_badge_and_invalidates_queued_decisions()
    {
        await using var s = await Session.CreateAsync(fixture);
        await s.Admin.RequestVerificationAsync(s.Landlord, default);
        var pending = Assert.Single((await s.Admin.VerificationsAsync(s.Moderator, new() { Search = s.Tag }, default)).Items);
        var accounts = s.Provider.GetRequiredService<IAccountService>();
        var profile = (await accounts.GetAsync(s.Landlord, default))!;
        Assert.Equal(AccountUpdateResult.Updated, await accounts.UpdateAsync(s.Landlord, new()
        {
            FirstName = "Changed", LastName = "Fixture", Version = profile.Version, LandlordVersion = profile.Landlord!.Version,
            LandlordDisplayName = profile.Landlord.DisplayName, LandlordContactPhone = "0720000000", LandlordDescription = profile.Landlord.Description
        }, default));
        Assert.Equal("Unverified", (await s.Admin.MyVerificationAsync(s.Landlord, default)).Status);
        await Failure(409, () => s.Admin.VerifyAsync(s.Moderator, pending.Id, new() { Version = pending.Version, Decision = VerificationAdminDecision.Approve, IndependentlyChecked = true, Reason = Session.Reason }, default));
        await s.Admin.RequestVerificationAsync(s.Landlord, default);
        var second = Assert.Single((await s.Admin.VerificationsAsync(s.Moderator, new() { Search = s.Tag, Status = "Pending" }, default)).Items);
        await s.Admin.VerifyAsync(s.Moderator, second.Id, new() { Version = second.Version, Decision = VerificationAdminDecision.Approve, IndependentlyChecked = true, Reason = Session.Reason }, default);
        profile = (await accounts.GetAsync(s.Landlord, default))!;
        Assert.Equal(AccountUpdateResult.Updated, await accounts.UpdateAsync(s.Landlord, new()
        {
            FirstName = "Changed", LastName = "Fixture", Version = profile.Version, LandlordVersion = profile.Landlord!.Version,
            LandlordDisplayName = profile.Landlord.DisplayName + " changed", LandlordContactPhone = profile.Landlord.ContactPhone, LandlordDescription = profile.Landlord.Description
        }, default));
        Assert.Equal("Unverified", (await s.Admin.MyVerificationAsync(s.Landlord, default)).Status);
    }

    private sealed class Session : IAsyncDisposable
    {
        public const string Password = "Test-Only-Password42!";
        public const string Reason = "Independently reviewed the fixture details and recorded the outcome.";
        private readonly ServiceProvider services;
        private readonly AsyncServiceScope scope;
        public readonly string Tag = "Admin-test-" + Guid.NewGuid().ToString("N");
        public readonly string Root = Path.Combine(Path.GetTempPath(), "KhayaMap_Admin_Test_" + Guid.NewGuid().ToString("N"));
        public readonly List<long> Properties = [], Municipalities = [];
        public readonly Dictionary<string, string> Emails = [];
        public string Moderator = "", Landlord = "", Tenant = "";
        public IServiceProvider Provider => scope.ServiceProvider;
        public IAdminService Admin => Provider.GetRequiredService<IAdminService>();
        public ILandlordService Landlords => Provider.GetRequiredService<ILandlordService>();
        public IAdminListingService Editor => Provider.GetRequiredService<IAdminListingService>();
        public IPropertyDetailsService Public => Provider.GetRequiredService<IPropertyDetailsService>();
        public KhayaMapDbContext Db => Provider.GetRequiredService<KhayaMapDbContext>();
        private Session(SqlServerFixture fixture) { services = fixture.CreateServices(overrides: new() { ["PublicImages:RootPath"] = Root }); scope = services.CreateAsyncScope(); }
        public static async Task<Session> CreateAsync(SqlServerFixture fixture)
        {
            var s = new Session(fixture);
            try
            {
                s.Moderator = await s.PersonAsync(false); await s.GrantAdminAsync(s.Moderator);
                s.Landlord = await s.PersonAsync(true); s.Tenant = await s.PersonAsync(false);
                var profile = await s.Db.LandlordProfiles.SingleAsync(x => x.UserId == s.Landlord);
                profile.ContactPhone = "0710000000"; profile.Description = "Isolated landlord profile for administrator verification tests."; await s.Db.SaveChangesAsync();
                return s;
            }
            catch { await s.DisposeAsync(); throw; }
        }
        private async Task<string> PersonAsync(bool landlord)
        {
            var email = $"{Tag}-{Emails.Count}@example.invalid";
            Assert.True(await Provider.GetRequiredService<IAccountService>().RegisterAsync(new() { Email = email, Password = Password, FirstName = Tag, LastName = "Fixture", AccountType = landlord ? RegistrationAccountType.Landlord : RegistrationAccountType.Tenant }, default));
            var user = (await Provider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(email))!; Emails.Add(user.Id, email); return user.Id;
        }
        public async Task GrantAdminAsync(string actor)
        { var manager = Provider.GetRequiredService<UserManager<ApplicationUser>>(); Assert.True((await manager.AddToRoleAsync((await manager.FindByIdAsync(actor))!, "Administrator")).Succeeded); }
        public async Task<long> ReadyPropertyAsync()
        {
            var id = (await Landlords.CreateAsync(Landlord, new() { Title = Tag, Description = "A complete isolated administrative approval fixture.", Version = "new" }, default)).PropertyId; Properties.Add(id);
            var p = (await Landlords.GetAsync(Landlord, id, default))!;
            await Landlords.UpdateLocationAsync(Landlord, id, new() { Version = p.Info.Version, AddressLine1 = "PRIVATE ADMIN ADDRESS", LocalityText = Tag, Latitude = -29.853456m, Longitude = 30.987654m }, default);
            p = (await Landlords.GetAsync(Landlord, id, default))!;
            await Landlords.SaveUnitAsync(Landlord, id, null, new() { Version = p.Info.Version, UnitName = "Admin fixture unit", Description = "Only a generated integration-test rental unit.", AccommodationTypeId = 1, MonthlyRent = 2500, MaximumOccupants = 1, IsAvailable = true }, default);
            p = (await Landlords.GetAsync(Landlord, id, default))!; await UploadAsync(Landlords, Landlord, id, p.Info.Version);
            p = (await Landlords.GetAsync(Landlord, id, default))!; await Landlords.SubmitAsync(Landlord, id, p.Info.Version, default); return id;
        }
        public async Task UploadAsync(ILandlordService service, string actor, long id, string version)
        { using var stream = new MemoryStream(PhotoUploadTests.Photo()); await service.UploadImagesAsync(actor, id, null, version, [new ListingUpload(stream, "fixture.png", "image/png")], default); }
        public async Task DecideAsync(long id, ListingAdminDecision decision)
        { var p = (await Admin.PropertyAsync(Moderator, id, default))!; await Admin.ModeratePropertyAsync(Moderator, id, new() { Version = p.Property.Info.Version, Decision = decision, Reason = Reason }, default); }
        public async ValueTask DisposeAsync()
        {
            try
            {
                Db.ChangeTracker.Clear(); var userIds = Emails.Keys.ToArray();
                var units = Db.RentalUnits.Where(x => Properties.Contains(x.PropertyId)).Select(x => x.Id);
                var addresses = await Db.Properties.Where(x => Properties.Contains(x.Id)).Select(x => x.AddressId).ToArrayAsync();
                await Db.RentalUnitImages.Where(x => units.Contains(x.RentalUnitId)).ExecuteDeleteAsync();
                await Db.PropertyImages.Where(x => Properties.Contains(x.PropertyId)).ExecuteDeleteAsync();
                await Db.ListingReports.Where(x => Properties.Contains(x.PropertyId)).ExecuteDeleteAsync();
                await Db.RentalUnits.Where(x => Properties.Contains(x.PropertyId)).ExecuteDeleteAsync();
                await Db.ListingModerationHistory.Where(x => Properties.Contains(x.PropertyId)).ExecuteDeleteAsync();
                await Db.Properties.Where(x => Properties.Contains(x.Id)).ExecuteDeleteAsync();
                await Db.Addresses.Where(x => addresses.Contains(x.Id)).ExecuteDeleteAsync();
                var landlords = Db.LandlordProfiles.Where(x => userIds.Contains(x.UserId)).Select(x => x.Id);
                await Db.LandlordVerificationRequests.Where(x => landlords.Contains(x.LandlordProfileId)).ExecuteDeleteAsync();
                await Db.Notifications.Where(x => userIds.Contains(x.UserId)).ExecuteDeleteAsync();
                await Db.AuditLogs.Where(x => x.ActorUserId != null && userIds.Contains(x.ActorUserId)).ExecuteDeleteAsync();
                await Db.LandlordProfiles.Where(x => userIds.Contains(x.UserId)).ExecuteDeleteAsync();
                await Db.UserProfiles.Where(x => userIds.Contains(x.UserId)).ExecuteDeleteAsync();
                await Db.Users.Where(x => userIds.Contains(x.Id)).ExecuteDeleteAsync();
                await Db.Municipalities.Where(x => Municipalities.Contains(x.Id)).ExecuteDeleteAsync();
            }
            finally
            {
                await scope.DisposeAsync(); await services.DisposeAsync();
                if (Directory.Exists(Root) && Path.GetDirectoryName(Path.GetFullPath(Root)) == Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar) && Path.GetFileName(Root).StartsWith("KhayaMap_Admin_Test_", StringComparison.Ordinal)) Directory.Delete(Root, true);
            }
        }
    }
}
