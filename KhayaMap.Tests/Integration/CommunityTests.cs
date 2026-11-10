using System.Text.Json;
using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Requests;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KhayaMap.Tests.Integration;

[Collection("SqlServer")]
public sealed class CommunityTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Favourites_are_idempotent_owned_and_unpublished_content_is_redacted()
    {
        await using var s = await Session.CreateAsync(fixture);
        await s.Api.SaveFavouriteAsync(s.Tenant, s.UnitId, default);
        await s.Api.SaveFavouriteAsync(s.Tenant, s.UnitId, default);
        var saved = Assert.Single((await s.Api.FavouritesAsync(s.Tenant, 1, default)).Items);
        Assert.True(saved.IsAvailable); Assert.Equal(s.PropertyId, saved.PropertyId);
        Assert.Empty((await s.Api.FavouritesAsync(s.OtherTenant, 1, default)).Items);
        await s.Api.RemoveFavouriteAsync(s.OtherTenant, s.UnitId, default);
        Assert.Single((await s.Api.FavouritesAsync(s.Tenant, 1, default)).Items);
        var property = await s.Db.Properties.SingleAsync(x => x.Id == s.PropertyId); property.Status = ListingStatus.Suspended;
        await s.Db.SaveChangesAsync();
        var hidden = Assert.Single((await s.Api.FavouritesAsync(s.Tenant, 1, default)).Items);
        Assert.False(hidden.IsAvailable); Assert.Null(hidden.PropertyId); Assert.Null(hidden.MonthlyRent); Assert.Null(hidden.Area);
        Assert.DoesNotContain("Community fixture", hidden.Title);
        await s.Api.RemoveFavouriteAsync(s.Tenant, s.UnitId, default);
        await s.Api.RemoveFavouriteAsync(s.Tenant, s.UnitId, default);
        Assert.Empty((await s.Api.FavouritesAsync(s.Tenant, 1, default)).Items);
    }

    [Fact]
    public async Task Favourites_and_questions_refuse_demo_unavailable_and_self_owned_targets()
    {
        await using var s = await Session.CreateAsync(fixture);
        await Failure(404, () => s.Api.SaveFavouriteAsync(s.Landlord, s.UnitId, default));
        var unit = await s.Db.RentalUnits.SingleAsync(x => x.Id == s.UnitId); unit.IsAvailable = false; await s.Db.SaveChangesAsync();
        await Failure(404, () => s.Api.SaveFavouriteAsync(s.Tenant, s.UnitId, default));
        var property = await s.Db.Properties.SingleAsync(x => x.Id == s.PropertyId); property.IsDemonstration = true; await s.Db.SaveChangesAsync();
        await Failure(404, () => s.Api.QuestionAsync(s.Tenant, s.PropertyId, new() { Text = "Are utilities included in the cost?" }, default));
        Assert.Null(await s.Api.TargetAsync(s.Tenant, s.PropertyId, default));
    }

    [Fact]
    public async Task Simultaneous_favourite_saves_create_one_row_and_one_audit()
    {
        await using var s = await Session.CreateAsync(fixture);
        await using var first = fixture.Services.CreateAsyncScope(); await using var second = fixture.Services.CreateAsyncScope();
        await Task.WhenAll(first.ServiceProvider.GetRequiredService<ICommunityService>().SaveFavouriteAsync(s.Tenant, s.UnitId, default),
            second.ServiceProvider.GetRequiredService<ICommunityService>().SaveFavouriteAsync(s.Tenant, s.UnitId, default));
        Assert.Equal(1, await s.Db.Favourites.CountAsync(x => x.UserId == s.Tenant));
        Assert.Equal(1, await s.Db.AuditLogs.CountAsync(x => x.ActorUserId == s.Tenant && x.Action == "FavouriteSaved"));
    }

    [Fact]
    public async Task Reviews_require_an_owned_completed_past_viewing_but_not_current_availability()
    {
        await using var s = await Session.CreateAsync(fixture);
        var pending = await s.ViewingAsync(ViewingStatus.Pending);
        await Failure(404, () => s.Api.ReviewAsync(s.Tenant, s.Review(pending), default));
        var completed = await s.ViewingAsync();
        await Failure(404, () => s.Api.ReviewAsync(s.OtherTenant, s.Review(completed), default));
        var unit = await s.Db.RentalUnits.SingleAsync(x => x.Id == s.UnitId); unit.IsAvailable = false; await s.Db.SaveChangesAsync();
        Assert.True(Assert.Single((await s.Api.EligibleAsync(s.Tenant, 1, completed, default)).Items).CanReview);
        await s.Api.ReviewAsync(s.Tenant, s.Review(completed), default);
        Assert.False(Assert.Single((await s.Api.EligibleAsync(s.Tenant, 1, completed, default)).Items).CanReview);
        await Failure(409, () => s.Api.ReviewAsync(s.Tenant, s.Review(completed), default));
        var future = await s.ViewingAsync(end: DateTimeOffset.UtcNow.AddDays(1));
        await Failure(404, () => s.Api.ReviewAsync(s.Tenant, s.Review(future), default));
    }

    [Fact]
    public async Task Concurrent_review_submissions_are_unique_per_viewing()
    {
        await using var s = await Session.CreateAsync(fixture); var viewing = await s.ViewingAsync();
        async Task<int> SubmitAsync()
        {
            await using var scope = fixture.Services.CreateAsyncScope();
            try { await scope.ServiceProvider.GetRequiredService<ICommunityService>().ReviewAsync(s.Tenant, s.Review(viewing), default); return 201; }
            catch (OperationException error) { return error.StatusCode; }
        }
        var results = await Task.WhenAll(SubmitAsync(), SubmitAsync());
        Assert.Equal(new[] { 201, 409 }, results.Order().ToArray());
        Assert.Equal(1, await s.Db.Reviews.CountAsync(x => x.ViewingRequestId == viewing));
    }

    [Fact]
    public async Task Review_moderation_controls_rating_totals_and_stale_decisions_are_atomic()
    {
        await using var s = await Session.CreateAsync(fixture); var id = await s.Api.ReviewAsync(s.Tenant, s.Review(await s.ViewingAsync()), default);
        Assert.Equal(0, (await s.DetailsAsync())!.ReviewCount);
        await Failure(403, () => s.Api.QueueAsync(s.Tenant, new(), default));
        var pending = Assert.Single((await s.Api.QueueAsync(s.Admin, new(), default)).Items, x => x.Id == id);
        await s.Api.ModerateAsync(s.Admin, CommunityContentKind.Review, id, new() { Version = pending.Version, Decision = CommunityModerationDecision.Approve, Reason = "Useful first-hand viewing account." }, default);
        var details = (await s.DetailsAsync())!; Assert.Equal(1, details.ReviewCount); Assert.Equal(4d, details.AverageRating);
        var notifications = await s.Db.Notifications.CountAsync(x => x.UserId == s.Tenant);
        await Failure(409, () => s.Api.ModerateAsync(s.Admin, CommunityContentKind.Review, id, new() { Version = pending.Version, Decision = CommunityModerationDecision.Hide, Reason = "Trying an outdated moderation form." }, default));
        Assert.Equal(notifications, await s.Db.Notifications.CountAsync(x => x.UserId == s.Tenant));
        await s.DecideAsync(CommunityContentKind.Review, id, CommunityModerationDecision.Hide, "Approved");
        Assert.Equal(0, (await s.DetailsAsync())!.ReviewCount); Assert.Null((await s.DetailsAsync())!.AverageRating);
        await s.DecideAsync(CommunityContentKind.Review, id, CommunityModerationDecision.Approve, "Hidden");
        Assert.Equal(1, (await s.DetailsAsync())!.ReviewCount);
    }

    [Fact]
    public async Task Landlord_review_response_is_owned_pending_and_hidden_with_its_parent()
    {
        await using var s = await Session.CreateAsync(fixture); var id = await s.Api.ReviewAsync(s.Tenant, s.Review(await s.ViewingAsync()), default);
        await Failure(404, () => s.Api.ReplyAsync(s.Landlord, CommunityContentKind.Review, id, new() { Text = "Thank you for taking time to visit." }, default));
        await s.DecideAsync(CommunityContentKind.Review, id, CommunityModerationDecision.Approve);
        await Failure(404, () => s.Api.ReplyAsync(s.OtherLandlord, CommunityContentKind.Review, id, new() { Text = "This is not my property response." }, default));
        var response = await s.Api.ReplyAsync(s.Landlord, CommunityContentKind.Review, id, new() { Text = "Thank you for taking time to visit." }, default);
        Assert.Null(Assert.Single((await s.DetailsAsync())!.Reviews).LandlordResponse);
        await s.DecideAsync(CommunityContentKind.ReviewResponse, response, CommunityModerationDecision.Approve);
        Assert.NotNull(Assert.Single((await s.DetailsAsync())!.Reviews).LandlordResponse);
        await s.DecideAsync(CommunityContentKind.Review, id, CommunityModerationDecision.Hide, "Approved");
        Assert.Empty((await s.DetailsAsync())!.Reviews);
    }

    [Fact]
    public async Task Questions_answers_and_parent_visibility_require_moderation_without_identity_leaks()
    {
        await using var s = await Session.CreateAsync(fixture);
        var question = await s.Api.QuestionAsync(s.Tenant, s.PropertyId, new() { Text = "Are water and electricity included?" }, default);
        Assert.Empty((await s.Api.QuestionsAsync(s.PropertyId, 1, default))!.Items);
        Assert.Empty((await s.Api.LandlordAsync(s.Landlord, "Question", 1, default)).Items);
        await s.DecideAsync(CommunityContentKind.Question, question, CommunityModerationDecision.Approve);
        await Failure(404, () => s.Api.ReplyAsync(s.OtherLandlord, CommunityContentKind.Question, question, new() { Text = "A response from the wrong landlord." }, default));
        var answer = await s.Api.ReplyAsync(s.Landlord, CommunityContentKind.Question, question, new() { Text = "Water is included; electricity is prepaid." }, default);
        Assert.Null(Assert.Single((await s.Api.QuestionsAsync(s.PropertyId, 1, default))!.Items).Answer);
        await s.DecideAsync(CommunityContentKind.Answer, answer, CommunityModerationDecision.Approve);
        var published = Assert.Single((await s.Api.QuestionsAsync(s.PropertyId, 1, default))!.Items);
        Assert.Equal("Water is included; electricity is prepaid.", published.Answer);
        var json = JsonSerializer.Serialize(published); Assert.DoesNotContain(s.Tenant, json); Assert.DoesNotContain("PRIVATE COMMUNITY ADDRESS", json);
        await s.DecideAsync(CommunityContentKind.Question, question, CommunityModerationDecision.Hide, "Approved");
        Assert.Empty((await s.Api.QuestionsAsync(s.PropertyId, 1, default))!.Items);
        Assert.Empty((await s.Api.LandlordAsync(s.OtherLandlord, "Question", 1, default)).Items);
    }

    [Fact]
    public async Task Moderation_rejects_self_approval_and_cannot_publish_children_of_hidden_parents()
    {
        await using var s = await Session.CreateAsync(fixture);
        var question = await s.Api.QuestionAsync(s.Tenant, s.PropertyId, new() { Text = "Is fibre internet available here?" }, default);
        await s.GrantAdminAsync(s.Tenant);
        var pending = (await s.Api.QueueAsync(s.Tenant, new() { Kind = CommunityContentKind.Question }, default)).Items.Single(x => x.Id == question);
        await Failure(403, () => s.Api.ModerateAsync(s.Tenant, CommunityContentKind.Question, question, new() { Version = pending.Version, Decision = CommunityModerationDecision.Approve, Reason = "A self-approval attempt must be denied." }, default));
        await s.DecideAsync(CommunityContentKind.Question, question, CommunityModerationDecision.Approve);
        var answer = await s.Api.ReplyAsync(s.Landlord, CommunityContentKind.Question, question, new() { Text = "Yes, fibre packages are available." }, default);
        await s.DecideAsync(CommunityContentKind.Question, question, CommunityModerationDecision.Hide, "Approved");
        await Failure(409, () => s.DecideAsync(CommunityContentKind.Answer, answer, CommunityModerationDecision.Approve));
        Assert.Equal(ContentStatus.Pending, (await s.Db.PropertyAnswers.AsNoTracking().SingleAsync(x => x.Id == answer)).Status);
    }

    [Fact]
    public async Task Reports_are_private_duplicate_open_reports_are_blocked_and_ownership_cannot_be_forged()
    {
        await using var s = await Session.CreateAsync(fixture);
        var request = new CreateReportRequest { Reason = ListingReportReason.SuspiciousPaymentRequest, Description = "The advertiser asked for an advance viewing fee." };
        await s.Api.ReportAsync(s.Tenant, s.PropertyId, request, default);
        await Failure(409, () => s.Api.ReportAsync(s.Tenant, s.PropertyId, request, default));
        var report = Assert.Single((await s.Api.ActivityAsync(s.Tenant, "Report", 1, default)).Items);
        Assert.Equal("Pending", report.Status);
        Assert.Empty((await s.Api.ActivityAsync(s.OtherTenant, "Report", 1, default)).Items);
        Assert.Empty((await s.Api.ActivityAsync(s.Landlord, "Report", 1, default)).Items);
        Assert.Equal(0, await s.Db.Notifications.CountAsync(x => x.UserId == s.Landlord));
    }

    [Fact]
    public async Task Question_limits_trimmed_duplicates_and_pagination_are_enforced()
    {
        await using var s = await Session.CreateAsync(fixture);
        await s.Api.QuestionAsync(s.Tenant, s.PropertyId, new() { Text = "  Is there secure parking available?  " }, default);
        await Failure(409, () => s.Api.QuestionAsync(s.Tenant, s.PropertyId, new() { Text = "Is there secure parking available?" }, default));
        for (var i = 1; i < 10; i++) await s.Api.QuestionAsync(s.Tenant, s.PropertyId, new() { Text = $"Question number {i}: what facilities are included?" }, default);
        await Failure(409, () => s.Api.QuestionAsync(s.Tenant, s.PropertyId, new() { Text = "An eleventh question should be limited." }, default));
        var rows = await s.Db.PropertyQuestions.Where(x => x.UserId == s.Tenant).ToListAsync();
        foreach (var row in rows) { row.Status = ContentStatus.Approved; row.CreatedAt = DateTimeOffset.UtcNow.AddDays(-2); }
        s.Db.PropertyQuestions.AddRange(Enumerable.Range(10, 3).Select(i => new PropertyQuestion { PropertyId = s.PropertyId, UserId = s.Tenant, QuestionText = $"Older extra question number {i}.", Status = ContentStatus.Approved }));
        await s.Db.SaveChangesAsync();
        var first = (await s.Api.QuestionsAsync(s.PropertyId, 1, default))!; var second = (await s.Api.QuestionsAsync(s.PropertyId, 2, default))!;
        Assert.Equal(13, first.TotalCount); Assert.Equal(12, first.Items.Count); Assert.Single(second.Items);
        Assert.Empty(first.Items.Select(x => x.Id).Intersect(second.Items.Select(x => x.Id)));
    }

    private static async Task Failure(int status, Func<Task> operation)
        => Assert.Equal(status, (await Assert.ThrowsAsync<OperationException>(operation)).StatusCode);

    [Fact]
    public async Task Only_approved_completed_viewing_ratings_affect_search_and_map_filters()
    {
        await using var s = await Session.CreateAsync(fixture);
        var id = await s.Api.ReviewAsync(s.Tenant, s.Review(await s.ViewingAsync()), default);
        await using var scope = fixture.Services.CreateAsyncScope();
        var listings = scope.ServiceProvider.GetRequiredService<IListingService>();
        var request = new ListingSearchRequest { Location = "Community fixture area", MinimumRating = 4 };
        Assert.Empty((await listings.SearchAsync(request, default)).Items);
        await s.DecideAsync(CommunityContentKind.Review, id, CommunityModerationDecision.Approve);
        var result = await listings.SearchAsync(request, default);
        var item = Assert.Single(result.Items); Assert.Equal(s.PropertyId, item.PropertyId);
        Assert.Equal(4d, item.AverageRating); Assert.Equal(1, item.ReviewCount); Assert.Single(result.Markers);
        request.MinimumRating = 5; Assert.Empty((await listings.SearchAsync(request, default)).Items);
        request.MinimumRating = 4;
        await s.DecideAsync(CommunityContentKind.Review, id, CommunityModerationDecision.Hide, "Approved");
        Assert.Empty((await listings.SearchAsync(request, default)).Markers);
    }

    private sealed class Session : IAsyncDisposable
    {
        private readonly AsyncServiceScope scope;
        private readonly List<string> users = [];
        private long addressId;
        public KhayaMapDbContext Db => scope.ServiceProvider.GetRequiredService<KhayaMapDbContext>();
        public ICommunityService Api => scope.ServiceProvider.GetRequiredService<ICommunityService>();
        public string Tenant = "", OtherTenant = "", Landlord = "", OtherLandlord = "", Admin = "";
        public long PropertyId, UnitId;
        private Session(SqlServerFixture fixture) => scope = fixture.Services.CreateAsyncScope();
        public static async Task<Session> CreateAsync(SqlServerFixture fixture)
        {
            var s = new Session(fixture);
            try
            {
                s.Tenant = await s.PersonAsync(); s.OtherTenant = await s.PersonAsync();
                s.Landlord = await s.PersonAsync(true); s.OtherLandlord = await s.PersonAsync(true); s.Admin = await s.PersonAsync(); await s.GrantAdminAsync(s.Admin);
                var address = new Address { AddressLine1 = "PRIVATE COMMUNITY ADDRESS", LocalityText = "Community fixture area", Latitude = -29.85m, Longitude = 30.99m };
                s.Db.Addresses.Add(address); await s.Db.SaveChangesAsync(); s.addressId = address.Id;
                var property = new Property { AddressId = address.Id, LandlordProfileId = await s.Db.LandlordProfiles.Where(x => x.UserId == s.Landlord).Select(x => x.Id).SingleAsync(),
                    Title = "Community fixture property", Description = "Only an isolated test fixture", Status = ListingStatus.Published, PublishedAt = DateTimeOffset.UtcNow, PublicLatitude = -29.8m, PublicLongitude = 30.9m };
                s.Db.Properties.Add(property); await s.Db.SaveChangesAsync(); s.PropertyId = property.Id;
                var unit = new RentalUnit { PropertyId = property.Id, AccommodationTypeId = 1, UnitName = "Community unit", MonthlyRent = 2500, IsAvailable = true, Status = UnitStatus.Published };
                s.Db.RentalUnits.Add(unit); await s.Db.SaveChangesAsync(); s.UnitId = unit.Id;
                return s;
            }
            catch { await s.DisposeAsync(); throw; }
        }
        private async Task<string> PersonAsync(bool landlord = false)
        {
            var user = new ApplicationUser { UserName = $"community-{Guid.NewGuid():N}" }; Db.Users.Add(user); await Db.SaveChangesAsync(); users.Add(user.Id);
            Db.UserProfiles.Add(new UserProfile { UserId = user.Id, FirstName = "Community", LastName = "Participant" });
            if (landlord) Db.LandlordProfiles.Add(new LandlordProfile { UserId = user.Id, DisplayName = "Community landlord" });
            await Db.SaveChangesAsync(); return user.Id;
        }
        public async Task GrantAdminAsync(string actor)
        {
            Db.UserRoles.Add(new IdentityUserRole<string> { UserId = actor, RoleId = await Db.Roles.Where(x => x.Name == "Administrator").Select(x => x.Id).SingleAsync() });
            await Db.SaveChangesAsync();
        }
        public async Task<long> ViewingAsync(ViewingStatus status = ViewingStatus.Completed, DateTimeOffset? end = null)
        {
            var finish = end ?? DateTimeOffset.UtcNow.AddDays(-1);
            var viewing = new ViewingRequest { RentalUnitId = UnitId, TenantUserId = Tenant, Status = status, PreferredStartTime = finish.AddHours(-1), PreferredEndTime = finish,
                ConfirmedStartTime = status == ViewingStatus.Completed ? finish.AddHours(-1) : null, ConfirmedEndTime = status == ViewingStatus.Completed ? finish : null };
            Db.ViewingRequests.Add(viewing); await Db.SaveChangesAsync(); return viewing.Id;
        }
        public CreateReviewRequest Review(long viewing) => new() { ViewingRequestId = viewing, Rating = 4, Comment = "A useful first-hand description of my viewing." };
        public Task<KhayaMap.Shared.Contracts.Responses.PropertyDetailsResponse?> DetailsAsync()
            => scope.ServiceProvider.GetRequiredService<IPropertyDetailsService>().GetAsync(PropertyId, new(), default);
        public async Task DecideAsync(CommunityContentKind kind, long id, CommunityModerationDecision decision, string status = "Pending")
        {
            var row = (await Api.QueueAsync(Admin, new() { Kind = kind, Status = status }, default)).Items.Single(x => x.Id == id);
            await Api.ModerateAsync(Admin, kind, id, new() { Version = row.Version, Decision = decision, Reason = "Reviewed for relevance and personal information." }, default);
        }
        public async ValueTask DisposeAsync()
        {
            try
            {
                Db.ChangeTracker.Clear();
                var viewings = Db.ViewingRequests.Where(x => users.Contains(x.TenantUserId)).Select(x => x.Id);
                var reviews = Db.Reviews.Where(x => viewings.Contains(x.ViewingRequestId)).Select(x => x.Id);
                var questions = Db.PropertyQuestions.Where(x => x.PropertyId == PropertyId).Select(x => x.Id);
                await Db.ReviewResponses.Where(x => reviews.Contains(x.ReviewId)).ExecuteDeleteAsync();
                await Db.Reviews.Where(x => viewings.Contains(x.ViewingRequestId)).ExecuteDeleteAsync();
                await Db.PropertyAnswers.Where(x => questions.Contains(x.QuestionId)).ExecuteDeleteAsync();
                await Db.PropertyQuestions.Where(x => x.PropertyId == PropertyId).ExecuteDeleteAsync();
                await Db.ListingReports.Where(x => x.PropertyId == PropertyId).ExecuteDeleteAsync();
                await Db.Favourites.Where(x => users.Contains(x.UserId)).ExecuteDeleteAsync();
                await Db.ViewingRequests.Where(x => users.Contains(x.TenantUserId)).ExecuteDeleteAsync();
                await Db.RentalUnits.Where(x => x.PropertyId == PropertyId).ExecuteDeleteAsync();
                await Db.Properties.Where(x => x.Id == PropertyId).ExecuteDeleteAsync();
                await Db.Addresses.Where(x => x.Id == addressId).ExecuteDeleteAsync();
                await Db.Notifications.Where(x => users.Contains(x.UserId)).ExecuteDeleteAsync();
                await Db.AuditLogs.Where(x => x.ActorUserId != null && users.Contains(x.ActorUserId)).ExecuteDeleteAsync();
                await Db.LandlordProfiles.Where(x => users.Contains(x.UserId)).ExecuteDeleteAsync();
                await Db.UserProfiles.Where(x => users.Contains(x.UserId)).ExecuteDeleteAsync();
                await Db.Users.Where(x => users.Contains(x.Id)).ExecuteDeleteAsync();
            }
            finally { await scope.DisposeAsync(); }
        }
    }
}
