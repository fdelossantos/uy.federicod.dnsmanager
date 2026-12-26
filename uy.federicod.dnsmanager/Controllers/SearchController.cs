using Microsoft.AspNetCore.Mvc;
using uy.federicod.dnsmanager.logic;
using uy.federicod.dnsmanager.logic.Models;
using uy.federicod.dnsmanager.Models;

namespace uy.federicod.dnsmanager.UI.Controllers;

public class SearchController(Service service, ILogger<SearchController> logger) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? domain = null)
    {
        var zones = await service.GetAvailableZonesAsync();
        return View(new SearchViewModel { Domain = domain ?? "", Zones = zones.Keys.ToArray() });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(SearchViewModel model)
    {
        var zones = await service.GetAvailableZonesAsync();
        model.Zones = zones.Keys.ToArray();
        if (!ModelState.IsValid)
            return View(model);

        model.Results = await Task.WhenAll(zones.Select(async zone =>
        {
            try
            {
                return await service.SearchDomainAsync(model.Domain, zone.Value);
            }
            catch (Exception ex)
            {
                logger.LogWarning("Availability failed for {Zone}: {Error}", zone.Key, ex.GetType().Name);
                return new SearchModel
                {
                    Domain = model.Domain,
                    ZoneName = zone.Key,
                    Available = false,
                    Message = "No se pudo consultar esta zona. Volvé a intentar."
                };
            }
        }));
        return View(model);
    }

    // Keep legacy bookmarks usable without assuming there are search results.
    public IActionResult Found() => RedirectToAction(nameof(Index));
    public IActionResult NotAvailable() => RedirectToAction(nameof(Index));
}
