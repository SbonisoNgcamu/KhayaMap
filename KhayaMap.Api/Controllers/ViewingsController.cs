using System.Security.Claims;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KhayaMap.Api.Controllers;

[ApiController, Route("api/v1/viewings"), Authorize, RequireHttps]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None), RequestSizeLimit(16 * 1024)]
public sealed class ViewingsController(IViewingService service) : ControllerBase
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    [HttpGet("units/{unitId:long}"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> Target(long unitId, CancellationToken ct)
        => await service.GetTargetAsync(Actor, unitId, ct) is { } target ? Ok(target) : NotFound();
    [HttpPost, Authorize(Policy = "Tenant"), EnableRateLimiting("viewing-writes")]
    public async Task<IActionResult> Create(CreateViewingRequest request, CancellationToken ct)
    {
        var id = await service.CreateAsync(Actor, request, ct);
        return CreatedAtAction(nameof(Get), new { id }, new CreatedViewingResponse(id));
    }
    [HttpGet("mine"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> Mine([FromQuery] ViewingListRequest request, CancellationToken ct) => Ok(await service.ListAsync(Actor, false, request, ct));
    [HttpGet("landlord"), Authorize(Policy = "Landlord")]
    public async Task<IActionResult> Landlord([FromQuery] ViewingListRequest request, CancellationToken ct) => Ok(await service.ListAsync(Actor, true, request, ct));
    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id, CancellationToken ct)
    {
        ViewingResponse? result = null;
        if (User.IsInRole("Tenant")) result = await service.GetAsync(Actor, false, id, ct);
        if (result is null && User.IsInRole("Landlord")) result = await service.GetAsync(Actor, true, id, ct);
        return result is null ? NotFound() : Ok(result);
    }
    [HttpPatch("{id:long}/cancel"), Authorize(Policy = "Tenant"), EnableRateLimiting("viewing-writes")]
    public async Task<IActionResult> Cancel(long id, ViewingVersionRequest request, CancellationToken ct)
    { await service.DecideAsync(Actor, false, id, new() { Version = request.Version, Decision = ViewingDecision.Cancel }, ct); return NoContent(); }
    [HttpPatch("{id:long}/decision"), Authorize(Policy = "Landlord"), EnableRateLimiting("viewing-writes")]
    public async Task<IActionResult> Decide(long id, DecideViewingRequest request, CancellationToken ct)
    { await service.DecideAsync(Actor, true, id, request, ct); return NoContent(); }
}
