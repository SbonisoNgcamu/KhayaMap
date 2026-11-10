using System.Security.Claims;
using System.Text.Json;
using KhayaMap.Application.Exceptions;
using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Application.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KhayaMap.Tests.Integration;

[Collection("SqlServer")]
public sealed class ViewingTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Request_creation_is_private_pending_audited_and_notifies_only_the_landlord()
    {
        await using var s=new Session(fixture); var (landlord,tenant,unit)=await s.SetupAsync();
        var id=await s.CreateAsync(tenant,unit);
        var detail=(await s.Service.GetAsync(tenant,false,id,default))!;
        Assert.Equal("Pending",detail.Status); Assert.Null(detail.ConfirmedStartTime); Assert.False(detail.IsLandlordView);
        Assert.Null(await s.Service.GetAsync(await s.ActorAsync(false),false,id,default));
        Assert.True((await s.Service.GetAsync(landlord,true,id,default))!.IsLandlordView);
        var json=JsonSerializer.Serialize(detail); Assert.DoesNotContain("PRIVATE-ADDRESS",json); Assert.DoesNotContain("TenantUserId",json); Assert.DoesNotContain("PasswordHash",json);
        Assert.Single((await s.Notifications.ListAsync(landlord,1,default)).Items); Assert.Empty((await s.Notifications.ListAsync(tenant,1,default)).Items);
        Assert.True(await s.Db.AuditLogs.AnyAsync(x=>x.Action=="ViewingRequested"&&x.EntityId==id.ToString()));
    }
    [Fact]
    public async Task Unavailable_unpublished_demo_and_self_owned_units_cannot_receive_requests()
    {
        await using var s=new Session(fixture); var (landlord,tenant,unit)=await s.SetupAsync();
        Assert.Null(await s.Service.GetTargetAsync(landlord,unit,default));
        var u=await s.Db.RentalUnits.SingleAsync(x=>x.Id==unit); u.IsAvailable=false; await s.Db.SaveChangesAsync();
        Assert.Equal(404,(await Assert.ThrowsAsync<OperationException>(()=>s.CreateAsync(tenant,unit))).StatusCode);
        s.Db.ChangeTracker.Clear(); u=await s.Db.RentalUnits.SingleAsync(x=>x.Id==unit); u.IsAvailable=true;
        var p=await s.Db.Properties.SingleAsync(x=>x.Id==u.PropertyId); p.Status=ListingStatus.Draft; await s.Db.SaveChangesAsync();
        Assert.Null(await s.Service.GetTargetAsync(tenant,unit,default)); p.Status=ListingStatus.Published; p.IsDemonstration=true; await s.Db.SaveChangesAsync();
        Assert.Null(await s.Service.GetTargetAsync(tenant,unit,default));
    }
    [Fact]
    public async Task Duplicate_and_overlapping_tenant_requests_are_rejected_but_adjacent_windows_are_allowed()
    {
        await using var s=new Session(fixture); var (landlord,tenant,unit)=await s.SetupAsync();
        await s.CreateAsync(tenant,unit);
        Assert.Equal(409,(await Assert.ThrowsAsync<OperationException>(()=>s.CreateAsync(tenant,unit))).StatusCode);
        var other=await s.UnitAsync(landlord);
        Assert.Equal(409,(await Assert.ThrowsAsync<OperationException>(()=>s.CreateAsync(tenant,other))).StatusCode);
        await s.Service.CreateAsync(tenant,new(){RentalUnitId=other,PreferredStartTime=s.Start.AddMinutes(30),PreferredEndTime=s.Start.AddMinutes(60)},default);
        Assert.Equal(2,(await s.Service.ListAsync(tenant,false,new(),default)).TotalCount);
    }
    [Fact]
    public async Task Simultaneous_duplicate_requests_commit_once_with_one_notification()
    {
        await using var s=new Session(fixture); var (landlord,tenant,unit)=await s.SetupAsync();
        var tasks=Enumerable.Range(0,2).Select(async _=>
        {
            await using var competing=new Session(fixture,s.Clock.Now);
            try { await competing.CreateAsync(tenant,unit); return 201; } catch(OperationException e) { return e.StatusCode; }
        }).ToArray();
        var results=await Task.WhenAll(tasks); Assert.Equal(new[]{201,409},results.Order());
        Assert.Equal(1,await s.Db.ViewingRequests.CountAsync(x=>x.RentalUnitId==unit)); Assert.Single((await s.Notifications.ListAsync(landlord,1,default)).Items);
    }
    [Fact]
    public async Task Concurrent_overlapping_confirmations_across_units_for_one_landlord_cannot_both_succeed()
    {
        await using var s=new Session(fixture); var (landlord,tenant,unit)=await s.SetupAsync(); var otherTenant=await s.ActorAsync(false); var otherUnit=await s.UnitAsync(landlord);
        var first=await s.CreateAsync(tenant,unit); var second=await s.CreateAsync(otherTenant,otherUnit);
        var tasks=new[]{first,second}.Select(async id=>
        {
            await using var competing=new Session(fixture,s.Clock.Now);
            var detail=(await competing.Service.GetAsync(landlord,true,id,default))!;
            try { await competing.Service.DecideAsync(landlord,true,id,new(){Version=detail.Version,Decision=ViewingDecision.Confirm},default); return 204; }
            catch(OperationException e) { return e.StatusCode; }
        }).ToArray();
        Assert.Equal(new[]{204,409},(await Task.WhenAll(tasks)).Order());
        Assert.Equal(1,await s.Db.ViewingRequests.CountAsync(x=>(x.Id==first||x.Id==second)&&x.Status==ViewingStatus.Confirmed));
    }
    [Fact]
    public async Task Decisions_recheck_availability_ownership_and_version_without_false_notifications()
    {
        await using var s=new Session(fixture); var (landlord,tenant,unit)=await s.SetupAsync(); var id=await s.CreateAsync(tenant,unit);
        var detail=(await s.Service.GetAsync(tenant,false,id,default))!;
        Assert.Equal(403,(await Assert.ThrowsAsync<OperationException>(()=>s.Service.DecideAsync(tenant,false,id,new(){Version=detail.Version,Decision=ViewingDecision.Confirm},default))).StatusCode);
        var otherLandlord=await s.ActorAsync(true);
        Assert.Equal(404,(await Assert.ThrowsAsync<OperationException>(()=>s.Service.DecideAsync(otherLandlord,true,id,new(){Version=detail.Version,Decision=ViewingDecision.Confirm},default))).StatusCode);
        s.Db.ChangeTracker.Clear(); (await s.Db.RentalUnits.SingleAsync(x=>x.Id==unit)).IsAvailable=false; await s.Db.SaveChangesAsync();
        Assert.Equal(409,(await Assert.ThrowsAsync<OperationException>(()=>s.Service.DecideAsync(landlord,true,id,new(){Version=detail.Version,Decision=ViewingDecision.Confirm},default))).StatusCode);
        Assert.Empty((await s.Notifications.ListAsync(tenant,1,default)).Items);
        await s.Service.DecideAsync(landlord,true,id,new(){Version=detail.Version,Decision=ViewingDecision.Decline,Response="Not available"},default);
        Assert.Equal(409,(await Assert.ThrowsAsync<OperationException>(()=>s.Service.DecideAsync(landlord,true,id,new(){Version=detail.Version,Decision=ViewingDecision.Cancel},default))).StatusCode);
        Assert.Single((await s.Notifications.ListAsync(tenant,1,default)).Items);
    }
    [Fact]
    public async Task Confirmation_completion_and_tenant_cancellation_follow_the_clock_and_preserve_confirmed_times()
    {
        await using var s=new Session(fixture); var (landlord,tenant,unit)=await s.SetupAsync(); var id=await s.CreateAsync(tenant,unit);
        var detail=(await s.Service.GetAsync(landlord,true,id,default))!;
        await s.Service.DecideAsync(landlord,true,id,new(){Version=detail.Version,Decision=ViewingDecision.Confirm,Response="Please arrive on time."},default);
        detail=(await s.Service.GetAsync(landlord,true,id,default))!; Assert.Equal(s.Start,detail.ConfirmedStartTime);
        Assert.Equal(409,(await Assert.ThrowsAsync<OperationException>(()=>s.Service.DecideAsync(landlord,true,id,new(){Version=detail.Version,Decision=ViewingDecision.Complete},default))).StatusCode);
        s.Clock.Now=s.Start.AddMinutes(31);
        Assert.Equal(409,(await Assert.ThrowsAsync<OperationException>(()=>s.Service.DecideAsync(tenant,false,id,new(){Version=detail.Version,Decision=ViewingDecision.Cancel},default))).StatusCode);
        await s.Service.DecideAsync(landlord,true,id,new(){Version=detail.Version,Decision=ViewingDecision.Complete},default);
        Assert.Equal("Completed",(await s.Service.GetAsync(tenant,false,id,default))!.Status);
    }
    [Fact]
    public async Task Expired_pending_requests_are_filtered_without_read_side_writes_and_cancel_notifies_the_landlord()
    {
        await using var s=new Session(fixture); var (landlord,tenant,unit)=await s.SetupAsync(); var id=await s.CreateAsync(tenant,unit);
        var d=(await s.Service.GetAsync(tenant,false,id,default))!;
        await s.Service.DecideAsync(tenant,false,id,new(){Version=d.Version,Decision=ViewingDecision.Cancel},default);
        Assert.Equal(2,(await s.Notifications.ListAsync(landlord,1,default)).TotalCount);
        var next=await s.CreateAsync(tenant,unit); s.Clock.Now=s.Start.AddHours(1);
        Assert.Equal("Expired",(await s.Service.GetAsync(tenant,false,next,default))!.Status);
        Assert.Single((await s.Service.ListAsync(tenant,false,new(){Status="Expired"},default)).Items);
        Assert.Empty((await s.Service.ListAsync(tenant,false,new(){Status="Pending"},default)).Items);
        Assert.Equal(ViewingStatus.Pending,(await s.Db.ViewingRequests.AsNoTracking().SingleAsync(x=>x.Id==next)).Status);
    }
    [Fact]
    public async Task Histories_are_paged_and_status_filters_do_not_leak_other_tenants()
    {
        await using var s=new Session(fixture); var (_,tenant,unit)=await s.SetupAsync();
        s.Db.ViewingRequests.AddRange(Enumerable.Range(0,13).Select(i=>new ViewingRequest { RentalUnitId=unit,TenantUserId=tenant,
            PreferredStartTime=s.Start.AddHours(i),PreferredEndTime=s.Start.AddHours(i).AddMinutes(30),Status=ViewingStatus.Cancelled }));
        await s.Db.SaveChangesAsync();
        var first=await s.Service.ListAsync(tenant,false,new(){Status="Cancelled"},default);
        var second=await s.Service.ListAsync(tenant,false,new(){Page=2,Status="Cancelled"},default);
        Assert.Equal(13,first.TotalCount); Assert.Equal(12,first.Items.Count); Assert.Single(second.Items);
        Assert.Empty(first.Items.Select(x=>x.Id).Intersect(second.Items.Select(x=>x.Id)));
        Assert.Empty((await s.Service.ListAsync(await s.ActorAsync(false),false,new(),default)).Items);
    }
    [Fact]
    public async Task Notification_reading_is_owned_versioned_and_idempotent()
    {
        await using var s=new Session(fixture); var (landlord,tenant,unit)=await s.SetupAsync(); await s.CreateAsync(tenant,unit);
        var n=(await s.Notifications.ListAsync(landlord,1,default)).Items.Single();
        Assert.Equal(404,(await Assert.ThrowsAsync<OperationException>(()=>s.Notifications.MarkReadAsync(tenant,n.Id,n.Version,default))).StatusCode);
        Assert.Equal(409,(await Assert.ThrowsAsync<OperationException>(()=>s.Notifications.MarkReadAsync(landlord,n.Id,"stale",default))).StatusCode);
        await s.Notifications.MarkReadAsync(landlord,n.Id,n.Version,default); await s.Notifications.MarkReadAsync(landlord,n.Id,n.Version,default);
        Assert.Equal(0,(await s.Notifications.ListAsync(landlord,1,default)).UnreadCount);
    }
    private sealed class Clock(DateTimeOffset now) : TimeProvider { public DateTimeOffset Now=now; public override DateTimeOffset GetUtcNow()=>Now; }
    private sealed class Session : IAsyncDisposable
    {
        private readonly AsyncServiceScope scope;
        private readonly List<string> users=[];
        private readonly List<long> properties=[];
        private readonly List<long> addresses=[];
        public readonly Clock Clock;
        public KhayaMapDbContext Db=>scope.ServiceProvider.GetRequiredService<KhayaMapDbContext>();
        public IViewingService Service {get;}
        public INotificationService Notifications=>scope.ServiceProvider.GetRequiredService<INotificationService>();
        public DateTimeOffset Start {get;}
        public Session(SqlServerFixture fixture,DateTimeOffset? now=null)
        {
            scope=fixture.Services.CreateAsyncScope(); Clock=new(now??DateTimeOffset.UtcNow);
            Start=new DateTimeOffset(Clock.Now.ToOffset(TimeSpan.FromHours(2)).Date.AddDays(2).AddHours(10),TimeSpan.FromHours(2));
            Service=new ViewingService(scope.ServiceProvider.GetRequiredService<IViewingRepository>(),Clock);
        }
        public async Task<string> ActorAsync(bool landlord)
        {
            var accounts=scope.ServiceProvider.GetRequiredService<IAccountService>();
            var request=new RegisterRequest{Email=$"viewing-{Guid.NewGuid():N}@example.invalid",Password="Test-Only-Password42!",FirstName="Test",LastName="Participant",AccountType=landlord?RegistrationAccountType.Landlord:RegistrationAccountType.Tenant};
            Assert.True(await accounts.RegisterAsync(request,default)); var id=(await accounts.AuthenticateAsync(request,default))!.FindFirstValue(ClaimTypes.NameIdentifier)!;
            users.Add(id); return id;
        }
        public async Task<(string Landlord,string Tenant,long Unit)> SetupAsync() { var l=await ActorAsync(true); return(l,await ActorAsync(false),await UnitAsync(l)); }
        public async Task<long> UnitAsync(string landlord)
        {
            var a=new Address{AddressLine1="PRIVATE-ADDRESS",LocalityText="Test area",Latitude=-29.853456m,Longitude=30.987654m}; Db.Addresses.Add(a); await Db.SaveChangesAsync(); addresses.Add(a.Id);
            var p=new Property{LandlordProfileId=await Db.LandlordProfiles.Where(x=>x.UserId==landlord).Select(x=>x.Id).SingleAsync(),AddressId=a.Id,Title="Viewing test property",Description="Only an integration fixture",Status=ListingStatus.Published,PublishedAt=DateTimeOffset.UtcNow,PublicLatitude=-29.85m,PublicLongitude=30.99m};
            Db.Properties.Add(p); await Db.SaveChangesAsync(); properties.Add(p.Id);
            var u=new RentalUnit{PropertyId=p.Id,AccommodationTypeId=1,UnitName="Viewing test unit",MonthlyRent=2500,IsAvailable=true,Status=UnitStatus.Published}; Db.RentalUnits.Add(u); await Db.SaveChangesAsync(); return u.Id;
        }
        public Task<long> CreateAsync(string tenant,long unit)=>Service.CreateAsync(tenant,new(){RentalUnitId=unit,PreferredStartTime=Start,PreferredEndTime=Start.AddMinutes(30),Message="Private tenant message"},default);
        public async ValueTask DisposeAsync()
        {
            try
            {
                // Only this session's generated fixtures are removed; competing contexts own no fixtures.
                if(users.Count>0 || properties.Count>0)
                {
                    Db.ChangeTracker.Clear();
                    var units=await Db.RentalUnits.Where(x=>properties.Contains(x.PropertyId)).Select(x=>x.Id).ToArrayAsync();
                    await Db.Notifications.Where(x=>users.Contains(x.UserId)).ExecuteDeleteAsync();
                    await Db.AuditLogs.Where(x=>x.ActorUserId!=null&&users.Contains(x.ActorUserId)).ExecuteDeleteAsync();
                    await Db.ViewingRequests.Where(x=>users.Contains(x.TenantUserId)||units.Contains(x.RentalUnitId)).ExecuteDeleteAsync();
                    await Db.RentalUnits.Where(x=>properties.Contains(x.PropertyId)).ExecuteDeleteAsync();
                    await Db.Properties.Where(x=>properties.Contains(x.Id)).ExecuteDeleteAsync();
                    await Db.Addresses.Where(x=>addresses.Contains(x.Id)).ExecuteDeleteAsync();
                    await Db.UserProfiles.Where(x=>users.Contains(x.UserId)).ExecuteDeleteAsync();
                    await Db.LandlordProfiles.Where(x=>users.Contains(x.UserId)).ExecuteDeleteAsync();
                    await Db.Users.Where(x=>users.Contains(x.Id)).ExecuteDeleteAsync();
                }
            }
            finally { await scope.DisposeAsync(); }
        }
    }
}
