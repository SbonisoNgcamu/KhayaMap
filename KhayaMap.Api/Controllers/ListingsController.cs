using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Mvc;

namespace KhayaMap.Api.Controllers;

[ApiController]
[Route("api/v1/listings")]
public sealed class ListingsController(IListingService listings) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ListingSearchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ListingSearchResponse>> Search([FromQuery] ListingSearchRequest request, CancellationToken cancellationToken) =>
        Ok(await listings.SearchAsync(request, cancellationToken));

    [HttpGet("map")]
    public async Task<ActionResult<IReadOnlyList<MapListingDto>>> Map([FromQuery] ListingSearchRequest request, CancellationToken cancellationToken)
    {
        var result = await listings.SearchMapAsync(request, cancellationToken);
        Response.Headers["X-Map-Limit-Reached"] = result.MapLimitReached.ToString();
        return Ok(result.Markers);
    }

    [HttpGet("filters")]
    public async Task<ActionResult<DiscoveryFiltersResponse>> Filters(CancellationToken cancellationToken) =>
        Ok(await listings.GetFiltersAsync(cancellationToken));
}
