using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Interfaces.Repositories;

public interface IAdminRepository
{
    Task<AdminDashboardResponse> DashboardAsync(string actor, CancellationToken ct);
    Task<CommunityPage<AdminPropertyRow>> PropertiesAsync(string actor, AdminListRequest request, CancellationToken ct);
    Task<AdminPropertyResponse?> PropertyAsync(string actor, long id, CancellationToken ct);
    Task<long> CreatePropertyAsync(string actor, AdminCreatePropertyRequest request, CancellationToken ct);
    Task ModeratePropertyAsync(string actor, long id, ModerateListingRequest request, CancellationToken ct);
    Task<CommunityPage<AdminVerificationRow>> VerificationsAsync(string actor, AdminListRequest request, CancellationToken ct);
    Task VerifyAsync(string actor, long id, VerifyLandlordRequest request, CancellationToken ct);
    Task<LandlordVerificationStatusResponse> MyVerificationAsync(string actor, CancellationToken ct);
    Task RequestVerificationAsync(string actor, CancellationToken ct);
    Task<CommunityPage<AdminReportRow>> ReportsAsync(string actor, AdminListRequest request, CancellationToken ct);
    Task ResolveAsync(string actor, long id, ResolveReportRequest request, CancellationToken ct);
    Task<CommunityPage<AdminUserRow>> UsersAsync(string actor, AdminListRequest request, CancellationToken ct);
    Task ModerateUserAsync(string actor, string id, ModerateUserRequest request, CancellationToken ct);
    Task<CommunityPage<AdminAuditRow>> AuditAsync(string actor, AdminListRequest request, CancellationToken ct);
    Task<AdminReferenceOptions> OptionsAsync(string actor, CancellationToken ct);
    Task<CommunityPage<AdminReferenceRow>> ReferencesAsync(string actor, AdminReferenceKind kind, AdminListRequest request, CancellationToken ct);
    Task SaveReferenceAsync(string actor, AdminReferenceKind kind, long? id, AdminReferenceRequest request, CancellationToken ct);
}
