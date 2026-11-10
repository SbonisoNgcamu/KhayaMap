using Accomodations.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Accomodations.Controllers;

[Authorize(Policy = "Landlord"), RequireHttps, Route("Landlord/Verification")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class VerificationController(AdminApiClient api) : Controller
{
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var result = await next();
        if (result.Exception is AdminApiException error)
        {
            result.ExceptionHandled = true;
            if (error.Status == 401) { await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme); result.Result = RedirectToAction("Login", "Account"); }
            else if (error.Status == 403) result.Result = Forbid();
            else { Response.StatusCode = error.Status; ViewData["Message"] = error.Message; result.Result = View("~/Views/Admin/Unavailable.cshtml"); }
        }
        else if (result.Exception is { } failure && ExploreController.IsApiFailure(failure, HttpContext.RequestAborted))
        { result.ExceptionHandled = true; Response.StatusCode = 503; ViewData["Message"] = "We couldn't reach the verification service. Try again shortly."; result.Result = View("~/Views/Admin/Unavailable.cshtml"); }
    }
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        return View("Index", await api.MyVerificationAsync(await HttpContext.GetTokenAsync("access_token") ?? "", ct));
    }
    [HttpPost("")]
    public async Task<IActionResult> Submit(CancellationToken ct)
    {
        try { await api.RequestVerificationAsync(await HttpContext.GetTokenAsync("access_token") ?? "", ct); TempData["VerificationMessage"] = "Your verification request was recorded. Your profile remains unverified until independent checks are completed."; return RedirectToAction(nameof(Index)); }
        catch (AdminApiException e) when (e.Status is 400 or 409 or 429) { ModelState.AddModelError("", e.Message); Response.StatusCode = e.Status; return await Index(ct); }
    }
}
