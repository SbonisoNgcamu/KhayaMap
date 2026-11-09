using System.Net;
using System.Net.Http.Headers;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.Services;

public sealed class AccountApiClient(HttpClient client)
{
    public async Task<HttpStatusCode> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        using var response = await client.PostAsJsonAsync("api/v1/auth/register", request, cancellationToken);
        if ((int)response.StatusCode >= 500) response.EnsureSuccessStatusCode();
        return response.StatusCode;
    }

    public async Task<AccountTokenResponse?> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        using var response = await client.PostAsJsonAsync("api/v1/auth/login", request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<AccountTokenResponse>(cancellationToken)
            ?? throw new HttpRequestException("Empty authentication response.");
    }

    public async Task<AccountResponse?> GetAsync(string token, CancellationToken cancellationToken)
    {
        using var request = Create(HttpMethod.Get, "me", token);
        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<AccountResponse>(cancellationToken)
            ?? throw new HttpRequestException("Empty account response.");
    }

    public async Task<HttpStatusCode> UpdateAsync(string token, UpdateProfileRequest profile, CancellationToken cancellationToken)
    {
        using var request = Create(HttpMethod.Put, "me", token);
        request.Content = JsonContent.Create(profile);
        using var response = await client.SendAsync(request, cancellationToken);
        if ((int)response.StatusCode >= 500) response.EnsureSuccessStatusCode();
        return response.StatusCode;
    }

    public async Task LogoutAsync(string token, CancellationToken cancellationToken)
    {
        using var request = Create(HttpMethod.Post, "logout", token);
        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized) response.EnsureSuccessStatusCode();
    }

    private static HttpRequestMessage Create(HttpMethod method, string action, string token)
    {
        var request = new HttpRequestMessage(method, "api/v1/auth/" + action);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
}
