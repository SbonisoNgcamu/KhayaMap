using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Mvc;

namespace KhayaMap.Api.Controllers;

[ApiController]
[Route("api/v1/health/ready")]
public sealed class ReadinessController(IDatabaseReadinessService readiness) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<DatabaseReadinessResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<DatabaseReadinessResponse>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<DatabaseReadinessResponse>> Get(CancellationToken cancellationToken)
    {
        var result = await readiness.CheckAsync(cancellationToken);
        return StatusCode(result.IsReady ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable, result);
    }
}
