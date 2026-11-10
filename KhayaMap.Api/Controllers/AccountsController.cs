using System.Security.Claims;
using KhayaMap.Application.Interfaces.Services;
using KhayaMap.Shared.Contracts.Requests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace KhayaMap.Api.Controllers;

[ApiController, Route("api/v1/auth"), RequireHttps, RequestSizeLimit(16 * 1024)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountsController(IAccountService accounts) : ControllerBase
{
    [HttpPost("register"), AllowAnonymous, EnableRateLimiting("accounts")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (!await accounts.RegisterAsync(request, cancellationToken))
            return Problem(statusCode: 400, title: "Unable to create this account. Check your details, use a strong password, or sign in if you already registered.");
        return StatusCode(StatusCodes.Status201Created);
    }

    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("accounts")]
    [ProducesResponseType(typeof(AccessTokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var principal = await accounts.AuthenticateAsync(request, cancellationToken);
        if (principal is null) return Problem(statusCode: 401, title: "Unable to sign in. Check your details or try again later.");
        return SignIn(principal, authenticationScheme: IdentityConstants.BearerScheme);
    }

    [HttpGet("me"), Authorize]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var profile = await accounts.GetAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, cancellationToken);
        return profile is null ? Unauthorized() : Ok(profile);
    }

    [HttpPut("me"), Authorize, EnableRateLimiting("accounts")]
    public async Task<IActionResult> Update(UpdateProfileRequest request, CancellationToken cancellationToken)
        => await accounts.UpdateAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, request, cancellationToken) switch
        {
            AccountUpdateResult.Updated => NoContent(),
            AccountUpdateResult.Conflict => Problem(statusCode: 409, title: "Your profile changed. Reload it before saving again."),
            AccountUpdateResult.Invalid => Problem(statusCode: 400, title: "Check your profile details. Landlords need a display name."),
            _ => Unauthorized()
        };

    [HttpPost("logout"), Authorize]
    public async Task<IActionResult> Logout()
    {
        await accounts.RevokeAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return NoContent();
    }
}
