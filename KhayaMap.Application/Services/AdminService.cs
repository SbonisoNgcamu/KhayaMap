using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Services;

public sealed class AdminService(IAdminRepository repository) : IAdminService
{
    public Task<AdminDashboardResponse> DashboardAsync(string actor, CancellationToken ct) => repository.DashboardAsync(actor, ct);
    public Task<CommunityPage<AdminPropertyRow>> PropertiesAsync(string actor, AdminListRequest request, CancellationToken ct)
    { CommunityRules.Validate(request); return repository.PropertiesAsync(actor, request, ct); }
    public Task<AdminPropertyResponse?> PropertyAsync(string actor, long id, CancellationToken ct) => repository.PropertyAsync(actor, id, ct);
    public Task<long> CreatePropertyAsync(string actor, AdminCreatePropertyRequest request, CancellationToken ct)
    {
        CommunityRules.Validate(request);
        if (request.Title.Trim().Length < 5 || request.Description.Trim().Length < 20) throw CommunityRules.Invalid("Provide a title of at least five characters and a description of at least twenty.");
        return repository.CreatePropertyAsync(actor, request, ct);
    }
    public Task ModeratePropertyAsync(string actor, long id, ModerateListingRequest request, CancellationToken ct)
    { _ = AdminRules.Reason(request); return repository.ModeratePropertyAsync(actor, id, request, ct); }
    public Task<CommunityPage<AdminVerificationRow>> VerificationsAsync(string actor, AdminListRequest request, CancellationToken ct)
    { CommunityRules.Validate(request); return repository.VerificationsAsync(actor, request, ct); }
    public Task VerifyAsync(string actor, long id, VerifyLandlordRequest request, CancellationToken ct)
    { _ = AdminRules.Reason(request); return repository.VerifyAsync(actor, id, request, ct); }
    public Task<LandlordVerificationStatusResponse> MyVerificationAsync(string actor, CancellationToken ct) => repository.MyVerificationAsync(actor, ct);
    public Task RequestVerificationAsync(string actor, CancellationToken ct) => repository.RequestVerificationAsync(actor, ct);
    public Task<CommunityPage<AdminReportRow>> ReportsAsync(string actor, AdminListRequest request, CancellationToken ct)
    { CommunityRules.Validate(request); return repository.ReportsAsync(actor, request, ct); }
    public Task ResolveAsync(string actor, long id, ResolveReportRequest request, CancellationToken ct)
    { _ = AdminRules.Reason(request); return repository.ResolveAsync(actor, id, request, ct); }
    public Task<CommunityPage<AdminUserRow>> UsersAsync(string actor, AdminListRequest request, CancellationToken ct)
    { CommunityRules.Validate(request); return repository.UsersAsync(actor, request, ct); }
    public Task ModerateUserAsync(string actor, string id, ModerateUserRequest request, CancellationToken ct)
    { _ = AdminRules.Reason(request); return repository.ModerateUserAsync(actor, id, request, ct); }
    public Task<CommunityPage<AdminAuditRow>> AuditAsync(string actor, AdminListRequest request, CancellationToken ct)
    { CommunityRules.Validate(request); return repository.AuditAsync(actor, request, ct); }
    public Task<AdminReferenceOptions> OptionsAsync(string actor, CancellationToken ct) => repository.OptionsAsync(actor, ct);
    public Task<CommunityPage<AdminReferenceRow>> ReferencesAsync(string actor, AdminReferenceKind kind, AdminListRequest request, CancellationToken ct)
    { CommunityRules.Validate(request); return repository.ReferencesAsync(actor, kind, request, ct); }
    public Task SaveReferenceAsync(string actor, AdminReferenceKind kind, long? id, AdminReferenceRequest request, CancellationToken ct)
    { CommunityRules.Validate(request); return repository.SaveReferenceAsync(actor, kind, id, request, ct); }
}
