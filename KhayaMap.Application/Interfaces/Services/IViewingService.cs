using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Interfaces.Services;

public interface IViewingService
{
    Task<ViewingTargetResponse?> GetTargetAsync(string tenant, long unitId, CancellationToken ct);
    Task<long> CreateAsync(string tenant, CreateViewingRequest request, CancellationToken ct);
    Task<ViewingListResponse> ListAsync(string actor, bool landlord, ViewingListRequest request, CancellationToken ct);
    Task<ViewingResponse?> GetAsync(string actor, bool landlord, long id, CancellationToken ct);
    Task DecideAsync(string actor, bool landlord, long id, DecideViewingRequest request, CancellationToken ct);
}
