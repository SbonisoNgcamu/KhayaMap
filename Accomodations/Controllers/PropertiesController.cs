using Accomodations.Services;
using Accomodations.ViewModels;
using KhayaMap.Shared.Contracts.Requests;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Accomodations.Controllers;

[Route("Properties")]
public sealed class PropertiesController(IPropertyDetailsApiClient client, CommunityApiClient community, IOptions<MapOptions> map,
    ILogger<PropertiesController> logger) : Controller
{
    [HttpGet("{id:long}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Details(long id, [FromQuery] PropertyDetailsRequest request, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View("Unavailable", new PropertyUnavailableViewModel("Check this link", "The unit or review page number is invalid. Please open this place again from Explore."));
        }
        try
        {
            var property = await client.GetAsync(id, request, cancellationToken);
            if (property is null)
            {
                Response.StatusCode = StatusCodes.Status404NotFound;
                return View("Unavailable", new PropertyUnavailableViewModel("This place isn’t available here", "It may have been removed or not published. Explore the map for currently available places."));
            }
            var gallery = property.Images.Concat(property.Units.SelectMany(x => x.Images)).Select(image =>
                new GalleryImageViewModel(image.Id, image.RentalUnitId, image.AltText,
                    Url.Action(nameof(Image), "Properties", new { id, imageId = image.Id, unitId = image.RentalUnitId })!)).ToArray();
            var questions = await community.QuestionsAsync(id, request.QuestionPage, cancellationToken);
            return View(new PropertyDetailsViewModel(property, map.Value, gallery, questions));
        }
        catch (CommunityApiException exception) when (exception.Status == 404)
        {
            Response.StatusCode = 404;
            return View("Unavailable", new PropertyUnavailableViewModel("This place is no longer available", "Open Explore for currently published places."));
        }
        catch (Exception exception) when (ExploreController.IsApiFailure(exception, cancellationToken) || exception is CommunityApiException)
        {
            logger.LogWarning("Property details are unavailable ({ErrorType}).", exception.GetType().Name);
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return View("Unavailable", new PropertyUnavailableViewModel("We couldn’t load this place just yet", "Please try again in a moment. Your search is still available on the map."));
        }
    }

    [HttpGet("{id:long}/images/{imageId:long}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Image(long id, long imageId, [FromQuery] long? unitId, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest();
        try
        {
            var image = await client.GetImageAsync(id, imageId, unitId, cancellationToken);
            if (image is null) return NotFound();
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(image.Content, image.ContentType);
        }
        catch (Exception exception) when (ExploreController.IsApiFailure(exception, cancellationToken))
        {
            logger.LogWarning("Property image is unavailable ({ErrorType}).", exception.GetType().Name);
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
