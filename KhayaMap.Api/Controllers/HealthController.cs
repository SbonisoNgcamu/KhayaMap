using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Mvc;

namespace KhayaMap.Api.Controllers;

[ApiController]
[Route("api/v1/health")]
public sealed class HealthController : ControllerBase
{
    /// <summary>Application liveness only; does not test database connectivity.</summary>
    [HttpGet]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status200OK)]
    public ActionResult<HealthResponse> Get() =>
        Ok(new HealthResponse("Healthy", "KhayaMap.Api", DateTimeOffset.UtcNow));
}
