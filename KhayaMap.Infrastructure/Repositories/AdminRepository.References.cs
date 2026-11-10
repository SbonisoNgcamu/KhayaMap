using System.Security.Cryptography;
using System.Text;
using KhayaMap.Application.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Domain.Enums;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace KhayaMap.Infrastructure.Repositories;

public sealed partial class AdminRepository
{
    public async Task<AdminReferenceOptions> OptionsAsync(string actor, CancellationToken ct)
    {
        await RequireAdminAsync(actor, ct);
        return new(await db.Provinces.OrderBy(x => x.Name).Select(x => new ReferenceOptionDto(x.Id, x.Name)).Take(20).ToListAsync(ct),
            await db.Municipalities.OrderBy(x => x.Name).Select(x => new ReferenceOptionDto(x.Id, x.Name)).Take(1000).ToListAsync(ct),
            await (from l in db.LandlordProfiles join u in db.Users on l.UserId equals u.Id
                   where !u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= Now
                   orderby l.DisplayName select new ReferenceOptionDto(l.Id, l.DisplayName + " · " + u.Email)).Take(1000).ToListAsync(ct));
    }
    private static string ReferenceVersion(AdminReferenceRow row) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(row with { Version = "" }))));
    public async Task<CommunityPage<AdminReferenceRow>> ReferencesAsync(string actor, AdminReferenceKind kind, AdminListRequest request, CancellationToken ct)
    {
        await RequireAdminAsync(actor, ct); Page(request);
        // Materialize the bounded entity query before record projection filters/orderings.
        var rows = kind switch
        {
            AdminReferenceKind.AccommodationType => await db.AccommodationTypes.Where(x => request.Search == null || x.Name.Contains(request.Search)).OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((request.Page - 1) * PageSize).Take(PageSize)
                .Select(x => new AdminReferenceRow(x.Id, x.Name, x.Description, null, "", 0, x.IsActive, "")).ToListAsync(ct),
            AdminReferenceKind.Amenity => await db.Amenities.Where(x => request.Search == null || x.Name.Contains(request.Search)).OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((request.Page - 1) * PageSize).Take(PageSize)
                .Select(x => new AdminReferenceRow(x.Id, x.Name, "", null, x.IconName, (int)x.Category, x.IsActive, "")).ToListAsync(ct),
            AdminReferenceKind.Municipality => await db.Municipalities.Where(x => request.Search == null || x.Name.Contains(request.Search)).OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((request.Page - 1) * PageSize).Take(PageSize)
                .Select(x => new AdminReferenceRow(x.Id, x.Name, "", x.ProvinceId, "", 0, true, "")).ToListAsync(ct),
            AdminReferenceKind.Suburb => await db.Suburbs.Where(x => request.Search == null || x.Name.Contains(request.Search)).OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((request.Page - 1) * PageSize).Take(PageSize)
                .Select(x => new AdminReferenceRow(x.Id, x.Name, "", x.MunicipalityId, "", 0, true, "")).ToListAsync(ct),
            _ => throw CommunityRules.Invalid("Choose a supported reference type.")
        };
        var count = kind switch
        {
            AdminReferenceKind.AccommodationType => await db.AccommodationTypes.CountAsync(x => request.Search == null || x.Name.Contains(request.Search), ct),
            AdminReferenceKind.Amenity => await db.Amenities.CountAsync(x => request.Search == null || x.Name.Contains(request.Search), ct),
            AdminReferenceKind.Municipality => await db.Municipalities.CountAsync(x => request.Search == null || x.Name.Contains(request.Search), ct),
            _ => await db.Suburbs.CountAsync(x => request.Search == null || x.Name.Contains(request.Search), ct)
        };
        return new(rows.Select(x => x with { Version = ReferenceVersion(x) }).ToArray(), count, request.Page, PageSize);
    }
    public Task SaveReferenceAsync(string actor, AdminReferenceKind kind, long? id, AdminReferenceRequest request, CancellationToken ct)
    {
        CommunityRules.Validate(request);
        if (!Enum.IsDefined(kind)) throw CommunityRules.Invalid("Choose a supported reference type.");
        var name = request.Name.Trim();
        if (name.Length < 2 || kind is AdminReferenceKind.AccommodationType or AdminReferenceKind.Amenity && name.Length > 100)
            throw CommunityRules.Invalid("Use a reference name between 2 and 100 characters (150 for locations).");
        return WriteAsync(actor, "reference:" + kind, async () =>
        {
            if (id.HasValue)
            {
                // Filter before constructor projection, preserving SQL translation.
                AdminReferenceRow? old = kind switch
                {
                    AdminReferenceKind.AccommodationType => await db.AccommodationTypes.Where(x => x.Id == id).Select(x => new AdminReferenceRow(x.Id, x.Name, x.Description, null, "", 0, x.IsActive, "")).SingleOrDefaultAsync(ct),
                    AdminReferenceKind.Amenity => await db.Amenities.Where(x => x.Id == id).Select(x => new AdminReferenceRow(x.Id, x.Name, "", null, x.IconName, (int)x.Category, x.IsActive, "")).SingleOrDefaultAsync(ct),
                    AdminReferenceKind.Municipality => await db.Municipalities.Where(x => x.Id == id).Select(x => new AdminReferenceRow(x.Id, x.Name, "", x.ProvinceId, "", 0, true, "")).SingleOrDefaultAsync(ct),
                    _ => await db.Suburbs.Where(x => x.Id == id).Select(x => new AdminReferenceRow(x.Id, x.Name, "", x.MunicipalityId, "", 0, true, "")).SingleOrDefaultAsync(ct)
                };
                if (old is null) throw CommunityRules.Missing();
                if (ReferenceVersion(old) != request.Version) throw CommunityRules.Conflict("This reference changed. Reload before saving.");
            }
            Entity entity;
            switch (kind)
            {
                case AdminReferenceKind.AccommodationType:
                    var type = id.HasValue ? await db.AccommodationTypes.SingleAsync(x => x.Id == id, ct) : new AccommodationType();
                    if (!request.IsActive && await (from u in db.RentalUnits join p in db.Properties on u.PropertyId equals p.Id where u.AccommodationTypeId == type.Id && u.Status == UnitStatus.Published && p.Status == ListingStatus.Published select u.Id).AnyAsync(ct))
                        throw CommunityRules.Conflict("Move affected published listings back to draft before disabling their accommodation type.");
                    type.Name = name; type.Description = request.Description.Trim(); type.IsActive = request.IsActive; entity = type; if (!id.HasValue) db.AccommodationTypes.Add(type); break;
                case AdminReferenceKind.Amenity:
                    var amenity = id.HasValue ? await db.Amenities.SingleAsync(x => x.Id == id, ct) : new Amenity();
                    if (!request.IsActive && (await (from link in db.PropertyAmenities join p in db.Properties on link.PropertyId equals p.Id where link.AmenityId == amenity.Id && p.Status == ListingStatus.Published select p.Id).AnyAsync(ct) ||
                        await (from link in db.RentalUnitAmenities join u in db.RentalUnits on link.RentalUnitId equals u.Id join p in db.Properties on u.PropertyId equals p.Id where link.AmenityId == amenity.Id && p.Status == ListingStatus.Published select p.Id).AnyAsync(ct)))
                        throw CommunityRules.Conflict("Remove this amenity from published listings before disabling it.");
                    amenity.Name = name; amenity.IconName = request.IconName; amenity.Category = (AmenityCategory)request.Category; amenity.IsActive = request.IsActive; entity = amenity; if (!id.HasValue) db.Amenities.Add(amenity); break;
                case AdminReferenceKind.Municipality:
                    if (!await db.Provinces.AnyAsync(x => x.Id == request.ParentId, ct)) throw CommunityRules.Invalid("Choose an existing province.");
                    var municipality = id.HasValue ? await db.Municipalities.SingleAsync(x => x.Id == id, ct) : new Municipality();
                    municipality.Name = name; municipality.ProvinceId = request.ParentId!.Value; entity = municipality; if (!id.HasValue) db.Municipalities.Add(municipality); break;
                default:
                    if (!await db.Municipalities.AnyAsync(x => x.Id == request.ParentId, ct)) throw CommunityRules.Invalid("Choose an existing municipality.");
                    var suburb = id.HasValue ? await db.Suburbs.SingleAsync(x => x.Id == id, ct) : new Suburb();
                    suburb.Name = name; suburb.MunicipalityId = request.ParentId!.Value; entity = suburb; if (!id.HasValue) db.Suburbs.Add(suburb); break;
            }
            await db.SaveChangesAsync(ct);
            AuditEvent(actor, id.HasValue ? "ReferenceUpdated" : "ReferenceCreated", kind.ToString(), entity.Id.ToString(), new { Name = name, request.IsActive, request.ParentId });
        }, ct);
    }
}
