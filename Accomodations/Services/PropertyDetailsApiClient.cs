using System.Net;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;

namespace Accomodations.Services;

public sealed class PropertyDetailsApiClient(HttpClient client) : IPropertyDetailsApiClient
{
    private const int MaximumImageBytes = 6 * 1024 * 1024;

    public async Task<PropertyDetailsResponse?> GetAsync(long id, PropertyDetailsRequest request, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync($"api/v1/listings/{id}?unitPage={request.UnitPage}&reviewPage={request.ReviewPage}", cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<PropertyDetailsResponse>(cancellationToken)
            ?? throw new HttpRequestException("The details API returned an empty response.");
    }

    public async Task<PublicImageDownload?> GetImageAsync(long id, long imageId, long? unitId, CancellationToken cancellationToken)
    {
        var path = $"api/v1/listings/{id}/images/{imageId}" + (unitId.HasValue ? $"?unitId={unitId.Value}" : "");
        using var response = await client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var contentType = response.Content.Headers.ContentType?.MediaType;
        if (contentType is not ("image/jpeg" or "image/png" or "image/webp") || response.Content.Headers.ContentLength > MaximumImageBytes)
            throw new HttpRequestException("Unsupported public image response.");
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        int read;
        while ((read = await input.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaximumImageBytes) throw new HttpRequestException("Public image exceeds the size limit.");
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
        return new PublicImageDownload(buffer.ToArray(), contentType);
    }
}
