using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.Services;

public sealed class ViewingApiException(int status, string message) : Exception(message)
{ public int Status { get; } = status; }

public sealed class ViewingsApiClient(HttpClient client)
{
    public Task<ViewingTargetResponse?> TargetAsync(string token, long unit, CancellationToken ct) => SendAsync<ViewingTargetResponse>(token, HttpMethod.Get, $"viewings/units/{unit}", null, ct);
    public Task<ViewingResponse?> GetAsync(string token, long id, CancellationToken ct) => SendAsync<ViewingResponse>(token, HttpMethod.Get, $"viewings/{id}", null, ct);
    public Task<ViewingListResponse?> ListAsync(string token, bool landlord, ViewingListRequest request, CancellationToken ct)
        => SendAsync<ViewingListResponse>(token, HttpMethod.Get, $"viewings/{(landlord ? "landlord" : "mine")}?page={request.Page}&status={Uri.EscapeDataString(request.Status ?? "")}", null, ct);
    public Task<CreatedViewingResponse?> CreateAsync(string token, CreateViewingRequest request, CancellationToken ct) => SendAsync<CreatedViewingResponse>(token, HttpMethod.Post, "viewings", request, ct);
    public Task DecideAsync(string token, long id, DecideViewingRequest request, CancellationToken ct) => SendAsync<object>(token, HttpMethod.Patch, $"viewings/{id}/decision", request, ct);
    public Task CancelAsync(string token, long id, ViewingVersionRequest request, CancellationToken ct) => SendAsync<object>(token, HttpMethod.Patch, $"viewings/{id}/cancel", request, ct);
    public Task<NotificationListResponse?> NotificationsAsync(string token, int page, CancellationToken ct) => SendAsync<NotificationListResponse>(token, HttpMethod.Get, $"notifications?page={page}", null, ct);
    public Task MarkReadAsync(string token, long id, ViewingVersionRequest request, CancellationToken ct) => SendAsync<object>(token, HttpMethod.Patch, $"notifications/{id}/read", request, ct);
    private async Task<T?> SendAsync<T>(string token, HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, "api/v1/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        using var response = await client.SendAsync(request, ct);
        if ((int)response.StatusCode >= 500) response.EnsureSuccessStatusCode();
        if (!response.IsSuccessStatusCode)
        {
            string? message = null;
            if (response.Content.Headers.ContentType?.MediaType is "application/json" or "application/problem+json")
            {
                using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
                if (problem.RootElement.TryGetProperty("title", out var title)) message = title.GetString();
            }
            throw new ViewingApiException((int)response.StatusCode, message ?? "The viewing service could not complete this request.");
        }
        return response.StatusCode == HttpStatusCode.NoContent ? default : await response.Content.ReadFromJsonAsync<T>(ct);
    }
}
