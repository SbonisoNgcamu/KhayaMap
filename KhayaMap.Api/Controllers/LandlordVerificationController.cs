using System.Security.Claims;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KhayaMap.Api.Controllers;

[ApiController, Route("api/v1/landlord/verification"), Authorize(Policy = "Landlord"), RequireHttps]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LandlordVerificationController(IAdminService service) : ControllerBase
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    [HttpGet]
    public async Task<ActionResult<LandlordVerificationStatusResponse>> Get(CancellationToken ct) => Ok(await service.MyVerificationAsync(Actor, ct));
    [HttpPost, EnableRateLimiting("community-writes")]
    public async Task<IActionResult> RequestVerification(CancellationToken ct)
    { await service.RequestVerificationAsync(Actor, ct); return NoContent(); }
}
