using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.Services;

public sealed class AdminApiException(int status, string message) : Exception(message)
{ public int Status { get; } = status; }
public sealed class AdminApiClient(HttpClient client)
{
    private static string Query(AdminListRequest r) => $"?page={r.Page}&status={Uri.EscapeDataString(r.Status ?? "")}&search={Uri.EscapeDataString(r.Search ?? "")}";
    public Task<AdminDashboardResponse?> DashboardAsync(string token, CancellationToken ct) => SendAsync<AdminDashboardResponse>(token, HttpMethod.Get, "admin/dashboard", null, ct);
    public Task<CommunityPage<AdminPropertyRow>?> PropertiesAsync(string token, AdminListRequest r, CancellationToken ct) => SendAsync<CommunityPage<AdminPropertyRow>>(token, HttpMethod.Get, "admin/properties" + Query(r), null, ct);
    public Task<AdminPropertyResponse?> PropertyAsync(string token, long id, CancellationToken ct) => SendAsync<AdminPropertyResponse>(token, HttpMethod.Get, $"admin/properties/{id}/review", null, ct);
    public Task<ListingMutationResponse?> CreateAsync(string token, AdminCreatePropertyRequest r, CancellationToken ct) => SendAsync<ListingMutationResponse>(token, HttpMethod.Post, "admin/properties", r, ct);
    public Task ModerateAsync(string token, long id, ModerateListingRequest r, CancellationToken ct) => SendAsync<object>(token, HttpMethod.Patch, $"admin/properties/{id}/moderation", r, ct);
    public Task<CommunityPage<AdminVerificationRow>?> VerificationsAsync(string token, AdminListRequest r, CancellationToken ct) => SendAsync<CommunityPage<AdminVerificationRow>>(token, HttpMethod.Get, "admin/verifications" + Query(r), null, ct);
    public Task VerifyAsync(string token, long id, VerifyLandlordRequest r, CancellationToken ct) => SendAsync<object>(token, HttpMethod.Patch, $"admin/verifications/{id}", r, ct);
    public Task<CommunityPage<AdminReportRow>?> ReportsAsync(string token, AdminListRequest r, CancellationToken ct) => SendAsync<CommunityPage<AdminReportRow>>(token, HttpMethod.Get, "admin/reports" + Query(r), null, ct);
    public Task ResolveAsync(string token, long id, ResolveReportRequest r, CancellationToken ct) => SendAsync<object>(token, HttpMethod.Patch, $"admin/reports/{id}", r, ct);
    public Task<CommunityPage<AdminUserRow>?> UsersAsync(string token, AdminListRequest r, CancellationToken ct) => SendAsync<CommunityPage<AdminUserRow>>(token, HttpMethod.Get, "admin/users" + Query(r), null, ct);
    public Task UserAsync(string token, string id, ModerateUserRequest r, CancellationToken ct) => SendAsync<object>(token, HttpMethod.Patch, $"admin/users/{Uri.EscapeDataString(id)}", r, ct);
    public Task<CommunityPage<AdminAuditRow>?> AuditAsync(string token, AdminListRequest r, CancellationToken ct) => SendAsync<CommunityPage<AdminAuditRow>>(token, HttpMethod.Get, "admin/audit" + Query(r), null, ct);
    public Task<AdminReferenceOptions?> OptionsAsync(string token, CancellationToken ct) => SendAsync<AdminReferenceOptions>(token, HttpMethod.Get, "admin/options", null, ct);
    public Task<CommunityPage<AdminReferenceRow>?> ReferencesAsync(string token, AdminReferenceKind kind, AdminListRequest r, CancellationToken ct) => SendAsync<CommunityPage<AdminReferenceRow>>(token, HttpMethod.Get, $"admin/references/{kind}" + Query(r), null, ct);
    public Task ReferenceAsync(string token, AdminReferenceKind kind, long? id, AdminReferenceRequest r, CancellationToken ct) => SendAsync<object>(token, id.HasValue ? HttpMethod.Put : HttpMethod.Post, $"admin/references/{kind}" + (id.HasValue ? $"/{id}" : ""), r, ct);
    public Task<LandlordVerificationStatusResponse?> MyVerificationAsync(string token, CancellationToken ct) => SendAsync<LandlordVerificationStatusResponse>(token, HttpMethod.Get, "landlord/verification", null, ct);
    public Task RequestVerificationAsync(string token, CancellationToken ct) => SendAsync<object>(token, HttpMethod.Post, "landlord/verification", null, ct);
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
            throw new AdminApiException((int)response.StatusCode, message ?? "This administrative resource is unavailable.");
        }
        return response.StatusCode == HttpStatusCode.NoContent ? default : await response.Content.ReadFromJsonAsync<T>(ct);
    }
}
