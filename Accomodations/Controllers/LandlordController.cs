using Accomodations.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accomodations.Controllers;

[Route("Landlord"), Authorize(Policy = "Landlord")]
public sealed class LandlordController(LandlordApiClient api, ILogger<LandlordController> logger)
    : PropertyEditorController(api, logger);