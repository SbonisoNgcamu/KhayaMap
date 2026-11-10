using Accomodations.Services;
using KhayaMap.Shared.Contracts.Requests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Accomodations.Controllers;

[Route("Admin/Editor"), Authorize(Policy = "Administrator")]
public sealed class AdminEditorController(AdminListingApiClient api, ILogger<AdminEditorController> logger) : PropertyEditorController(api, logger)
{
    public override Task<IActionResult> Index(int page = 1, CancellationToken ct = default)
        => Task.FromResult<IActionResult>(RedirectToAction("Properties", "Admin"));
    public override IActionResult Create() => RedirectToAction("Create", "Admin");
    public override Task<IActionResult> Create(PropertyInfoRequest request, CancellationToken ct)
        => Task.FromResult<IActionResult>(RedirectToAction("Create", "Admin"));
}
