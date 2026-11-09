using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Mvc;

namespace KhayaMap.Api.Controllers;

[ApiController]
[Route("api/v1/listings/{id:long}")]
public sealed class PropertyDetailsController(IPropertyDetailsService details) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<PropertyDetailsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PropertyDetailsResponse>> Get(long id, [FromQuery] PropertyDetailsRequest request, CancellationToken cancellationToken)
    {
        var result = await details.GetAsync(id, request, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("images/{imageId:long}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Image(long id, long imageId, [FromQuery] long? unitId, CancellationToken cancellationToken)
    {
        var image = await details.OpenImageAsync(id, imageId, unitId, cancellationToken);
        if (image is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(image.Content, image.ContentType);
    }
}
