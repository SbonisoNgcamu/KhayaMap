using System.Security.Claims;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace KhayaMap.Application.Interfaces.Services;

public enum AccountUpdateResult { Updated, NotFound, Conflict, Invalid }

public interface IAccountService
{
    Task<bool> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);
    Task<ClaimsPrincipal?> AuthenticateAsync(LoginRequest request, CancellationToken cancellationToken);
    Task<ClaimsPrincipal?> ValidateAsync(ClaimsPrincipal principal);
    Task<AccountResponse?> GetAsync(string userId, CancellationToken cancellationToken);
    Task<AccountUpdateResult> UpdateAsync(string userId, UpdateProfileRequest request, CancellationToken cancellationToken);
    Task RevokeAsync(string userId);
}
