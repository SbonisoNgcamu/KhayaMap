using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.Services;

public sealed class LandlordApiException(int status, string message) : Exception(message)
{ public int Status { get; } = status; }

public class LandlordApiClient(HttpClient client)
{
    public Task<LandlordDashboardResponse?> MineAsync(string token, int page, CancellationToken ct)
        => SendAsync<LandlordDashboardResponse>(token, HttpMethod.Get, $"mine?page={page}", null, ct);
    public Task<ManagedPropertyResponse?> GetAsync(string token, long id, CancellationToken ct)
        => SendAsync<ManagedPropertyResponse>(token, HttpMethod.Get, id.ToString(), null, ct);
    public Task<LandlordOptionsResponse?> OptionsAsync(string token, CancellationToken ct)
        => SendAsync<LandlordOptionsResponse>(token, HttpMethod.Get, "options", null, ct);
    public Task<ListingMutationResponse?> ChangeAsync(string token, HttpMethod method, string path, object body, CancellationToken ct)
        => SendAsync<ListingMutationResponse>(token, method, path, body, ct);

    private async Task<T?> SendAsync<T>(string token, HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = Request(token, method, path);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        using var response = await client.SendAsync(request, ct);
        await CheckAsync(response, ct);
        return response.StatusCode == HttpStatusCode.NoContent ? default : await response.Content.ReadFromJsonAsync<T>(ct);
    }

    public async Task UploadAsync(string token, long id, long? unitId, string version, IReadOnlyList<IFormFile> files, CancellationToken ct)
    {
        using var request = Request(token, HttpMethod.Post, $"{id}/images" + (unitId.HasValue ? $"?unitId={unitId}" : ""));
        using var body = new MultipartFormDataContent();
        body.Add(new StringContent(version), "version");
        foreach (var file in files)
        {
            var part = new StreamContent(file.OpenReadStream());
            part.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);
            body.Add(part, "files", "photo" + Path.GetExtension(file.FileName).ToLowerInvariant());
        }
        request.Content = body;
        using var response = await client.SendAsync(request, ct);
        await CheckAsync(response, ct);
    }

    public async Task<PublicImageDownload> ImageAsync(string token, long id, long imageId, long? unitId, bool thumbnail, CancellationToken ct)
    {
        using var request = Request(token, HttpMethod.Get, $"{id}/images/{imageId}?thumbnail={thumbnail}" + (unitId.HasValue ? $"&unitId={unitId}" : ""));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        await CheckAsync(response, ct);
        var media = response.Content.Headers.ContentType?.MediaType;
        if (media is not ("image/jpeg" or "image/png" or "image/webp")) throw new HttpRequestException("Invalid image response.");
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream(); var chunk = new byte[65536]; int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > 6 * 1024 * 1024) throw new HttpRequestException("Image response exceeds the limit.");
            await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
        }
        return new(buffer.ToArray(), media);
    }

    protected virtual string RouteRoot => "api/v1/properties/";
    private HttpRequestMessage Request(string token, HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, RouteRoot + path);
        // The collection POST needs the collection root; a trailing slash is accepted by routing.
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
    private static async Task CheckAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        if ((int)response.StatusCode >= 500) response.EnsureSuccessStatusCode();
        string? message = null;
        if (response.Content.Headers.ContentType?.MediaType is "application/problem+json" or "application/json")
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (document.RootElement.TryGetProperty("title", out var title)) message = title.GetString();
        }
        throw new LandlordApiException((int)response.StatusCode, message ?? "We couldn't save this change. Check the details and try again.");
    }
}
