using Accomodations.Services;
using Accomodations.ViewModels;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Accomodations.Controllers;

[Route("Admin"), Authorize(Policy = "Administrator"), RequireHttps, RequestSizeLimit(32 * 1024)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminController(AdminApiClient api, ILogger<AdminController> logger) : Controller
{
    private async Task<string> TokenAsync() => await HttpContext.GetTokenAsync("access_token") ?? "";
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var result = await next();
        if (result.Exception is AdminApiException error)
        {
            result.ExceptionHandled = true;
            if (error.Status == 401) { await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme); result.Result = RedirectToAction("Login", "Account"); }
            else if (error.Status == 403) result.Result = Forbid();
            else { Response.StatusCode = error.Status; ViewData["Message"] = error.Message; result.Result = View("Unavailable"); }
        }
        else if (result.Exception is { } failure && ExploreController.IsApiFailure(failure, HttpContext.RequestAborted))
        {
            result.ExceptionHandled = true; Response.StatusCode = 503; logger.LogWarning("Admin API unavailable ({ErrorType}).", failure.GetType().Name);
            ViewData["Message"] = "We couldn't reach the administrative tools. Please try again shortly."; result.Result = View("Unavailable");
        }
    }
    private async Task<bool> ChangeAsync(Func<string, Task> action)
    {
        if (!ModelState.IsValid) return false;
        try { await action(await TokenAsync()); TempData["AdminMessage"] = "The change was recorded."; return true; }
        catch (AdminApiException error) when (error.Status is 400 or 409 or 429)
        { Response.StatusCode = error.Status; ModelState.AddModelError("", error.Message); return false; }
    }
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var token = await TokenAsync(); var counts = await api.DashboardAsync(token, ct);
        var reports = await api.ReportsAsync(token, new(), ct); var activity = await api.AuditAsync(token, new(), ct);
        return View(new AdminDashboardViewModel(counts!, reports!.Items.Take(3).ToArray(), activity!.Items.Take(5).ToArray()));
    }
    [HttpGet("Properties")]
    public async Task<IActionResult> Properties([FromQuery] AdminListRequest request, CancellationToken ct)
        => !ModelState.IsValid ? BadRequest() : View("Properties", new AdminListViewModel<AdminPropertyRow>((await api.PropertiesAsync(await TokenAsync(), request, ct))!, request));
    [HttpGet("Properties/{id:long}")]
    public async Task<IActionResult> Property(long id, CancellationToken ct) => View("Property", (await api.PropertyAsync(await TokenAsync(), id, ct))!);
    [HttpPost("Properties/{id:long}/Moderate")]
    public async Task<IActionResult> Moderate(long id, ModerateListingRequest request, CancellationToken ct)
    { if (await ChangeAsync(token => api.ModerateAsync(token, id, request, ct))) return RedirectToAction(nameof(Property), new { id }); return await Property(id, ct); }
    [HttpGet("Create")]
    public async Task<IActionResult> Create(CancellationToken ct) { ViewData["Options"] = await api.OptionsAsync(await TokenAsync(), ct); return View(new AdminCreatePropertyRequest()); }
    [HttpPost("Create")]
    public async Task<IActionResult> Create(AdminCreatePropertyRequest request, CancellationToken ct)
    {
        ListingMutationResponse? created = null;
        if (await ChangeAsync(async token => { created = await api.CreateAsync(token, request, ct); })) return RedirectToAction("Edit", "AdminEditor", new { id = created!.PropertyId, step = 2 });
        ViewData["Options"] = await api.OptionsAsync(await TokenAsync(), ct); return View(request);
    }
    [HttpGet("Verifications")]
    public async Task<IActionResult> Verifications([FromQuery] AdminListRequest request, CancellationToken ct)
        => !ModelState.IsValid ? BadRequest() : View("Verifications", new AdminListViewModel<AdminVerificationRow>((await api.VerificationsAsync(await TokenAsync(), request, ct))!, request));
    [HttpPost("Verifications/{id:long}")]
    public async Task<IActionResult> Verify(long id, VerifyLandlordRequest request, CancellationToken ct)
    {
        if (await ChangeAsync(token => api.VerifyAsync(token, id, request, ct))) return RedirectToAction(nameof(Verifications));
        return View("Verifications", new AdminListViewModel<AdminVerificationRow>((await api.VerificationsAsync(await TokenAsync(), new(), ct))!, new()));
    }
    [HttpGet("Reports")]
    public async Task<IActionResult> Reports([FromQuery] AdminListRequest request, CancellationToken ct)
        => !ModelState.IsValid ? BadRequest() : View("Reports", new AdminListViewModel<AdminReportRow>((await api.ReportsAsync(await TokenAsync(), request, ct))!, request));
    [HttpPost("Reports/{id:long}")]
    public async Task<IActionResult> Resolve(long id, ResolveReportRequest request, CancellationToken ct)
    {
        if (await ChangeAsync(token => api.ResolveAsync(token, id, request, ct))) return RedirectToAction(nameof(Reports));
        return View("Reports", new AdminListViewModel<AdminReportRow>((await api.ReportsAsync(await TokenAsync(), new(), ct))!, new()));
    }
    [HttpGet("Users")]
    public async Task<IActionResult> Users([FromQuery] AdminListRequest request, CancellationToken ct)
        => !ModelState.IsValid ? BadRequest() : View("Users", new AdminListViewModel<AdminUserRow>((await api.UsersAsync(await TokenAsync(), request, ct))!, request));
    [HttpPost("Users/{id}")]
    public async Task<IActionResult> ModerateUser(string id, ModerateUserRequest request, CancellationToken ct)
    {
        if (await ChangeAsync(token => api.UserAsync(token, id, request, ct))) return RedirectToAction(nameof(Users));
        return View("Users", new AdminListViewModel<AdminUserRow>((await api.UsersAsync(await TokenAsync(), new(), ct))!, new()));
    }
    [HttpGet("Audit")]
    public async Task<IActionResult> Audit([FromQuery] AdminListRequest request, CancellationToken ct)
        => !ModelState.IsValid ? BadRequest() : View(new AdminListViewModel<AdminAuditRow>((await api.AuditAsync(await TokenAsync(), request, ct))!, request));
    [HttpGet("References/{kind}")]
    public async Task<IActionResult> References(AdminReferenceKind kind, [FromQuery] AdminListRequest request, CancellationToken ct)
        => !ModelState.IsValid ? BadRequest() : await ReferenceViewAsync(kind, request, ct);
    private async Task<IActionResult> ReferenceViewAsync(AdminReferenceKind kind, AdminListRequest request, CancellationToken ct)
    { var token = await TokenAsync(); return View("References", new AdminReferenceViewModel((await api.ReferencesAsync(token, kind, request, ct))!, kind, request, (await api.OptionsAsync(token, ct))!)); }
    [HttpPost("References/{kind}")]
    public async Task<IActionResult> Reference(AdminReferenceKind kind, long? id, AdminReferenceRequest request, CancellationToken ct)
    {
        if (await ChangeAsync(token => api.ReferenceAsync(token, kind, id, request, ct))) return RedirectToAction(nameof(References), new { kind });
        return await ReferenceViewAsync(kind, new(), ct);
    }
}
