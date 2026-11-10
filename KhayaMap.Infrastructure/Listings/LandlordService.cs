using System.ComponentModel.DataAnnotations;
using System.Globalization;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Infrastructure.Data;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KhayaMap.Infrastructure.Listings;

public class LandlordService(KhayaMapDbContext db, IFileStorageService storage, ILogger<LandlordService> logger) : ILandlordService
{
    protected KhayaMapDbContext Context => db;
    protected virtual IQueryable<Property> Owned(string actor) => from p in db.Properties
        join landlord in db.LandlordProfiles on p.LandlordProfileId equals landlord.Id
        where landlord.UserId == actor select p;

    public async Task<LandlordDashboardResponse> GetMineAsync(string actor, int page, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 10000);
        var query = Owned(actor).AsNoTracking();
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.UpdatedAt).ThenBy(x => x.Id).Skip((page - 1) * 12).Take(12)
            .Select(p => new LandlordListingCard(p.Id, p.Title, db.Addresses.Where(a => a.Id == p.AddressId).Select(a => a.LocalityText).First(),
                p.Status.ToString(), db.RentalUnits.Count(u => u.PropertyId == p.Id),
                db.RentalUnits.Count(u => u.PropertyId == p.Id && u.IsAvailable), p.UpdatedAt)).ToListAsync(ct);
        return new(items, count, page, 12);
    }

    public async Task<LandlordOptionsResponse> GetOptionsAsync(CancellationToken ct) => new(
        await db.AccommodationTypes.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Take(100).Select(x => new ReferenceOptionDto(x.Id, x.Name)).ToListAsync(ct),
        await db.Amenities.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Take(100).Select(x => new ReferenceOptionDto(x.Id, x.Name)).ToListAsync(ct),
        await (from suburb in db.Suburbs.AsNoTracking() join m in db.Municipalities on suburb.MunicipalityId equals m.Id
               join p in db.Provinces on m.ProvinceId equals p.Id orderby p.Name, m.Name, suburb.Name
               select new ManagedAreaOption(suburb.Id, suburb.Name + ", " + m.Name + ", " + p.Name)).Take(1000).ToListAsync(ct));

    public async Task<ManagedPropertyResponse?> GetAsync(string actor, long id, CancellationToken ct)
    {
        var p = await Owned(actor).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        var address = await db.Addresses.AsNoTracking().SingleAsync(x => x.Id == p.AddressId, ct);
        var units = await db.RentalUnits.AsNoTracking().Where(x => x.PropertyId == id).OrderBy(x => x.Id).Take(50).ToListAsync(ct);
        var unitIds = units.Select(x => x.Id).ToArray();
        var unitAmenities = await db.RentalUnitAmenities.AsNoTracking().Where(x => unitIds.Contains(x.RentalUnitId)).ToListAsync(ct);
        var propertyAmenities = await db.PropertyAmenities.AsNoTracking().Where(x => x.PropertyId == id).Select(x => x.AmenityId).ToArrayAsync(ct);
        var images = await db.PropertyImages.AsNoTracking().Where(x => x.PropertyId == id).OrderBy(x => x.DisplayOrder)
            .Select(x => new ManagedImageResponse(x.Id, null, x.AltText, x.IsCoverImage, x.DisplayOrder)).Take(20).ToListAsync(ct);
        var unitImages = await db.RentalUnitImages.AsNoTracking().Where(x => unitIds.Contains(x.RentalUnitId)).OrderBy(x => x.DisplayOrder)
            .Select(x => new ManagedImageResponse(x.Id, x.RentalUnitId, x.AltText, x.IsCoverImage, x.DisplayOrder)).Take(250).ToListAsync(ct);
        var version = Version(p);
        var info = new PropertyInfoRequest { Title = p.Title, Description = p.Description, Version = version };
        var location = new PropertyLocationRequest { Version = version, AddressLine1 = address.AddressLine1 ?? "", AddressLine2 = address.AddressLine2,
            SuburbId = address.SuburbId, LocalityText = address.LocalityText, PostalCode = address.PostalCode,
            Latitude = address.Latitude == 0 ? -29.83m : address.Latitude, Longitude = address.Longitude == 0 ? 30.98m : address.Longitude };
        var mapped = units.Select(u => new ManagedUnitResponse(u.Id, u.Status.ToString(), new RentalUnitRequest
        {
            Version = version, UnitName = u.UnitName, Description = u.Description, AccommodationTypeId = u.AccommodationTypeId,
            MonthlyRent = u.MonthlyRent, DepositAmount = u.DepositAmount, AdditionalMonthlyCharges = u.AdditionalMonthlyCharges,
            Bedrooms = u.Bedrooms, Bathrooms = u.Bathrooms, MaximumOccupants = u.MaximumOccupants, IsFurnished = u.IsFurnished,
            IsAvailable = u.IsAvailable, AvailableFrom = Date(u.AvailableFrom),
            AmenityIds = unitAmenities.Where(a => a.RentalUnitId == u.Id).Select(a => a.AmenityId).ToArray()
        }, unitImages.Where(i => i.UnitId == u.Id).ToArray())).ToArray();
        return new(id, p.Status.ToString(), info, location, p.PublicLatitude, p.PublicLongitude, propertyAmenities, mapped, images,
            await SubmissionIssuesAsync(p, ct));
    }

    public async Task<ListingMutationResponse> CreateAsync(string actor, PropertyInfoRequest request, CancellationToken ct)
    {
        Check(request);
        var landlord = await db.LandlordProfiles.SingleOrDefaultAsync(x => x.UserId == actor, ct) ?? throw Missing();
        if (await db.Properties.CountAsync(x => x.LandlordProfileId == landlord.Id, ct) >= 200)
            throw new ListingOperationException(400, "This account has reached the 200-property limit.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var address = new Address(); db.Addresses.Add(address); await db.SaveChangesAsync(ct);
        var p = new Property { LandlordProfileId = landlord.Id, AddressId = address.Id, Title = request.Title.Trim(), Description = request.Description.Trim() };
        db.Properties.Add(p); await db.SaveChangesAsync(ct);
        Audit(actor, p.Id, "PropertyCreated"); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return new(p.Id);
    }

    public Task UpdateInfoAsync(string actor, long id, PropertyInfoRequest request, CancellationToken ct)
    {
        Check(request);
        return MutateAsync(actor, id, request.Version, "PropertyDetailsUpdated", true, async p =>
        { p.Title = request.Title.Trim(); p.Description = request.Description.Trim(); await Task.CompletedTask; }, ct);
    }

    public Task UpdateLocationAsync(string actor, long id, PropertyLocationRequest request, CancellationToken ct)
    {
        Check(request);
        return MutateAsync(actor, id, request.Version, "PropertyLocationUpdated", true, async p =>
        {
            if (request.SuburbId.HasValue && !await db.Suburbs.AnyAsync(x => x.Id == request.SuburbId, ct)) throw Invalid("Select an available suburb.");
            var a = await db.Addresses.SingleAsync(x => x.Id == p.AddressId, ct);
            a.AddressLine1 = request.AddressLine1.Trim(); a.AddressLine2 = Clean(request.AddressLine2); a.LocalityText = request.LocalityText.Trim();
            a.SuburbId = request.SuburbId; a.PostalCode = Clean(request.PostalCode); a.Latitude = request.Latitude; a.Longitude = request.Longitude;
            a.LocationAccuracy = LocationAccuracy.Exact;
            p.PublicLatitude = decimal.Round(request.Latitude, 2, MidpointRounding.AwayFromZero); p.PublicLongitude = decimal.Round(request.Longitude, 2, MidpointRounding.AwayFromZero);
            p.PublicLocationVisibility = LocationVisibility.Approximate;
        }, ct);
    }

    public async Task<long> SaveUnitAsync(string actor, long id, long? unitId, RentalUnitRequest request, CancellationToken ct)
    {
        Check(request); long savedId = 0;
        await MutateAsync(actor, id, request.Version, unitId.HasValue ? "UnitUpdated" : "UnitCreated", true, async p =>
        {
            if (!await db.AccommodationTypes.AnyAsync(x => x.Id == request.AccommodationTypeId && x.IsActive, ct)) throw Invalid("Select an active accommodation type.");
            await CheckAmenitiesAsync(request.AmenityIds, ct);
            RentalUnit unit;
            if (unitId.HasValue) unit = await UnitAsync(id, unitId.Value, ct);
            else
            {
                if (await db.RentalUnits.CountAsync(x => x.PropertyId == id, ct) >= 50) throw Invalid("A property can have at most 50 rental units.");
                unit = new RentalUnit { PropertyId = id }; db.RentalUnits.Add(unit);
            }
            if (unit.Status is UnitStatus.Suspended or UnitStatus.Archived) throw new ListingOperationException(409, "This unit cannot be edited.");
            unit.UnitName = request.UnitName.Trim(); unit.Description = request.Description.Trim(); unit.AccommodationTypeId = request.AccommodationTypeId;
            unit.MonthlyRent = request.MonthlyRent; unit.DepositAmount = request.DepositAmount; unit.AdditionalMonthlyCharges = request.AdditionalMonthlyCharges;
            unit.Bedrooms = request.Bedrooms; unit.Bathrooms = request.Bathrooms; unit.MaximumOccupants = request.MaximumOccupants; unit.IsFurnished = request.IsFurnished;
            unit.IsAvailable = request.IsAvailable; unit.AvailableFrom = FromDate(request.AvailableFrom);
            unit.LastAvailabilityConfirmedAt = DateTimeOffset.UtcNow; unit.Status = UnitStatus.Draft;
            await db.SaveChangesAsync(ct); savedId = unit.Id;
            db.RentalUnitAmenities.RemoveRange(await db.RentalUnitAmenities.Where(x => x.RentalUnitId == unit.Id).ToListAsync(ct));
            await db.SaveChangesAsync(ct);
            db.RentalUnitAmenities.AddRange(request.AmenityIds.Distinct().Select(a => new RentalUnitAmenity { RentalUnitId = unit.Id, AmenityId = a }));
        }, ct);
        return savedId;
    }

    public Task UpdatePricesAsync(string actor, long id, long unitId, UnitPricesRequest request, CancellationToken ct)
    {
        Check(request);
        return MutateAsync(actor, id, request.Version, "UnitPricesUpdated", true, async p =>
        {
            var u = await UnitAsync(id, unitId, ct);
            u.MonthlyRent = request.MonthlyRent; u.DepositAmount = request.DepositAmount; u.AdditionalMonthlyCharges = request.AdditionalMonthlyCharges;
        }, ct);
    }

    public Task UpdateAvailabilityAsync(string actor, long id, long unitId, UnitAvailabilityRequest request, CancellationToken ct)
    {
        Check(request);
        return MutateAsync(actor, id, request.Version, "UnitAvailabilityConfirmed", false, async p =>
        {
            var u = await UnitAsync(id, unitId, ct);
            u.IsAvailable = request.IsAvailable; u.AvailableFrom = FromDate(request.AvailableFrom); u.LastAvailabilityConfirmedAt = DateTimeOffset.UtcNow;
        }, ct);
    }

    public Task UpdateAmenitiesAsync(string actor, long id, ListingAmenitiesRequest request, CancellationToken ct)
    {
        Check(request);
        return MutateAsync(actor, id, request.Version, "PropertyAmenitiesUpdated", true, async p =>
        {
            await CheckAmenitiesAsync(request.AmenityIds, ct);
            db.PropertyAmenities.RemoveRange(await db.PropertyAmenities.Where(x => x.PropertyId == id).ToListAsync(ct));
            await db.SaveChangesAsync(ct);
            db.PropertyAmenities.AddRange(request.AmenityIds.Distinct().Select(a => new PropertyAmenity { PropertyId = id, AmenityId = a }));
        }, ct);
    }

    public async Task UploadImagesAsync(string actor, long id, long? unitId, string version, IReadOnlyList<ListingUpload> files, CancellationToken ct)
    {
        if (files.Count is < 1 or > 5) throw Invalid("Choose between one and five photos per upload.");
        var saved = new List<string>();
        try
        {
            await MutateAsync(actor, id, version, "ListingPhotosUploaded", true, async p =>
            {
                var rows = await ImagesAsync(id, unitId, ct);
                if (rows.Count + files.Count > (unitId.HasValue ? 5 : 20)) throw Invalid(unitId.HasValue ? "A unit can have up to five photos." : "A property can have up to 20 photos.");
                var order = rows.Count == 0 ? 0 : rows.Max(x => x.Order) + 1;
                var cover = rows.All(x => !x.Cover);
                foreach (var file in files)
                {
                    var key = await storage.SaveImageAsync(file.Content, file.FileName, file.ContentType, ct); saved.Add(key);
                    if (unitId.HasValue) db.RentalUnitImages.Add(new RentalUnitImage { RentalUnitId = unitId.Value, StorageKey = key, AltText = "Rental unit photo", DisplayOrder = order++, IsCoverImage = cover });
                    else db.PropertyImages.Add(new PropertyImage { PropertyId = id, StorageKey = key, AltText = "Property photo", DisplayOrder = order++, IsCoverImage = cover });
                    cover = false;
                }
            }, ct);
        }
        catch
        {
            foreach (var key in saved) await CleanupAsync(key);
            throw;
        }
    }

    public Task ChangeImageAsync(string actor, long id, long? unitId, long imageId, ListingImageChangeRequest request, CancellationToken ct)
    {
        Check(request);
        return MutateAsync(actor, id, request.Version, "ListingPhotoUpdated", true, async p =>
        {
            var rows = await ImagesAsync(id, unitId, ct); var image = rows.SingleOrDefault(x => x.Id == imageId) ?? throw Missing();
            var cover = request.IsCoverImage ? image : rows.FirstOrDefault(x => x.Cover && x.Id != imageId) ?? rows.FirstOrDefault(x => x.Id != imageId) ?? image;
            rows.Remove(image); rows.Insert(Math.Min(request.DisplayOrder, rows.Count), image);
            await ResetOrderAsync(rows, ct);
            image.Alt = request.AltText.Trim(); cover.Cover = true;
        }, ct);
    }

    public async Task DeleteImageAsync(string actor, long id, long? unitId, long imageId, string version, CancellationToken ct)
    {
        string key = "";
        await MutateAsync(actor, id, version, "ListingPhotoDeleted", true, async p =>
        {
            var rows = await ImagesAsync(id, unitId, ct); var image = rows.SingleOrDefault(x => x.Id == imageId) ?? throw Missing();
            key = image.Key; db.Remove(image.Entity); rows.Remove(image);
            await db.SaveChangesAsync(ct); await ResetOrderAsync(rows, ct);
            if (rows.Count > 0) rows[0].Cover = true;
        }, ct);
        await CleanupAsync(key); // Removing the database association immediately revokes all read access.
    }

    public async Task<StoredPublicImage?> OpenImageAsync(string actor, long id, long? unitId, long imageId, bool thumbnail, CancellationToken ct)
    {
        if (!await Owned(actor).AsNoTracking().AnyAsync(x => x.Id == id, ct)) return null;
        var key = (await ImagesAsync(id, unitId, ct)).SingleOrDefault(x => x.Id == imageId)?.Key;
        if (key is null) return null;
        return thumbnail ? await storage.OpenThumbnailAsync(key, ct) ?? await storage.OpenPublicImageAsync(key, ct)
            : await storage.OpenPublicImageAsync(key, ct);
    }

    public Task SubmitAsync(string actor, long id, string version, CancellationToken ct)
        => MutateAsync(actor, id, version, "PropertySubmitted", false, async p =>
        {
            if (p.Status is not (ListingStatus.Draft or ListingStatus.Rejected)) throw new ListingOperationException(409, "Only draft or rejected listings can be submitted.");
            var issues = await SubmissionIssuesAsync(p, ct);
            if (issues.Count > 0) throw Invalid(string.Join(" ", issues));
            Transition(actor, p, ListingStatus.PendingApproval, "Listing submitted for approval.");
        }, ct);

    public Task WithdrawAsync(string actor, long id, string version, CancellationToken ct)
        => MutateAsync(actor, id, version, "PropertyWithdrawn", false, p =>
        {
            if (p.Status != ListingStatus.PendingApproval) throw new ListingOperationException(409, "Only a pending listing can be withdrawn.");
            Transition(actor, p, ListingStatus.Draft, "Submission withdrawn to make changes.");
            return Task.CompletedTask;
        }, ct, allowPending: true);

    private async Task MutateAsync(string actor, long id, string version, string action, bool contentChange, Func<Property, Task> operation, CancellationToken ct, bool allowPending = false)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var p = await Owned(actor).SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing();
            if (Version(p) != version) throw new ListingOperationException(409, "This property changed in another session. Reload it before saving again.");
            if (p.Status is ListingStatus.Suspended or ListingStatus.Archived || p.Status == ListingStatus.PendingApproval && !allowPending)
                throw new ListingOperationException(409, "This listing cannot be edited while in its current status. Withdraw a pending submission first.");
            await operation(p);
            if (contentChange && p.Status == ListingStatus.Published)
                Transition(actor, p, ListingStatus.Draft, "Published content changed; approval is required again.");
            p.UpdatedAt = DateTimeOffset.UtcNow;
            db.Entry(p).Property(x => x.UpdatedAt).IsModified = true;
            Audit(actor, id, action);
            await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); throw new ListingOperationException(409, "This property changed. Reload before saving."); }
        catch (DbUpdateException exception) when (exception.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 or 1205 })
        { db.ChangeTracker.Clear(); throw new ListingOperationException(409, "A unit name or photo order conflicts with another change. Reload and try again."); }
        catch { db.ChangeTracker.Clear(); throw; }
    }

    private async Task<IReadOnlyList<string>> SubmissionIssuesAsync(Property p, CancellationToken ct)
    {
        var issues = new List<string>();
        var address = await db.Addresses.AsNoTracking().SingleAsync(x => x.Id == p.AddressId, ct);
        if (string.IsNullOrWhiteSpace(address.AddressLine1) || string.IsNullOrWhiteSpace(address.LocalityText)
            || address.Latitude is < -35 or > -22 || address.Longitude is < 16 or > 33) issues.Add("Save the private address and location pin.");
        var units = await db.RentalUnits.AsNoTracking().Where(x => x.PropertyId == p.Id).ToListAsync(ct);
        if (!units.Any(x => x.IsAvailable && x.Status is UnitStatus.Draft or UnitStatus.Published)) issues.Add("Add at least one available rental unit.");
        var typeIds = units.Select(x => x.AccommodationTypeId).Distinct().ToArray();
        if (await db.AccommodationTypes.CountAsync(x => typeIds.Contains(x.Id) && x.IsActive, ct) != typeIds.Length) issues.Add("Choose active accommodation types for every unit.");
        var coverKey = await db.PropertyImages.Where(x => x.PropertyId == p.Id && x.IsCoverImage).Select(x => x.StorageKey).FirstOrDefaultAsync(ct);
        var cover = coverKey is null ? null : await storage.OpenPublicImageAsync(coverKey, ct);
        if (cover is null) issues.Add("Upload a readable property photo and select a cover.");
        else await cover.Content.DisposeAsync();
        return issues;
    }

    private async Task<RentalUnit> UnitAsync(long propertyId, long unitId, CancellationToken ct)
    {
        var unit = await db.RentalUnits.SingleOrDefaultAsync(x => x.PropertyId == propertyId && x.Id == unitId, ct) ?? throw Missing();
        if (unit.Status is UnitStatus.Suspended or UnitStatus.Archived) throw new ListingOperationException(409, "This unit cannot be edited.");
        return unit;
    }
    private async Task CheckAmenitiesAsync(long[] ids, CancellationToken ct)
    {
        if (ids.Length > 50 || ids.Any(x => x <= 0) || await db.Amenities.CountAsync(x => ids.Distinct().Contains(x.Id) && x.IsActive, ct) != ids.Distinct().Count())
            throw Invalid("Select available amenities.");
    }
    private async Task<List<ImageRow>> ImagesAsync(long id, long? unitId, CancellationToken ct)
    {
        if (unitId.HasValue)
        {
            await UnitAsync(id, unitId.Value, ct);
            return (await db.RentalUnitImages.Where(x => x.RentalUnitId == unitId).OrderBy(x => x.DisplayOrder).Take(5).ToListAsync(ct)).Select(x => new ImageRow(x)).ToList();
        }
        return (await db.PropertyImages.Where(x => x.PropertyId == id).OrderBy(x => x.DisplayOrder).Take(20).ToListAsync(ct)).Select(x => new ImageRow(x)).ToList();
    }
    private async Task ResetOrderAsync(List<ImageRow> rows, CancellationToken ct)
    {
        // Stage outside the final range to avoid unique-index collisions while swapping positions/covers.
        foreach (var row in rows) { row.Order += 1000; row.Cover = false; }
        await db.SaveChangesAsync(ct);
        for (var i = 0; i < rows.Count; i++) rows[i].Order = i;
    }
    private void Transition(string actor, Property p, ListingStatus status, string reason)
    {
        db.ListingModerationHistory.Add(new() { PropertyId = p.Id, PreviousStatus = p.Status, NewStatus = status, ActionByUserId = actor, Reason = reason });
        p.Status = status; p.PublishedAt = null;
    }
    private void Audit(string actor, long id, string action) => db.AuditLogs.Add(new() { ActorUserId = actor, Action = action, EntityType = "Property", EntityId = id.ToString(CultureInfo.InvariantCulture) });
    private async Task CleanupAsync(string key)
    {
        try { await storage.DeleteImageAsync(key, CancellationToken.None); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { logger.LogWarning("An unreferenced listing image needs cleanup ({ErrorType}).", exception.GetType().Name); }
    }
    private static void Check(object request)
    {
        var results = new List<ValidationResult>();
        if (!Validator.TryValidateObject(request, new ValidationContext(request), results, true)) throw Invalid(string.Join(" ", results.Select(x => x.ErrorMessage)));
    }
    private static string Version(ConcurrentEntity entity) => Convert.ToBase64String(entity.RowVersion);
    private static ListingOperationException Missing() => new(404, "This listing resource is unavailable.");
    private static ListingOperationException Invalid(string message) => new(400, message);
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static DateOnly? Date(DateTimeOffset? date) => date.HasValue ? DateOnly.FromDateTime(date.Value.ToOffset(TimeSpan.FromHours(2)).DateTime) : null;
    private static DateTimeOffset? FromDate(DateOnly? date) => date.HasValue ? new DateTimeOffset(date.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(2)) : null;

    private sealed class ImageRow
    {
        private readonly PropertyImage? property;
        private readonly RentalUnitImage? unit;
        public ImageRow(PropertyImage image) => property = image;
        public ImageRow(RentalUnitImage image) => unit = image;
        public ConcurrentEntity Entity => (ConcurrentEntity?)property ?? unit!;
        public long Id => Entity.Id;
        public string Key => property?.StorageKey ?? unit!.StorageKey;
        public string Alt { get => property?.AltText ?? unit!.AltText; set { if (property is not null) property.AltText = value; else unit!.AltText = value; } }
        public int Order { get => property?.DisplayOrder ?? unit!.DisplayOrder; set { if (property is not null) property.DisplayOrder = value; else unit!.DisplayOrder = value; } }
        public bool Cover { get => property?.IsCoverImage ?? unit!.IsCoverImage; set { if (property is not null) property.IsCoverImage = value; else unit!.IsCoverImage = value; } }
    }
}
