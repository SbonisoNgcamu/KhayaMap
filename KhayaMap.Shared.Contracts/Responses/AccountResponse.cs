namespace KhayaMap.Shared.Contracts.Responses;

public sealed record AccountResponse(string UserId, string Email, string FirstName, string LastName,
    string? PhoneNumber, string[] Roles, string Version, LandlordAccountResponse? Landlord);

public sealed record LandlordAccountResponse(string DisplayName, string? Description, string? ContactPhone,
    string VerificationStatus, string Version);

// Matches the framework's opaque bearer token response. Tokens never reach browser JavaScript.
public sealed record AccountTokenResponse(string TokenType, string AccessToken, long ExpiresIn);
