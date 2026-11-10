using Accomodations.Services;
using Accomodations.ViewModels;
using KhayaMap.Shared.Contracts.Requests;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Accomodations.Controllers;

[Authorize, RequireHttps, Route("Viewings"), RequestSizeLimit(16 * 1024)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ViewingsController(ViewingsApiClient api, ILogger<ViewingsController> logger) : Controller
{
    private async Task<string> TokenAsync() => await HttpContext.GetTokenAsync("access_token") ?? "";
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var result = await next();
        if (result.Exception is ViewingApiException error)
        {
            result.ExceptionHandled = true;
            if (error.Status == 401)
            { await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme); result.Result = RedirectToAction("Login", "Account"); }
            else if (error.Status == 403) result.Result = Forbid();
            else { Response.StatusCode = error.Status; ViewData["Message"] = error.Message; result.Result = View("Unavailable"); }
        }
        else if (result.Exception is { } failure && ExploreController.IsApiFailure(failure, HttpContext.RequestAborted))
        {
            result.ExceptionHandled = true; Response.StatusCode = 503;
            logger.LogWarning("Viewing service unavailable ({ErrorType}).", failure.GetType().Name);
            ViewData["Message"] = "We couldn't reach your viewings. Please try again in a moment."; result.Result = View("Unavailable");
        }
    }
    [HttpGet(""), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> Index([FromQuery] ViewingListRequest request, CancellationToken ct)
    { if (!ModelState.IsValid) return BadRequest(); return View("History", new ViewingHistoryViewModel((await api.ListAsync(await TokenAsync(), false, request, ct))!, false, request.Status)); }
    [HttpGet("Landlord"), Authorize(Policy = "Landlord")]
    public async Task<IActionResult> Landlord([FromQuery] ViewingListRequest request, CancellationToken ct)
    { if (!ModelState.IsValid) return BadRequest(); return View("History", new ViewingHistoryViewModel((await api.ListAsync(await TokenAsync(), true, request, ct))!, true, request.Status)); }
    [HttpGet("Request/{unitId:long}"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> NewRequest(long unitId, CancellationToken ct)
    {
        var start = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(2)).Date.AddDays(1).AddHours(10);
        return View("Request", new RequestViewingViewModel { Target = await api.TargetAsync(await TokenAsync(), unitId, ct), StartLocal = start, EndLocal = start.AddMinutes(30) });
    }
    [HttpPost("Request/{unitId:long}"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> NewRequest(long unitId, RequestViewingViewModel model, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var created = await api.CreateAsync(await TokenAsync(), new()
                {
                    RentalUnitId = unitId, PreferredStartTime = new DateTimeOffset(DateTime.SpecifyKind(model.StartLocal!.Value, DateTimeKind.Unspecified), TimeSpan.FromHours(2)),
                    PreferredEndTime = new DateTimeOffset(DateTime.SpecifyKind(model.EndLocal!.Value, DateTimeKind.Unspecified), TimeSpan.FromHours(2)), Message = model.Message
                }, ct);
                TempData["ViewingMessage"] = "Your request was sent. It is pending until the landlord confirms it.";
                return RedirectToAction(nameof(Details), new { id = created!.Id });
            }
            catch (ViewingApiException e) when (e.Status is 400 or 409 or 429)
            { Response.StatusCode = e.Status; ModelState.AddModelError("", e.Message); }
        }
        model.Target = await api.TargetAsync(await TokenAsync(), unitId, ct);
        return View("Request", model);
    }
    [HttpGet("{id:long}")]
    public async Task<IActionResult> Details(long id, CancellationToken ct) => await DetailAsync(id, ct);
    private async Task<IActionResult> DetailAsync(long id, CancellationToken ct)
    {
        var viewing = (await api.GetAsync(await TokenAsync(), id, ct))!;
        return View("Details", new ViewingDetailsViewModel { Viewing = viewing, Action = new() { Version = viewing.Version } });
    }
    [HttpPost("{id:long}/Cancel"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> Cancel(long id, ViewingVersionRequest request, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { await api.CancelAsync(await TokenAsync(), id, request, ct); TempData["ViewingMessage"] = "Your viewing request was cancelled."; return RedirectToAction(nameof(Details), new { id }); }
            catch (ViewingApiException e) when (e.Status is 400 or 409 or 429) { Response.StatusCode = e.Status; ModelState.AddModelError("", e.Message); }
        }
        return await DetailAsync(id, ct);
    }
    [HttpPost("{id:long}/Decision"), Authorize(Policy = "Landlord")]
    public async Task<IActionResult> Decision(long id, [Bind(Prefix = "Action")] DecideViewingRequest request, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { await api.DecideAsync(await TokenAsync(), id, request, ct); TempData["ViewingMessage"] = "The viewing request has been updated."; return RedirectToAction(nameof(Details), new { id }); }
            catch (ViewingApiException e) when (e.Status is 400 or 409 or 429) { Response.StatusCode = e.Status; ModelState.AddModelError("", e.Message); }
        }
        return await DetailAsync(id, ct);
    }
    [HttpGet("/Notifications")]
    public async Task<IActionResult> Notifications(int page = 1, CancellationToken ct = default)
        => page is < 1 or > 10000 ? BadRequest() : View((await api.NotificationsAsync(await TokenAsync(), page, ct))!);
    [HttpPost("/Notifications/{id:long}/Read")]
    public async Task<IActionResult> Read(long id, ViewingVersionRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest();
        await api.MarkReadAsync(await TokenAsync(), id, request, ct);
        return RedirectToAction(nameof(Notifications));
    }
}
