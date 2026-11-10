namespace Accomodations.Services;

public sealed class AdminListingApiClient(HttpClient client) : LandlordApiClient(client)
{
    protected override string RouteRoot => "api/v1/admin/properties/";
}
