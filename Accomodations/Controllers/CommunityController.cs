using Accomodations.Services;
using Accomodations.ViewModels;
using KhayaMap.Shared.Contracts.Requests;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Accomodations.Controllers;

[Authorize, RequireHttps, Route("Community"), RequestSizeLimit(16 * 1024)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CommunityController(CommunityApiClient api, ILogger<CommunityController> logger) : Controller
{
    private async Task<string> TokenAsync() => await HttpContext.GetTokenAsync("access_token") ?? "";
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var result = await next();
        if (result.Exception is CommunityApiException error)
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
            logger.LogWarning("Community service unavailable ({ErrorType}).", failure.GetType().Name);
            ViewData["Message"] = "We couldn't load the community tools. Please try again in a moment."; result.Result = View("Unavailable");
        }
    }
    private void Saved(string message) => TempData["CommunityMessage"] = message;
    private bool FormError(CommunityApiException error)
    {
        if (error.Status is not (400 or 409 or 429)) return false;
        Response.StatusCode = error.Status; ModelState.AddModelError("", error.Message); return true;
    }

    [HttpGet("Favourites"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> Favourites([FromQuery] CommunityPageRequest request, CancellationToken ct)
        => !ModelState.IsValid ? BadRequest() : View((await api.FavouritesAsync(await TokenAsync(), request.Page, ct))!);
    [HttpPost("Favourites/{unitId:long}/Save"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> SaveFavourite(long unitId, CancellationToken ct)
    { await api.FavouriteAsync(await TokenAsync(), unitId, true, ct); Saved("This unit is in your favourites."); return RedirectToAction(nameof(Favourites)); }
    [HttpPost("Favourites/{unitId:long}/Remove"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> RemoveFavourite(long unitId, CancellationToken ct)
    { await api.FavouriteAsync(await TokenAsync(), unitId, false, ct); Saved("The unit was removed from your favourites."); return RedirectToAction(nameof(Favourites)); }

    [HttpGet("Reviews"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> Reviews([FromQuery] CommunityPageRequest request, CancellationToken ct)
        => !ModelState.IsValid ? BadRequest() : View((await api.EligibleAsync(await TokenAsync(), request.Page, null, ct))!);
    private async Task<KhayaMap.Shared.Contracts.Responses.EligibleReviewResponse> ReviewTargetAsync(long viewingId, CancellationToken ct)
        => (await api.EligibleAsync(await TokenAsync(), 1, viewingId, ct))!.Items.SingleOrDefault() ?? throw new CommunityApiException(404, "This completed viewing is unavailable.");
    [HttpGet("Reviews/{viewingId:long}"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> WriteReview(long viewingId, CancellationToken ct)
        => View(new ReviewFormViewModel { Viewing = await ReviewTargetAsync(viewingId, ct) });
    [HttpPost("Reviews/{viewingId:long}"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> WriteReview(long viewingId, ReviewFormViewModel model, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { await api.ReviewAsync(await TokenAsync(), new() { ViewingRequestId = viewingId, Rating = model.Rating, Comment = model.Comment }, ct); Saved("Your viewing review was submitted for moderation. It is not public yet."); return RedirectToAction(nameof(Activity)); }
            catch (CommunityApiException e) when (FormError(e)) { }
        }
        model.Viewing = await ReviewTargetAsync(viewingId, ct); return View(model);
    }
    [HttpGet("Properties/{propertyId:long}/Question"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> Ask(long propertyId, CancellationToken ct)
        => View(new QuestionFormViewModel { Target = await api.TargetAsync(await TokenAsync(), propertyId, ct) });
    [HttpPost("Properties/{propertyId:long}/Question"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> Ask(long propertyId, QuestionFormViewModel model, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { await api.QuestionAsync(await TokenAsync(), propertyId, new() { Text = model.Text }, ct); Saved("Your question was submitted for moderation. It is not public yet."); return RedirectToAction(nameof(Activity), new { kind = "Question" }); }
            catch (CommunityApiException e) when (FormError(e)) { }
        }
        model.Target = await api.TargetAsync(await TokenAsync(), propertyId, ct); return View(model);
    }
    [HttpGet("Properties/{propertyId:long}/Report"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> Report(long propertyId, CancellationToken ct)
        => View(new ReportFormViewModel { Target = await api.TargetAsync(await TokenAsync(), propertyId, ct) });
    [HttpPost("Properties/{propertyId:long}/Report"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> Report(long propertyId, ReportFormViewModel model, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { await api.ReportAsync(await TokenAsync(), propertyId, new() { Reason = model.Reason, Description = model.Description }, ct); Saved("Your private report was recorded. Reports are not an emergency channel; review and resolution are part of the upcoming admin workflow."); return RedirectToAction(nameof(Activity), new { kind = "Report" }); }
            catch (CommunityApiException e) when (FormError(e)) { }
        }
        model.Target = await api.TargetAsync(await TokenAsync(), propertyId, ct); return View(model);
    }
    [HttpGet("Activity"), Authorize(Policy = "Tenant")]
    public async Task<IActionResult> Activity([FromQuery] CommunityPageRequest request, string kind = "Review", CancellationToken ct = default)
        => !ModelState.IsValid ? BadRequest() : View(new CommunityListViewModel<KhayaMap.Shared.Contracts.Responses.CommunityActivityResponse>((await api.ActivityAsync(await TokenAsync(), kind, request.Page, ct))!, kind));
    [HttpGet("Landlord"), Authorize(Policy = "Landlord")]
    public async Task<IActionResult> Landlord([FromQuery] CommunityPageRequest request, string kind = "Question", CancellationToken ct = default)
        => !ModelState.IsValid ? BadRequest() : View("Landlord", new CommunityListViewModel<KhayaMap.Shared.Contracts.Responses.LandlordCommunityResponse>((await api.LandlordAsync(await TokenAsync(), kind, request.Page, ct))!, kind));
    [HttpPost("Landlord/{kind}/{id:long}/Reply"), Authorize(Policy = "Landlord")]
    public async Task<IActionResult> Reply(string kind, long id, CreateReplyRequest request, CancellationToken ct)
    {
        if (kind is not ("Review" or "Question")) return BadRequest();
        if (ModelState.IsValid)
        {
            try { await api.ReplyAsync(await TokenAsync(), kind, id, request, ct); Saved("Your response was submitted for moderation. It is not public yet."); return RedirectToAction(nameof(Landlord), new { kind }); }
            catch (CommunityApiException e) when (FormError(e)) { }
        }
        return View("Landlord", new CommunityListViewModel<KhayaMap.Shared.Contracts.Responses.LandlordCommunityResponse>((await api.LandlordAsync(await TokenAsync(), kind, 1, ct))!, kind));
    }
    [HttpGet("Moderation"), Authorize(Policy = "Administrator")]
    public async Task<IActionResult> Moderation([FromQuery] CommunityModerationListRequest request, CancellationToken ct)
        => !ModelState.IsValid ? BadRequest() : View("Moderation", new CommunityModerationViewModel((await api.ModerationAsync(await TokenAsync(), request, ct))!, request));
    [HttpPost("Moderation/{kind}/{id:long}"), Authorize(Policy = "Administrator")]
    public async Task<IActionResult> Moderate(CommunityContentKind kind, long id, CommunityModerationRequest request, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            try { await api.ModerateAsync(await TokenAsync(), kind, id, request, ct); Saved("The moderation decision was recorded."); return RedirectToAction(nameof(Moderation), new { kind }); }
            catch (CommunityApiException e) when (FormError(e)) { }
        }
        var filter = new CommunityModerationListRequest { Kind = kind };
        return View("Moderation", new CommunityModerationViewModel((await api.ModerationAsync(await TokenAsync(), filter, ct))!, filter));
    }
}
