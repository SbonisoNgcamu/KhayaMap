using System.Security.Claims;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KhayaMap.Api.Controllers;

[ApiController, Route("api/v1/community"), Authorize, RequireHttps, RequestSizeLimit(16 * 1024)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CommunityController(ICommunityService service) : ControllerBase
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    [HttpGet("properties/{propertyId:long}/target"), Authorize(Policy = "Tenant")]
    public async Task<ActionResult<CommunityTargetResponse>> Target(long propertyId, CancellationToken ct)
        => await service.TargetAsync(Actor, propertyId, ct) is { } target ? Ok(target) : NotFound();
    [HttpGet("reviews/eligible"), Authorize(Policy = "Tenant")]
    public async Task<ActionResult<CommunityPage<EligibleReviewResponse>>> Eligible([FromQuery] CommunityPageRequest request, long? viewingId, CancellationToken ct)
        => Ok(await service.EligibleAsync(Actor, request.Page, viewingId, ct));
    [HttpPost("reviews"), Authorize(Policy = "Tenant"), EnableRateLimiting("community-writes")]
    [ProducesResponseType<CommunityCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Review(CreateReviewRequest request, CancellationToken ct)
        => StatusCode(201, new CommunityCreatedResponse(await service.ReviewAsync(Actor, request, ct)));
    [HttpGet("properties/{propertyId:long}/questions"), AllowAnonymous]
    public async Task<ActionResult<CommunityPage<PublicQuestionResponse>>> Questions(long propertyId, [FromQuery] CommunityPageRequest request, CancellationToken ct)
        => await service.QuestionsAsync(propertyId, request.Page, ct) is { } questions ? Ok(questions) : NotFound();
    [HttpPost("properties/{propertyId:long}/questions"), Authorize(Policy = "Tenant"), EnableRateLimiting("community-writes")]
    [ProducesResponseType<CommunityCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Question(long propertyId, CreateQuestionRequest request, CancellationToken ct)
        => StatusCode(201, new CommunityCreatedResponse(await service.QuestionAsync(Actor, propertyId, request, ct)));
    [HttpPost("reviews/{id:long}/response"), Authorize(Policy = "Landlord"), EnableRateLimiting("community-writes")]
    [ProducesResponseType<CommunityCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Respond(long id, CreateReplyRequest request, CancellationToken ct)
        => StatusCode(201, new CommunityCreatedResponse(await service.ReplyAsync(Actor, CommunityContentKind.Review, id, request, ct)));
    [HttpPost("questions/{id:long}/answer"), Authorize(Policy = "Landlord"), EnableRateLimiting("community-writes")]
    [ProducesResponseType<CommunityCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Answer(long id, CreateReplyRequest request, CancellationToken ct)
        => StatusCode(201, new CommunityCreatedResponse(await service.ReplyAsync(Actor, CommunityContentKind.Question, id, request, ct)));
    [HttpPost("properties/{propertyId:long}/reports"), Authorize(Policy = "Tenant"), EnableRateLimiting("community-writes")]
    [ProducesResponseType<CommunityCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Report(long propertyId, CreateReportRequest request, CancellationToken ct)
        => StatusCode(201, new CommunityCreatedResponse(await service.ReportAsync(Actor, propertyId, request, ct)));
    [HttpGet("activity"), Authorize(Policy = "Tenant")]
    public async Task<ActionResult<CommunityPage<CommunityActivityResponse>>> Activity([FromQuery] CommunityPageRequest request, string kind = "Review", CancellationToken ct = default)
        => Ok(await service.ActivityAsync(Actor, kind, request.Page, ct));
    [HttpGet("landlord"), Authorize(Policy = "Landlord")]
    public async Task<ActionResult<CommunityPage<LandlordCommunityResponse>>> Landlord([FromQuery] CommunityPageRequest request, string kind = "Question", CancellationToken ct = default)
        => Ok(await service.LandlordAsync(Actor, kind, request.Page, ct));
    [HttpGet("moderation"), Authorize(Policy = "Administrator")]
    public async Task<ActionResult<CommunityPage<CommunityModerationResponse>>> Moderation([FromQuery] CommunityModerationListRequest request, CancellationToken ct)
        => Ok(await service.QueueAsync(Actor, request, ct));
    [HttpPatch("moderation/{kind}/{id:long}"), Authorize(Policy = "Administrator"), EnableRateLimiting("community-writes")]
    public async Task<IActionResult> Moderate(CommunityContentKind kind, long id, CommunityModerationRequest request, CancellationToken ct)
    { await service.ModerateAsync(Actor, kind, id, request, ct); return NoContent(); }
}
