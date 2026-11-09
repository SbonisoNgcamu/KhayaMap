using System.Text.Json;
using Accomodations.Services;
using Accomodations.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace Accomodations.Controllers;

public sealed class DiagnosticsController(
    IHealthApiClient healthClient,
    ILogger<DiagnosticsController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        try
        {
            var health = await healthClient.GetHealthAsync(cancellationToken);
            return View(new DiagnosticsViewModel(health, null));
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException ||
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Unable to retrieve API health.");
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return View(new DiagnosticsViewModel(null,
                "The API is unavailable. Start KhayaMap.Api and check the configured API address."));
        }
    }
}
