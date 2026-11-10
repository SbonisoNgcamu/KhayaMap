using Accomodations.Services;
using Accomodations.ViewModels;
using KhayaMap.Shared.Contracts.Requests;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Accomodations.Controllers;

[RequireHttps]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public abstract class PropertyEditorController(LandlordApiClient api, ILogger logger) : Controller
{
    private async Task<string> TokenAsync() => await HttpContext.GetTokenAsync("access_token") ?? "";

    // Fail closed on revoked API sessions even if the MVC ticket has not expired yet.
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();
        if (executed.Exception is LandlordApiException exception)
        {
            executed.ExceptionHandled = true;
            if (exception.Status == 401)
            {
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                executed.Result = RedirectToAction("Login", "Account");
            }
            else if (exception.Status == 403) executed.Result = Forbid();
            else { Response.StatusCode = exception.Status; ViewData["Message"] = exception.Message; executed.Result = View("~/Views/Landlord/Unavailable.cshtml"); }
        }
        else if (executed.Exception is { } failure && ExploreController.IsApiFailure(failure, HttpContext.RequestAborted))
        {
            executed.ExceptionHandled = true; Response.StatusCode = 503;
            logger.LogWarning("Landlord service unavailable ({ErrorType}).", failure.GetType().Name);
            ViewData["Message"] = "We couldn't reach your property tools. Please try again in a moment.";
            executed.Result = View("~/Views/Landlord/Unavailable.cshtml");
        }
    }

    [HttpGet("")]
    public virtual async Task<IActionResult> Index([FromQuery] int page = 1, CancellationToken ct = default)
        => View("~/Views/Landlord/Index.cshtml", await api.MineAsync(await TokenAsync(), Math.Clamp(page, 1, 10000), ct));
    [HttpGet("Create")]
    public virtual IActionResult Create() => View("~/Views/Landlord/Create.cshtml", new PropertyInfoRequest { Version = "new" });
    [HttpPost("Create"), RequestSizeLimit(32 * 1024)]
    public virtual async Task<IActionResult> Create(PropertyInfoRequest request, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var result = await api.ChangeAsync(await TokenAsync(), HttpMethod.Post, "", request, ct);
                return RedirectToAction(nameof(Edit), new { id = result!.PropertyId, step = 2 });
            }
            catch (LandlordApiException e) when (e.Status is 400 or 409) { Response.StatusCode = e.Status; ModelState.AddModelError("", e.Message); }
        }
        return View("~/Views/Landlord/Create.cshtml", request);
    }
    [HttpGet("Properties/{id:long}")]
    public Task<IActionResult> Edit(long id, int step = 1, CancellationToken ct = default) => EditorAsync(id, step, ct);
    private async Task<IActionResult> EditorAsync(long id, int step, CancellationToken ct)
    {
        var token = await TokenAsync();
        var property = await api.GetAsync(token, id, ct);
        if (property is null) return NotFound();
        return View("~/Views/Landlord/Edit.cshtml", new PropertyWizardViewModel { Property = property, Options = (await api.OptionsAsync(token, ct))!, Step = Math.Clamp(step, 1, 7) });
    }
    private async Task<IActionResult> SaveAsync(long id, int currentStep, int nextStep, Func<string, Task> change, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                await change(await TokenAsync()); TempData["LandlordMessage"] = "Your changes have been saved.";
                return RedirectToAction(nameof(Edit), new { id, step = nextStep });
            }
            catch (LandlordApiException e) when (e.Status is 400 or 409) { Response.StatusCode = e.Status; ModelState.AddModelError("", e.Message); }
        }
        return await EditorAsync(id, currentStep, ct);
    }
    [HttpPost("Properties/{id:long}/Info"), RequestSizeLimit(32 * 1024)]
    public Task<IActionResult> Info(long id, [Bind(Prefix = "Info")] PropertyInfoRequest request, CancellationToken ct)
        => SaveAsync(id, 1, 2, token => api.ChangeAsync(token, HttpMethod.Put, $"{id}", request, ct), ct);
    [HttpPost("Properties/{id:long}/Location"), RequestSizeLimit(16 * 1024)]
    public Task<IActionResult> Location(long id, [Bind(Prefix = "Location")] PropertyLocationRequest request, CancellationToken ct)
        => SaveAsync(id, 2, 3, token => api.ChangeAsync(token, HttpMethod.Put, $"{id}/location", request, ct), ct);
    [HttpPost("Properties/{id:long}/Amenities"), RequestSizeLimit(16 * 1024)]
    public Task<IActionResult> Amenities(long id, [Bind(Prefix = "Amenities")] ListingAmenitiesRequest request, CancellationToken ct)
        => SaveAsync(id, 5, 6, token => api.ChangeAsync(token, HttpMethod.Put, $"{id}/amenities", request, ct), ct);
    [HttpPost("Properties/{id:long}/Units/{unitId:long}/Availability"), RequestSizeLimit(16 * 1024)]
    public Task<IActionResult> Availability(long id, long unitId, UnitAvailabilityRequest request, CancellationToken ct)
        => SaveAsync(id, 3, 3, token => api.ChangeAsync(token, HttpMethod.Patch, $"{id}/units/{unitId}/availability", request, ct), ct);
    [HttpGet("Properties/{id:long}/Unit")]
    public async Task<IActionResult> Unit(long id, long? unitId = null, int returnStep = 3, CancellationToken ct = default)
    {
        var token = await TokenAsync(); var property = (await api.GetAsync(token, id, ct))!;
        var input = unitId.HasValue ? property.Units.SingleOrDefault(x => x.Id == unitId)?.Details : new RentalUnitRequest { Version = property.Info.Version };
        if (input is null) return NotFound();
        return View("~/Views/Landlord/Unit.cshtml", new UnitEditorViewModel { PropertyId = id, UnitId = unitId, ReturnStep = Math.Clamp(returnStep, 3, 5), Input = input, Options = (await api.OptionsAsync(token, ct))! });
    }
    [HttpPost("Properties/{id:long}/Unit"), RequestSizeLimit(32 * 1024)]
    public async Task<IActionResult> Unit(long id, long? unitId, int returnStep, [Bind(Prefix = "Input")] RentalUnitRequest input, CancellationToken ct)
    {
        var token = await TokenAsync();
        if (ModelState.IsValid)
        {
            try
            {
                await api.ChangeAsync(token, unitId.HasValue ? HttpMethod.Put : HttpMethod.Post,
                    $"{id}/units" + (unitId.HasValue ? $"/{unitId}" : ""), input, ct);
                TempData["LandlordMessage"] = "Your rental unit has been saved.";
                return RedirectToAction(nameof(Edit), new { id, step = Math.Clamp(returnStep, 3, 5) });
            }
            catch (LandlordApiException e) when (e.Status is 400 or 409) { Response.StatusCode = e.Status; ModelState.AddModelError("", e.Message); }
        }
        return View("~/Views/Landlord/Unit.cshtml", new UnitEditorViewModel { PropertyId = id, UnitId = unitId, ReturnStep = returnStep, Input = input, Options = (await api.OptionsAsync(token, ct))! });
    }
    [HttpPost("Properties/{id:long}/Photos"), RequestSizeLimit(32 * 1024 * 1024), RequestFormLimits(MultipartBodyLengthLimit = 32 * 1024 * 1024)]
    public Task<IActionResult> Photos(long id, string version, long? unitId, List<IFormFile> files, CancellationToken ct)
    {
        if (files.Count is < 1 or > 5 || files.Any(x => x.Length is < 1 or > 6 * 1024 * 1024 || x.ContentType is not ("image/jpeg" or "image/png" or "image/webp")))
            ModelState.AddModelError("", "Choose one to five JPEG, PNG or WebP photos, each up to 6 MiB.");
        return SaveAsync(id, 6, 6, token => api.UploadAsync(token, id, unitId, version, files, ct), ct);
    }
    [HttpPost("Properties/{id:long}/Photos/{imageId:long}"), RequestSizeLimit(16 * 1024)]
    public Task<IActionResult> ChangePhoto(long id, long imageId, long? unitId, ListingImageChangeRequest request, CancellationToken ct)
        => SaveAsync(id, 6, 6, token => api.ChangeAsync(token, HttpMethod.Put, $"{id}/images/{imageId}" + (unitId.HasValue ? $"?unitId={unitId}" : ""), request, ct), ct);
    [HttpPost("Properties/{id:long}/Photos/{imageId:long}/Delete"), RequestSizeLimit(16 * 1024)]
    public Task<IActionResult> DeletePhoto(long id, long imageId, long? unitId, ListingVersionRequest request, CancellationToken ct)
        => SaveAsync(id, 6, 6, token => api.ChangeAsync(token, HttpMethod.Delete, $"{id}/images/{imageId}" + (unitId.HasValue ? $"?unitId={unitId}" : ""), request, ct), ct);
    [HttpGet("Properties/{id:long}/Photos/{imageId:long}")]
    public async Task<IActionResult> Photo(long id, long imageId, long? unitId, bool thumbnail = true, CancellationToken ct = default)
    {
        var image = await api.ImageAsync(await TokenAsync(), id, imageId, unitId, thumbnail, ct);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(image.Content, image.ContentType);
    }
    [HttpPost("Properties/{id:long}/Submit"), RequestSizeLimit(16 * 1024)]
    public Task<IActionResult> Submit(long id, ListingVersionRequest request, CancellationToken ct)
        => SaveAsync(id, 7, 7, token => api.ChangeAsync(token, HttpMethod.Post, $"{id}/submit", request, ct), ct);
    [HttpPost("Properties/{id:long}/Withdraw"), RequestSizeLimit(16 * 1024)]
    public Task<IActionResult> Withdraw(long id, ListingVersionRequest request, CancellationToken ct)
        => SaveAsync(id, 7, 1, token => api.ChangeAsync(token, HttpMethod.Post, $"{id}/withdraw", request, ct), ct);
}
