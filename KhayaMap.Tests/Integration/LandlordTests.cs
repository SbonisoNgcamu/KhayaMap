using System.Security.Claims;
using System.Text.Json;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using KhayaMap.Tests.Unit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KhayaMap.Tests.Integration;

[Collection("SqlServer")]
public sealed class LandlordTests(SqlServerFixture fixture)
{
    private static PropertyInfoRequest Info(string version = "new") => new() { Version = version, Title = "Garden cottage for testing", Description = "A fictional cottage used only by isolated integration tests." };
    private static PropertyLocationRequest Location(string version) => new()
    { Version = version, AddressLine1 = "PRIVATE-ADDRESS-ONLY", LocalityText = "Test Durban", Latitude = -29.853456m, Longitude = 30.987654m, SuburbId = 1 };
    private static RentalUnitRequest Unit(string version, long type) => new()
    { Version = version, UnitName = "Cottage A", Description = "A spacious fictional rental unit.", AccommodationTypeId = type, MonthlyRent = 2500.25m, DepositAmount = 3000m, AdditionalMonthlyCharges = 120.50m, Bathrooms = 1, Bedrooms = 1, IsAvailable = true };

    [Fact]
    public async Task Drafts_are_private_and_all_property_unit_and_image_reads_and_writes_require_ownership()
    {
        await using var test = new Session(fixture);
        var actor = await test.ActorAsync(); var other = await test.ActorAsync();
        var id = (await test.Service.CreateAsync(actor, Info(), default)).PropertyId;
        var p = (await test.Service.GetAsync(actor, id, default))!;
        Assert.Equal("Draft", p.Status); Assert.Null(await test.Service.GetAsync(other, id, default));
        Assert.Empty((await test.Service.GetMineAsync(other, 1, default)).Items);
        Assert.Null(await test.Scope.ServiceProvider.GetRequiredService<IPropertyDetailsService>().GetAsync(id, new(), default));
        foreach (var action in new Func<Task>[] {
            () => test.Service.UpdateInfoAsync(other,id,Info(p.Info.Version),default),
            () => test.Service.UpdateLocationAsync(other,id,Location(p.Info.Version),default),
            () => test.Service.UpdateAmenitiesAsync(other,id,new(){Version=p.Info.Version},default),
            () => test.Service.SaveUnitAsync(other,id,null,Unit(p.Info.Version,1),default),
            () => test.Service.SubmitAsync(other,id,p.Info.Version,default),
            () => test.Service.DeleteImageAsync(other,id,null,1,p.Info.Version,default) })
            Assert.Equal(404, (await Assert.ThrowsAsync<ListingOperationException>(action)).StatusCode);
        Assert.Null(await test.Service.OpenImageAsync(other,id,null,1,true,default));
        Assert.Equal(1, await test.Db.AuditLogs.CountAsync(x => x.EntityId == id.ToString() && x.Action == "PropertyCreated"));
    }

    [Fact]
    public async Task Location_unit_prices_amenities_and_availability_persist_with_private_coordinates()
    {
        await using var test = new Session(fixture); var actor = await test.ActorAsync();
        var id = (await test.Service.CreateAsync(actor,Info(),default)).PropertyId;
        var p = (await test.Service.GetAsync(actor,id,default))!;
        await test.Service.UpdateLocationAsync(actor,id,Location(p.Info.Version),default);
        p=(await test.Service.GetAsync(actor,id,default))!;
        Assert.Equal(-29.85m,p.PublicLatitude); Assert.Equal(30.99m,p.PublicLongitude); Assert.Equal(-29.853456m,p.Location.Latitude);
        var unit=Unit(p.Info.Version,1); unit.AmenityIds=[1,2];
        var unitId=await test.Service.SaveUnitAsync(actor,id,null,unit,default);
        p=(await test.Service.GetAsync(actor,id,default))!;
        await test.Service.UpdateAmenitiesAsync(actor,id,new(){Version=p.Info.Version,AmenityIds=[1,3]},default);
        p=(await test.Service.GetAsync(actor,id,default))!;
        await test.Service.UpdatePricesAsync(actor,id,unitId,new(){Version=p.Info.Version,MonthlyRent=2600.75m,DepositAmount=0,AdditionalMonthlyCharges=110.25m},default);
        p=(await test.Service.GetAsync(actor,id,default))!;
        await test.Service.UpdateAvailabilityAsync(actor,id,unitId,new(){Version=p.Info.Version,IsAvailable=false},default);
        p=(await test.Service.GetAsync(actor,id,default))!;
        Assert.Equal(new long[]{1,3},p.AmenityIds.Order()); Assert.Equal(new long[]{1,2},p.Units.Single().Details.AmenityIds.Order());
        Assert.Equal(2600.75m,p.Units.Single().Details.MonthlyRent); Assert.False(p.Units.Single().Details.IsAvailable);
        Assert.NotNull((await test.Db.RentalUnits.AsNoTracking().SingleAsync(x=>x.Id==unitId)).LastAvailabilityConfirmedAt);
    }

    [Fact]
    public async Task Invalid_references_duplicate_names_bad_prices_and_stale_versions_do_not_partially_save()
    {
        await using var test=new Session(fixture); var actor=await test.ActorAsync();
        var id=(await test.Service.CreateAsync(actor,Info(),default)).PropertyId;
        var p=(await test.Service.GetAsync(actor,id,default))!;
        var invalid=Unit(p.Info.Version,long.MaxValue);
        Assert.Equal(400,(await Assert.ThrowsAsync<ListingOperationException>(()=>test.Service.SaveUnitAsync(actor,id,null,invalid,default))).StatusCode);
        var unitId=await test.Service.SaveUnitAsync(actor,id,null,Unit(p.Info.Version,1),default);
        Assert.Equal(409,(await Assert.ThrowsAsync<ListingOperationException>(()=>test.Service.UpdateInfoAsync(actor,id,Info(p.Info.Version),default))).StatusCode);
        p=(await test.Service.GetAsync(actor,id,default))!;
        Assert.Equal(409,(await Assert.ThrowsAsync<ListingOperationException>(()=>test.Service.SaveUnitAsync(actor,id,null,Unit(p.Info.Version,1),default))).StatusCode);
        Assert.Single((await test.Service.GetAsync(actor,id,default))!.Units);
        var prices=new UnitPricesRequest { Version=p.Info.Version,MonthlyRent=-1,DepositAmount=0 };
        Assert.Equal(400,(await Assert.ThrowsAsync<ListingOperationException>(()=>test.Service.UpdatePricesAsync(actor,id,unitId,prices,default))).StatusCode);
        prices.MonthlyRent=12.345m;
        Assert.Equal(400,(await Assert.ThrowsAsync<ListingOperationException>(()=>test.Service.UpdatePricesAsync(actor,id,unitId,prices,default))).StatusCode);
        Assert.Equal(400,(await Assert.ThrowsAsync<ListingOperationException>(()=>test.Service.UpdateAmenitiesAsync(actor,id,new(){Version=p.Info.Version,AmenityIds=[long.MaxValue]},default))).StatusCode);
        Assert.Empty((await test.Service.GetAsync(actor,id,default))!.AmenityIds);
    }

    [Fact]
    public async Task Unit_identifiers_from_other_properties_cannot_be_used_to_edit_or_preview_images()
    {
        await using var test=new Session(fixture); var actor=await test.ActorAsync();
        var first=(await test.Service.CreateAsync(actor,Info(),default)).PropertyId;
        var second=(await test.Service.CreateAsync(actor,Info(),default)).PropertyId;
        var p=(await test.Service.GetAsync(actor,first,default))!;
        var unit=await test.Service.SaveUnitAsync(actor,first,null,Unit(p.Info.Version,1),default);
        var other=(await test.Service.GetAsync(actor,second,default))!;
        Assert.Equal(404,(await Assert.ThrowsAsync<ListingOperationException>(()=>test.Service.UpdatePricesAsync(actor,second,unit,new(){Version=other.Info.Version,MonthlyRent=2000},default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<ListingOperationException>(()=>test.Service.OpenImageAsync(actor,second,unit,1,true,default))).StatusCode);
    }

    [Fact]
    public async Task Image_cover_reordering_deletion_and_failed_batch_compensation_are_atomic()
    {
        await using var test=new Session(fixture); var actor=await test.ActorAsync();
        var id=(await test.Service.CreateAsync(actor,Info(),default)).PropertyId;
        var p=(await test.Service.GetAsync(actor,id,default))!;
        await test.UploadAsync(actor,id,p.Info.Version,2); p=(await test.Service.GetAsync(actor,id,default))!;
        var last=p.Images.Last(); Assert.Equal(2,p.Images.Count); Assert.Single(p.Images,x=>x.IsCoverImage);
        var preview=(await test.Service.OpenImageAsync(actor,id,null,last.Id,true,default))!; await preview.Content.DisposeAsync();
        await test.Service.ChangeImageAsync(actor,id,null,last.Id,new(){Version=p.Info.Version,AltText="Updated photo",DisplayOrder=0,IsCoverImage=true},default);
        p=(await test.Service.GetAsync(actor,id,default))!;
        Assert.Equal(last.Id,p.Images.First().Id); Assert.True(p.Images.First().IsCoverImage);
        await test.Service.DeleteImageAsync(actor,id,null,last.Id,p.Info.Version,default);
        Assert.Null(await test.Service.OpenImageAsync(actor,id,null,last.Id,false,default));
        p=(await test.Service.GetAsync(actor,id,default))!; Assert.Single(p.Images); Assert.True(p.Images.Single().IsCoverImage); Assert.Equal(0,p.Images.Single().DisplayOrder);
        var before=Directory.GetFiles(test.Root,"*",SearchOption.AllDirectories).Length;
        using var good=new MemoryStream(PhotoUploadTests.Photo()); using var bad=new MemoryStream("<script>not an image</script>"u8.ToArray());
        await Assert.ThrowsAsync<ListingOperationException>(()=>test.Service.UploadImagesAsync(actor,id,null,p.Info.Version,
            [new(good,"good.png","image/png"),new(bad,"bad.png","image/png")],default));
        Assert.Equal(before,Directory.GetFiles(test.Root,"*",SearchOption.AllDirectories).Length);
        Assert.Single((await test.Service.GetAsync(actor,id,default))!.Images);
        Assert.DoesNotContain("StorageKey",JsonSerializer.Serialize(p));
    }

    [Fact]
    public async Task Submission_requires_complete_data_locks_pending_content_and_records_audited_transitions()
    {
        await using var test=new Session(fixture); var actor=await test.ActorAsync();
        var id=(await test.Service.CreateAsync(actor,Info(),default)).PropertyId;
        var p=(await test.Service.GetAsync(actor,id,default))!;
        Assert.Equal(3,p.SubmissionIssues.Count);
        Assert.Equal(400,(await Assert.ThrowsAsync<ListingOperationException>(()=>test.Service.SubmitAsync(actor,id,p.Info.Version,default))).StatusCode);
        await test.Service.UpdateLocationAsync(actor,id,Location(p.Info.Version),default);
        p=(await test.Service.GetAsync(actor,id,default))!;
        await test.Service.SaveUnitAsync(actor,id,null,Unit(p.Info.Version,1),default);
        p=(await test.Service.GetAsync(actor,id,default))!; await test.UploadAsync(actor,id,p.Info.Version,1);
        p=(await test.Service.GetAsync(actor,id,default))!; Assert.Empty(p.SubmissionIssues);
        await test.Service.SubmitAsync(actor,id,p.Info.Version,default);
        p=(await test.Service.GetAsync(actor,id,default))!; Assert.Equal("PendingApproval",p.Status);
        Assert.Equal(409,(await Assert.ThrowsAsync<ListingOperationException>(()=>test.Service.UpdateInfoAsync(actor,id,Info(p.Info.Version),default))).StatusCode);
        Assert.Null(await test.Scope.ServiceProvider.GetRequiredService<IPropertyDetailsService>().GetAsync(id,new(),default));
        await test.Service.WithdrawAsync(actor,id,p.Info.Version,default);
        Assert.Equal("Draft",(await test.Service.GetAsync(actor,id,default))!.Status);
        Assert.Equal(2,await test.Db.ListingModerationHistory.CountAsync(x=>x.PropertyId==id));
        Assert.True(await test.Db.AuditLogs.AnyAsync(x=>x.EntityId==id.ToString()&&x.Action=="PropertySubmitted"));
    }

    [Fact]
    public async Task Published_content_edits_require_reapproval_but_availability_changes_keep_approval()
    {
        await using var test=new Session(fixture); var actor=await test.ActorAsync();
        var id=(await test.Service.CreateAsync(actor,Info(),default)).PropertyId;
        var p=(await test.Service.GetAsync(actor,id,default))!;
        var unit=await test.Service.SaveUnitAsync(actor,id,null,Unit(p.Info.Version,1),default);
        var entity=await test.Db.Properties.SingleAsync(x=>x.Id==id); entity.Status=ListingStatus.Published; entity.PublishedAt=DateTimeOffset.UtcNow;
        (await test.Db.RentalUnits.SingleAsync(x=>x.Id==unit)).Status=UnitStatus.Published; await test.Db.SaveChangesAsync();
        p=(await test.Service.GetAsync(actor,id,default))!;
        await test.Service.UpdateAvailabilityAsync(actor,id,unit,new(){Version=p.Info.Version,IsAvailable=false},default);
        p=(await test.Service.GetAsync(actor,id,default))!; Assert.Equal("Published",p.Status);
        await test.Service.UpdateInfoAsync(actor,id,Info(p.Info.Version),default);
        p=(await test.Service.GetAsync(actor,id,default))!; Assert.Equal("Draft",p.Status);
        var history=await test.Db.ListingModerationHistory.SingleAsync(x=>x.PropertyId==id);
        Assert.Equal(ListingStatus.Published,history.PreviousStatus); Assert.Equal(ListingStatus.Draft,history.NewStatus);
    }

    private sealed class Session : IAsyncDisposable
    {
        private readonly ServiceProvider provider;
        public readonly AsyncServiceScope Scope;
        public string Root { get; }=Path.Combine(Path.GetTempPath(),"KhayaMap_Landlord_Test_"+Guid.NewGuid().ToString("N"));
        public ILandlordService Service=>Scope.ServiceProvider.GetRequiredService<ILandlordService>();
        public KhayaMapDbContext Db=>Scope.ServiceProvider.GetRequiredService<KhayaMapDbContext>();
        public Session(SqlServerFixture fixture) { provider=fixture.CreateServices(overrides:new(){["PublicImages:RootPath"]=Root}); Scope=provider.CreateAsyncScope(); }
        public async Task<string> ActorAsync()
        {
            var accounts=Scope.ServiceProvider.GetRequiredService<IAccountService>();
            var request=new RegisterRequest { Email=$"landlord-{Guid.NewGuid():N}@example.invalid",Password="Test-Only-Password42!",FirstName="Test",LastName="Landlord",AccountType=RegistrationAccountType.Landlord };
            Assert.True(await accounts.RegisterAsync(request,default));
            return (await accounts.AuthenticateAsync(request,default))!.FindFirstValue(ClaimTypes.NameIdentifier)!;
        }
        public async Task UploadAsync(string actor,long id,string version,int count)
        {
            var streams=Enumerable.Range(0,count).Select(_=>new MemoryStream(PhotoUploadTests.Photo())).ToArray();
            try { await Service.UploadImagesAsync(actor,id,null,version,streams.Select(s=>new ListingUpload(s,"photo.png","image/png")).ToArray(),default); }
            finally { foreach(var stream in streams) stream.Dispose(); }
        }
        public async ValueTask DisposeAsync()
        {
            await Scope.DisposeAsync(); await provider.DisposeAsync();
            if(Directory.Exists(Root)&&Path.GetFileName(Root).StartsWith("KhayaMap_Landlord_Test_",StringComparison.Ordinal)) Directory.Delete(Root,true);
        }
    }
}
