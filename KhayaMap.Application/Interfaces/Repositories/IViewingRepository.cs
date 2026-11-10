using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Interfaces.Repositories;

public interface IViewingRepository
{
    Task<ViewingTargetResponse?> GetTargetAsync(string tenant, long unitId, CancellationToken ct);
    Task<long> CreateAsync(string tenant, CreateViewingRequest request, DateTimeOffset now, CancellationToken ct);
    Task<ViewingListResponse> ListAsync(string actor, bool landlord, ViewingListRequest request, DateTimeOffset now, CancellationToken ct);
    Task<ViewingResponse?> GetAsync(string actor, bool landlord, long id, DateTimeOffset now, CancellationToken ct);
    Task DecideAsync(string actor, bool landlord, long id, DecideViewingRequest request, DateTimeOffset now, CancellationToken ct);
}
