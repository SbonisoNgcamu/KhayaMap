using System.Security.Claims;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KhayaMap.Api.Controllers;

[ApiController, Route("api/v1/favourites"), Authorize(Policy = "Tenant"), RequireHttps]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FavouritesController(ICommunityService service) : ControllerBase
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    [HttpGet]
    public async Task<ActionResult<CommunityPage<FavouriteResponse>>> Get([FromQuery] CommunityPageRequest request, CancellationToken ct)
        => Ok(await service.FavouritesAsync(Actor, request.Page, ct));
    [HttpPut("units/{unitId:long}"), EnableRateLimiting("community-writes")]
    public async Task<IActionResult> Save(long unitId, CancellationToken ct)
    { await service.SaveFavouriteAsync(Actor, unitId, ct); return NoContent(); }
    [HttpDelete("units/{unitId:long}"), EnableRateLimiting("community-writes")]
    public async Task<IActionResult> Remove(long unitId, CancellationToken ct)
    { await service.RemoveFavouriteAsync(Actor, unitId, ct); return NoContent(); }
}
