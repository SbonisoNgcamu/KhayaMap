using System.Globalization;
using System.Reflection;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.WebUtilities;

namespace Accomodations.Services;

public sealed class ListingsApiClient(HttpClient client) : IListingsApiClient
{
    public async Task<ListingSearchResponse> SearchAsync(ListingSearchRequest request, CancellationToken cancellationToken)
    {
        var values = typeof(ListingSearchRequest).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(property => new { property.Name, Value = property.GetValue(request) })
            .Where(x => x.Value is not null)
            .ToDictionary(x => x.Name, x => Convert.ToString(x.Value, CultureInfo.InvariantCulture));
        return await client.GetFromJsonAsync<ListingSearchResponse>(
            QueryHelpers.AddQueryString("api/v1/listings", values), cancellationToken)
            ?? throw new HttpRequestException("The listing API returned an empty response.");
    }

    public async Task<DiscoveryFiltersResponse> GetFiltersAsync(CancellationToken cancellationToken) =>
        await client.GetFromJsonAsync<DiscoveryFiltersResponse>("api/v1/listings/filters", cancellationToken)
        ?? throw new HttpRequestException("The reference API returned an empty response.");
}
