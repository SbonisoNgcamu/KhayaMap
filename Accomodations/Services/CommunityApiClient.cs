using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.Services;

public sealed class CommunityApiException(int status, string message) : Exception(message)
{ public int Status { get; } = status; }

public sealed class CommunityApiClient(HttpClient client)
{
    public Task<CommunityTargetResponse?> TargetAsync(string token, long id, CancellationToken ct)
        => SendAsync<CommunityTargetResponse>(token, HttpMethod.Get, $"community/properties/{id}/target", null, ct);
    public Task<CommunityPage<FavouriteResponse>?> FavouritesAsync(string token, int page, CancellationToken ct)
        => SendAsync<CommunityPage<FavouriteResponse>>(token, HttpMethod.Get, $"favourites?page={page}", null, ct);
    public Task FavouriteAsync(string token, long unitId, bool save, CancellationToken ct)
        => SendAsync<object>(token, save ? HttpMethod.Put : HttpMethod.Delete, $"favourites/units/{unitId}", null, ct);
    public Task<CommunityPage<EligibleReviewResponse>?> EligibleAsync(string token, int page, long? viewingId, CancellationToken ct)
        => SendAsync<CommunityPage<EligibleReviewResponse>>(token, HttpMethod.Get, $"community/reviews/eligible?page={page}" + (viewingId.HasValue ? $"&viewingId={viewingId}" : ""), null, ct);
    public Task ReviewAsync(string token, CreateReviewRequest request, CancellationToken ct)
        => SendAsync<CommunityCreatedResponse>(token, HttpMethod.Post, "community/reviews", request, ct);
    public Task<CommunityPage<PublicQuestionResponse>?> QuestionsAsync(long propertyId, int page, CancellationToken ct)
        => SendAsync<CommunityPage<PublicQuestionResponse>>(null, HttpMethod.Get, $"community/properties/{propertyId}/questions?page={page}", null, ct);
    public Task QuestionAsync(string token, long propertyId, CreateQuestionRequest request, CancellationToken ct)
        => SendAsync<CommunityCreatedResponse>(token, HttpMethod.Post, $"community/properties/{propertyId}/questions", request, ct);
    public Task ReportAsync(string token, long propertyId, CreateReportRequest request, CancellationToken ct)
        => SendAsync<CommunityCreatedResponse>(token, HttpMethod.Post, $"community/properties/{propertyId}/reports", request, ct);
    public Task ReplyAsync(string token, string kind, long id, CreateReplyRequest request, CancellationToken ct)
        => SendAsync<CommunityCreatedResponse>(token, HttpMethod.Post, kind == "Review" ? $"community/reviews/{id}/response" : $"community/questions/{id}/answer", request, ct);
    public Task<CommunityPage<CommunityActivityResponse>?> ActivityAsync(string token, string kind, int page, CancellationToken ct)
        => SendAsync<CommunityPage<CommunityActivityResponse>>(token, HttpMethod.Get, $"community/activity?kind={Uri.EscapeDataString(kind)}&page={page}", null, ct);
    public Task<CommunityPage<LandlordCommunityResponse>?> LandlordAsync(string token, string kind, int page, CancellationToken ct)
        => SendAsync<CommunityPage<LandlordCommunityResponse>>(token, HttpMethod.Get, $"community/landlord?kind={Uri.EscapeDataString(kind)}&page={page}", null, ct);
    public Task<CommunityPage<CommunityModerationResponse>?> ModerationAsync(string token, CommunityModerationListRequest request, CancellationToken ct)
        => SendAsync<CommunityPage<CommunityModerationResponse>>(token, HttpMethod.Get, $"community/moderation?kind={request.Kind}&status={Uri.EscapeDataString(request.Status)}&page={request.Page}", null, ct);
    public Task ModerateAsync(string token, CommunityContentKind kind, long id, CommunityModerationRequest request, CancellationToken ct)
        => SendAsync<object>(token, HttpMethod.Patch, $"community/moderation/{kind}/{id}", request, ct);

    private async Task<T?> SendAsync<T>(string? token, HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, "api/v1/" + path);
        if (!string.IsNullOrEmpty(token)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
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
            throw new CommunityApiException((int)response.StatusCode, message ?? "This community resource is unavailable.");
        }
        return response.StatusCode == HttpStatusCode.NoContent ? default : await response.Content.ReadFromJsonAsync<T>(ct);
    }
}
