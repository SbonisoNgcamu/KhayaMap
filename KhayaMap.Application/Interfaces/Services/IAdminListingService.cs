namespace KhayaMap.Application.Interfaces.Services;

// Separate registration/access scope; ordinary landlord endpoints retain ownership checks.
public interface IAdminListingService : ILandlordService;
