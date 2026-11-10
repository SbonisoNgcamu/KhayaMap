using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Domain.Entities;
using KhayaMap.Infrastructure.Data;
using Microsoft.Extensions.Logging;

namespace KhayaMap.Infrastructure.Listings;

public sealed class AdminListingService(KhayaMapDbContext db, IFileStorageService storage, ILogger<LandlordService> logger)
    : LandlordService(db, storage, logger), IAdminListingService
{
    protected override IQueryable<Property> Owned(string actor) => Context.Properties.Where(p => !p.IsDemonstration &&
        (from link in Context.UserRoles join role in Context.Roles on link.RoleId equals role.Id
         where link.UserId == actor && role.Name == "Administrator" select link.UserId).Any());
}
