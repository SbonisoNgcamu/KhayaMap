using System.Net;
using System.Security.Claims;
using Accomodations.Services;
using Accomodations.ViewModels;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Accomodations.Controllers;

[RequireHttps, RequestSizeLimit(16 * 1024), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountController(AccountApiClient client, ILogger<AccountController> logger) : Controller
{
    [HttpGet, AllowAnonymous]
    public IActionResult Login(string? returnUrl = null)
        => User.Identity?.IsAuthenticated is true ? RedirectToAction(nameof(Profile)) : View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost, AllowAnonymous, EnableRateLimiting("accounts")]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken cancellationToken)
    {
        if (ModelState.IsValid)
        {
            try
            {
                var token = await client.LoginAsync(new LoginRequest { Email = model.Email, Password = model.Password }, cancellationToken);
                if (token is not null)
                {
                    var account = await client.GetAsync(token.AccessToken, cancellationToken);
                    if (account is not null)
                    {
                        var properties = new AuthenticationProperties
                        {
                            IsPersistent = false,
                            ExpiresUtc = DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(token.ExpiresIn - 5, 1, 1800)),
                            AllowRefresh = false
                        };
                        properties.StoreTokens([new AuthenticationToken { Name = "access_token", Value = token.AccessToken }]);
                        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, Principal(account), properties);
                        return Url.IsLocalUrl(model.ReturnUrl) ? LocalRedirect(model.ReturnUrl) : RedirectToAction(nameof(Profile));
                    }
                }
                ModelState.AddModelError("", "Unable to sign in. Check your email and password, or try again later.");
            }
            catch (Exception exception) when (ExploreController.IsApiFailure(exception, cancellationToken)) { Unavailable(exception); }
        }
        ClearPassword(nameof(model.Password));
        model.Password = "";
        return View(model);
    }

    [HttpGet, AllowAnonymous]
    public IActionResult Register(RegistrationAccountType accountType = RegistrationAccountType.Tenant)
        => User.Identity?.IsAuthenticated is true ? RedirectToAction(nameof(Profile))
            : View(new RegisterViewModel { AccountType = Enum.IsDefined(accountType) ? accountType : RegistrationAccountType.Tenant });

    [HttpPost, AllowAnonymous, EnableRateLimiting("accounts")]
    public async Task<IActionResult> Register(RegisterViewModel model, CancellationToken cancellationToken)
    {
        if (model.Password.Length < 12) ModelState.AddModelError(nameof(model.Password), "Use at least 12 characters with uppercase, lowercase, a number and a symbol.");
        if (ModelState.IsValid)
        {
            try
            {
                var status = await client.RegisterAsync(new RegisterRequest
                {
                    Email = model.Email, Password = model.Password, FirstName = model.FirstName,
                    LastName = model.LastName, AccountType = model.AccountType
                }, cancellationToken);
                if (status == HttpStatusCode.Created)
                {
                    TempData["AccountMessage"] = "Your account is ready. Sign in to finish your profile.";
                    return RedirectToAction(nameof(Login));
                }
                ModelState.AddModelError("", status == HttpStatusCode.TooManyRequests ? "Too many attempts. Please wait a minute before trying again."
                    : "Unable to create this account. Check your details and password, or sign in if you already registered.");
            }
            catch (Exception exception) when (ExploreController.IsApiFailure(exception, cancellationToken)) { Unavailable(exception); }
        }
        ClearPassword(nameof(model.Password)); ClearPassword(nameof(model.ConfirmPassword));
        model.Password = model.ConfirmPassword = "";
        return View(model);
    }

    [HttpGet, Authorize]
    public async Task<IActionResult> Profile(CancellationToken cancellationToken)
    {
        try
        {
            var account = await client.GetAsync(await TokenAsync(), cancellationToken);
            if (account is null) return await ExpiredAsync();
            ViewData["Account"] = account;
            return View(new UpdateProfileRequest
            {
                FirstName = account.FirstName, LastName = account.LastName, PhoneNumber = account.PhoneNumber,
                Version = string.IsNullOrEmpty(account.Version) ? "new" : account.Version,
                LandlordDisplayName = account.Landlord?.DisplayName, LandlordDescription = account.Landlord?.Description,
                LandlordContactPhone = account.Landlord?.ContactPhone, LandlordVersion = account.Landlord?.Version
            });
        }
        catch (Exception exception) when (ExploreController.IsApiFailure(exception, cancellationToken))
        {
            Unavailable(exception);
            return View("Unavailable");
        }
    }

    [HttpPost, Authorize, EnableRateLimiting("accounts")]
    public async Task<IActionResult> Profile(UpdateProfileRequest model, CancellationToken cancellationToken)
    {
        try
        {
            var token = await TokenAsync();
            var account = await client.GetAsync(token, cancellationToken);
            if (account is null) return await ExpiredAsync();
            ViewData["Account"] = account;
            if (account.Landlord is not null && string.IsNullOrWhiteSpace(model.LandlordDisplayName))
                ModelState.AddModelError(nameof(model.LandlordDisplayName), "Enter your landlord display name.");
            if (ModelState.IsValid)
            {
                var status = await client.UpdateAsync(token, model, cancellationToken);
                if (status == HttpStatusCode.NoContent)
                {
                    TempData["AccountMessage"] = "Your profile has been saved.";
                    return RedirectToAction(nameof(Profile));
                }
                if (status == HttpStatusCode.Unauthorized) return await ExpiredAsync();
                if (status == HttpStatusCode.Conflict)
                {
                    Response.StatusCode = StatusCodes.Status409Conflict;
                    ModelState.AddModelError("", "Your profile changed in another session. Reload this page before saving again.");
                }
                else ModelState.AddModelError("", "We couldn't save your profile. Check the fields or try again shortly.");
            }
            return View(model);
        }
        catch (Exception exception) when (ExploreController.IsApiFailure(exception, cancellationToken))
        {
            Unavailable(exception);
            return View("Unavailable");
        }
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        try { await client.LogoutAsync(await TokenAsync(), cancellationToken); }
        catch (Exception exception) when (ExploreController.IsApiFailure(exception, cancellationToken))
        {
            logger.LogWarning("Remote session revocation unavailable ({ErrorType}).", exception.GetType().Name);
            TempData["AccountMessage"] = "You are signed out of this browser. We couldn't reach the account service to sign out other sessions; they expire within 30 minutes.";
        }
        finally { await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme); }
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public IActionResult AccessDenied() { Response.StatusCode = 403; return View(); }

    private async Task<string> TokenAsync() => await HttpContext.GetTokenAsync("access_token") ?? "";
    private async Task<IActionResult> ExpiredAsync()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        TempData["AccountMessage"] = "Your session ended. Please sign in again.";
        return RedirectToAction(nameof(Login));
    }

    private void ClearPassword(string key)
    {
        // Remove attempted values while keeping validation messages.
        if (ModelState.TryGetValue(key, out var entry)) entry.RawValue = entry.AttemptedValue = null;
    }

    private void Unavailable(Exception exception)
    {
        logger.LogWarning("Account service unavailable ({ErrorType}).", exception.GetType().Name);
        if (exception is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests })
        {
            Response.StatusCode = StatusCodes.Status429TooManyRequests;
            ModelState.AddModelError("", "Too many attempts. Please wait a minute before trying again.");
            return;
        }
        Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        ModelState.AddModelError("", "We couldn't reach the account service. Please try again in a moment.");
    }

    private static ClaimsPrincipal Principal(AccountResponse account)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, account.UserId), new(ClaimTypes.Name, account.Email) };
        claims.AddRange(account.Roles.Select(role => new Claim(ClaimTypes.Role, role)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }
}
