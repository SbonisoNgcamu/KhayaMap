using System.Security.Claims;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KhayaMap.Api.Controllers;

[ApiController, Route("api/v1/notifications"), Authorize, RequireHttps]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class NotificationsController(INotificationService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] int page = 1, CancellationToken ct = default)
        => Ok(await service.ListAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, page, ct));
    [HttpPatch("{id:long}/read"), RequestSizeLimit(4096), EnableRateLimiting("viewing-writes")]
    public async Task<IActionResult> Read(long id, ViewingVersionRequest request, CancellationToken ct)
    { await service.MarkReadAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, id, request.Version, ct); return NoContent(); }
}
