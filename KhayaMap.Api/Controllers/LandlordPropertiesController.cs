using System.Security.Claims;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KhayaMap.Api.Controllers;

[ApiController, Route("api/v1/properties"), Authorize(Policy = "Landlord"), RequireHttps]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class LandlordPropertiesController(ILandlordService listings) : ControllerBase
{
    private string Actor => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    [HttpGet("mine")]
    public async Task<IActionResult> Mine([FromQuery] int page = 1, CancellationToken ct = default)
        => page is < 1 or > 10000 ? BadRequest() : Ok(await listings.GetMineAsync(Actor, page, ct));
    [HttpGet("options")]
    public async Task<IActionResult> Options(CancellationToken ct) => Ok(await listings.GetOptionsAsync(ct));
    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id, CancellationToken ct)
        => await listings.GetAsync(Actor, id, ct) is { } property ? Ok(property) : NotFound();
    [HttpPost, RequestSizeLimit(32 * 1024)]
    public async Task<IActionResult> Create(PropertyInfoRequest request, CancellationToken ct)
    {
        var result = await listings.CreateAsync(Actor, request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.PropertyId }, result);
    }
    [HttpPut("{id:long}"), RequestSizeLimit(32 * 1024)]
    public async Task<IActionResult> Info(long id, PropertyInfoRequest request, CancellationToken ct)
    { await listings.UpdateInfoAsync(Actor, id, request, ct); return NoContent(); }
    [HttpPut("{id:long}/location"), RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> Location(long id, PropertyLocationRequest request, CancellationToken ct)
    { await listings.UpdateLocationAsync(Actor, id, request, ct); return NoContent(); }
    [HttpPost("{id:long}/units"), RequestSizeLimit(32 * 1024)]
    public async Task<IActionResult> AddUnit(long id, RentalUnitRequest request, CancellationToken ct)
        => Ok(new KhayaMap.Shared.Contracts.Responses.ListingMutationResponse(id, await listings.SaveUnitAsync(Actor, id, null, request, ct)));
    [HttpPut("{id:long}/units/{unitId:long}"), RequestSizeLimit(32 * 1024)]
    public async Task<IActionResult> Unit(long id, long unitId, RentalUnitRequest request, CancellationToken ct)
    { await listings.SaveUnitAsync(Actor, id, unitId, request, ct); return NoContent(); }
    [HttpPut("{id:long}/units/{unitId:long}/prices"), RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> Prices(long id, long unitId, UnitPricesRequest request, CancellationToken ct)
    { await listings.UpdatePricesAsync(Actor, id, unitId, request, ct); return NoContent(); }
    [HttpPatch("{id:long}/units/{unitId:long}/availability"), RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> Availability(long id, long unitId, UnitAvailabilityRequest request, CancellationToken ct)
    { await listings.UpdateAvailabilityAsync(Actor, id, unitId, request, ct); return NoContent(); }
    [HttpPut("{id:long}/amenities"), RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> Amenities(long id, ListingAmenitiesRequest request, CancellationToken ct)
    { await listings.UpdateAmenitiesAsync(Actor, id, request, ct); return NoContent(); }
    [HttpPost("{id:long}/images"), EnableRateLimiting("photo-uploads"), RequestSizeLimit(32 * 1024 * 1024), RequestFormLimits(MultipartBodyLengthLimit = 32 * 1024 * 1024)]
    public async Task<IActionResult> Upload(long id, [FromForm] string version, [FromForm] List<IFormFile> files, [FromQuery] long? unitId, CancellationToken ct)
    {
        if (files.Count is < 1 or > 5 || files.Any(x => x.Length is < 1 or > 6 * 1024 * 1024))
            return Problem(statusCode: 400, title: "Choose up to five photos, each no larger than 6 MiB.");
        var uploads = files.Select(x => new ListingUpload(x.OpenReadStream(), x.FileName, x.ContentType)).ToArray();
        try { await listings.UploadImagesAsync(Actor, id, unitId, version, uploads, ct); return NoContent(); }
        finally { foreach (var upload in uploads) await upload.Content.DisposeAsync(); }
    }
    [HttpPut("{id:long}/images/{imageId:long}"), RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> ChangeImage(long id, long imageId, [FromQuery] long? unitId, ListingImageChangeRequest request, CancellationToken ct)
    { await listings.ChangeImageAsync(Actor, id, unitId, imageId, request, ct); return NoContent(); }
    [HttpDelete("{id:long}/images/{imageId:long}"), RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> DeleteImage(long id, long imageId, [FromQuery] long? unitId, [FromBody] ListingVersionRequest request, CancellationToken ct)
    { await listings.DeleteImageAsync(Actor, id, unitId, imageId, request.Version, ct); return NoContent(); }
    [HttpGet("{id:long}/images/{imageId:long}")]
    public async Task<IActionResult> Image(long id, long imageId, [FromQuery] long? unitId, [FromQuery] bool thumbnail, CancellationToken ct)
    {
        var image = await listings.OpenImageAsync(Actor, id, unitId, imageId, thumbnail, ct);
        if (image is null) return NotFound();
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(image.Content, image.ContentType);
    }
    [HttpPost("{id:long}/submit"), RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> Submit(long id, ListingVersionRequest request, CancellationToken ct)
    { await listings.SubmitAsync(Actor, id, request.Version, ct); return NoContent(); }
    [HttpPost("{id:long}/withdraw"), RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> Withdraw(long id, ListingVersionRequest request, CancellationToken ct)
    { await listings.WithdrawAsync(Actor, id, request.Version, ct); return NoContent(); }
}
