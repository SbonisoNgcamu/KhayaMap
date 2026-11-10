using System.Security.Claims;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KhayaMap.Api.Controllers;

[ApiController, Route("api/v1/admin"), Authorize(Policy = "Administrator"), RequireHttps, RequestSizeLimit(32 * 1024)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminController(IAdminService service) : ControllerBase
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    [HttpGet("dashboard")]
    public async Task<ActionResult<AdminDashboardResponse>> Dashboard(CancellationToken ct) => Ok(await service.DashboardAsync(Actor, ct));
    [HttpGet("properties")]
    public async Task<ActionResult<CommunityPage<AdminPropertyRow>>> Properties([FromQuery] AdminListRequest request, CancellationToken ct) => Ok(await service.PropertiesAsync(Actor, request, ct));
    [HttpGet("properties/{id:long}/review")]
    public async Task<ActionResult<AdminPropertyResponse>> Property(long id, CancellationToken ct) => await service.PropertyAsync(Actor, id, ct) is { } p ? Ok(p) : NotFound();
    [HttpPost("properties"), EnableRateLimiting("admin-writes")]
    public async Task<ActionResult<ListingMutationResponse>> Create(AdminCreatePropertyRequest request, CancellationToken ct)
    { var id = await service.CreatePropertyAsync(Actor, request, ct); return CreatedAtAction(nameof(Property), new { id }, new ListingMutationResponse(id)); }
    [HttpPatch("properties/{id:long}/moderation"), EnableRateLimiting("admin-writes")]
    public async Task<IActionResult> Moderate(long id, ModerateListingRequest request, CancellationToken ct)
    { await service.ModeratePropertyAsync(Actor, id, request, ct); return NoContent(); }
    [HttpGet("verifications")]
    public async Task<ActionResult<CommunityPage<AdminVerificationRow>>> Verifications([FromQuery] AdminListRequest request, CancellationToken ct) => Ok(await service.VerificationsAsync(Actor, request, ct));
    [HttpPatch("verifications/{id:long}"), EnableRateLimiting("admin-writes")]
    public async Task<IActionResult> Verify(long id, VerifyLandlordRequest request, CancellationToken ct)
    { await service.VerifyAsync(Actor, id, request, ct); return NoContent(); }
    [HttpGet("reports")]
    public async Task<ActionResult<CommunityPage<AdminReportRow>>> Reports([FromQuery] AdminListRequest request, CancellationToken ct) => Ok(await service.ReportsAsync(Actor, request, ct));
    [HttpPatch("reports/{id:long}"), EnableRateLimiting("admin-writes")]
    public async Task<IActionResult> Resolve(long id, ResolveReportRequest request, CancellationToken ct)
    { await service.ResolveAsync(Actor, id, request, ct); return NoContent(); }
    [HttpGet("users")]
    public async Task<ActionResult<CommunityPage<AdminUserRow>>> Users([FromQuery] AdminListRequest request, CancellationToken ct) => Ok(await service.UsersAsync(Actor, request, ct));
    [HttpPatch("users/{id}"), EnableRateLimiting("admin-writes")]
    public async Task<IActionResult> ModerateUser(string id, ModerateUserRequest request, CancellationToken ct)
    { await service.ModerateUserAsync(Actor, id, request, ct); return NoContent(); }
    [HttpGet("audit")]
    public async Task<ActionResult<CommunityPage<AdminAuditRow>>> Audit([FromQuery] AdminListRequest request, CancellationToken ct) => Ok(await service.AuditAsync(Actor, request, ct));
    [HttpGet("options")]
    public async Task<ActionResult<AdminReferenceOptions>> Options(CancellationToken ct) => Ok(await service.OptionsAsync(Actor, ct));
    [HttpGet("references/{kind}")]
    public async Task<ActionResult<CommunityPage<AdminReferenceRow>>> References(AdminReferenceKind kind, [FromQuery] AdminListRequest request, CancellationToken ct) => Ok(await service.ReferencesAsync(Actor, kind, request, ct));
    [HttpPost("references/{kind}"), EnableRateLimiting("admin-writes")]
    public async Task<IActionResult> AddReference(AdminReferenceKind kind, AdminReferenceRequest request, CancellationToken ct)
    { await service.SaveReferenceAsync(Actor, kind, null, request, ct); return NoContent(); }
    [HttpPut("references/{kind}/{id:long}"), EnableRateLimiting("admin-writes")]
    public async Task<IActionResult> Reference(AdminReferenceKind kind, long id, AdminReferenceRequest request, CancellationToken ct)
    { await service.SaveReferenceAsync(Actor, kind, id, request, ct); return NoContent(); }
}
