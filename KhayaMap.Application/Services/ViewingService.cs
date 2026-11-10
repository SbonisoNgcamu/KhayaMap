using System.ComponentModel.DataAnnotations;
using KhayaMap.Application.Interfaces.Repositories;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Services;

public sealed class ViewingService(IViewingRepository repository, TimeProvider clock) : IViewingService
{
    public Task<ViewingTargetResponse?> GetTargetAsync(string tenant, long unitId, CancellationToken ct) => repository.GetTargetAsync(tenant, unitId, ct);
    public Task<long> CreateAsync(string tenant, CreateViewingRequest request, CancellationToken ct)
    {
        Validate(request); var now = clock.GetUtcNow();
        ViewingRules.ValidateWindow(request.PreferredStartTime, request.PreferredEndTime, now);
        return repository.CreateAsync(tenant, request, now, ct);
    }
    public Task<ViewingListResponse> ListAsync(string actor, bool landlord, ViewingListRequest request, CancellationToken ct)
    { Validate(request); return repository.ListAsync(actor, landlord, request, clock.GetUtcNow(), ct); }
    public Task<ViewingResponse?> GetAsync(string actor, bool landlord, long id, CancellationToken ct) => repository.GetAsync(actor, landlord, id, clock.GetUtcNow(), ct);
    public Task DecideAsync(string actor, bool landlord, long id, DecideViewingRequest request, CancellationToken ct)
    { Validate(request); return repository.DecideAsync(actor, landlord, id, request, clock.GetUtcNow(), ct); }
    private static void Validate(object value)
    {
        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(value, new ValidationContext(value), errors, true)) throw ViewingRules.Invalid(string.Join(" ", errors.Select(x => x.ErrorMessage)));
    }
}
