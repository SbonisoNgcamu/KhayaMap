using System.Text.Json;
using Accomodations.Services;
using Accomodations.ViewModels;
using KhayaMap.Shared.Contracts.Requests;
using KhayaMap.Shared.Contracts.Responses;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Accomodations.Controllers;

public sealed class ExploreController(IListingsApiClient listings, IOptions<MapOptions> map,
    ILogger<ExploreController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        try
        {
            return View(new ExploreViewModel(await listings.GetFiltersAsync(cancellationToken), map.Value, null));
        }
        catch (Exception exception) when (IsApiFailure(exception, cancellationToken))
        {
            logger.LogWarning("Explore reference data is unavailable ({ErrorType}).", exception.GetType().Name);
            return View(new ExploreViewModel(new([], [], []), map.Value,
                "We couldn’t load the search options. You can retry or search with a location and budget."));
        }
    }

    // Same-origin browser boundary; all searches still go to the API through the typed client.
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Results([FromQuery] ListingSearchRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            return Ok(await listings.SearchAsync(request, cancellationToken));
        }
        catch (Exception exception) when (IsApiFailure(exception, cancellationToken))
        {
            logger.LogWarning("Listing search is unavailable ({ErrorType}).", exception.GetType().Name);
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Listings are temporarily unavailable", detail: "Please try again in a moment.");
        }
    }

    internal static bool IsApiFailure(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or JsonException ||
        exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;
}
