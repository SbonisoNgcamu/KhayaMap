using System.Diagnostics;
using Accomodations.Models;
using Microsoft.AspNetCore.Mvc;
using Accomodations.Services;
using Accomodations.ViewModels;
using KhayaMap.Shared.Contracts.Requests;

namespace Accomodations.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly IListingsApiClient _listings;

        public HomeController(ILogger<HomeController> logger, IListingsApiClient listings)
        {
            _logger = logger;
            _listings = listings;
        }

        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            try
            {
                var filters = await _listings.GetFiltersAsync(cancellationToken);
                var results = await _listings.SearchAsync(new ListingSearchRequest { PageSize = 3 }, cancellationToken);
                return View(new HomeDiscoveryViewModel(filters, results.Items, null));
            }
            catch (Exception exception) when (ExploreController.IsApiFailure(exception, cancellationToken))
            {
                _logger.LogWarning("Home discovery data is unavailable ({ErrorType}).", exception.GetType().Name);
                return View(new HomeDiscoveryViewModel(new([], [], []), [], "Listings are taking a moment. Please try Explore Map again shortly."));
            }
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
