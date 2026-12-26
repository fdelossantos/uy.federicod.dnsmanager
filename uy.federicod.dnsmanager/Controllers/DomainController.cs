using Microsoft.AspNetCore.Mvc;
using System.Text.RegularExpressions;
using uy.federicod.dnsmanager.Models;
using uy.federicod.dnsmanager.logic;
using uy.federicod.dnsmanager.logic.Models;

namespace uy.federicod.dnsmanager.UI.Controllers;

public class DomainController(Service service, Domains domains, ILogger<DomainController> logger) : Controller
{
    private string AccountId => User.Identity?.Name ?? "";
    private const string Unavailable = "El subdominio no está disponible para tu cuenta.";

    [HttpGet]
    public async Task<IActionResult> Register(string? id, string? zone)
    {
        string name = (id ?? "").Trim().ToLowerInvariant();
        string suffix = (zone ?? "").ToLowerInvariant();
        var zones = await service.GetAvailableZonesAsync();
        if (!Regex.IsMatch(name, SearchViewModel.LabelPattern) || !zones.TryGetValue(suffix, out var zoneId))
            return RedirectToAction("Index", "Search");

        var result = await service.SearchDomainAsync(name, zoneId);
        if (!result.Available)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction("Index", "Search", new { domain = name });
        }
        return View(new DomainRegistrationViewModel { DomainName = name, ZoneName = suffix });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(DomainRegistrationViewModel model)
    {
        if (string.IsNullOrWhiteSpace(AccountId))
            return Challenge();

        model.DomainName = (model.DomainName ?? "").Trim().ToLowerInvariant();
        model.ZoneName = (model.ZoneName ?? "").Trim().ToLowerInvariant();
        var zones = await service.GetAvailableZonesAsync();
        if (!zones.TryGetValue(model.ZoneName, out var zoneId))
        {
            ModelState.AddModelError(nameof(model.ZoneName), "La zona elegida ya no está disponible.");
            return View(model);
        }
        if (!ModelState.IsValid)
            return View(model);

        try
        {
            var availability = await service.SearchDomainAsync(model.DomainName, zoneId);
            if (!availability.Available)
            {
                ModelState.AddModelError(string.Empty, availability.Message);
                return View(model);
            }

            var account = new AccountModel
            {
                AccountId = AccountId,
                DisplayName = User.FindFirst("name")?.Value ?? AccountId
            };
            var request = new DomainRegistrationRequest
            {
                DomainName = model.DomainName,
                ZoneId = zoneId,
                ZoneName = model.ZoneName,
                DelegationType = model.DelegationType,
                HostedRecordType = model.HostedRecordType,
                HostedTarget = model.HostedTarget,
                NameServers = model.GetNormalizedNameservers()
            };
            var result = await domains.CreateAsync(request, account);
            if (!result.Ok)
            {
                ModelState.AddModelError(string.Empty, result.Message);
                return View(model);
            }

            TempData["Success"] = $"Registraste {model.DomainName}.{model.ZoneName}.";
            return RedirectToAction(nameof(My));
        }
        catch (Exception ex)
        {
            logger.LogError("Registration failed: {Error}", ex.GetType().Name);
            ModelState.AddModelError(string.Empty, "No pudimos confirmar el registro. Revisá tus subdominios antes de volver a intentarlo.");
            return View(model);
        }
    }

    public async Task<IActionResult> My()
    {
        if (string.IsNullOrWhiteSpace(AccountId))
            return Challenge();

        var zones = await service.GetAvailableZonesByIdAsync();
        var list = domains.GetDomains(AccountId);
        foreach (var domain in list)
            domain.ZoneName = zones.TryGetValue(domain.ZoneId, out var name) ? name : null;
        return View(list.OrderBy(domain => domain.DomainName).ThenBy(domain => domain.ZoneName).ToList());
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string? id, string? zonename)
    {
        var domain = await FindDomainAsync(id, zonename);
        return domain == null ? BackToList(Unavailable) : View(domain);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string? id, string? zonename)
    {
        var zones = await service.GetAvailableZonesAsync();
        if (string.IsNullOrWhiteSpace(id) || !zones.TryGetValue(zonename ?? "", out var zoneId))
            return BackToList(Unavailable);

        if (!await domains.DeleteUserDomainAsync(id, zoneId, zonename!, AccountId))
            return BackToList("No pudimos completar la eliminación. Revisá tus subdominios antes de volver a intentarlo.");

        TempData["Success"] = $"Eliminaste {id}.{zonename} y sus registros.";
        return RedirectToAction(nameof(My));
    }

    [HttpGet]
    public async Task<IActionResult> Manage(string? id, string? zonename)
    {
        var domain = await FindDomainAsync(id, zonename);
        if (domain == null)
            return BackToList(Unavailable);

        return View(new DomainManagementViewModel
        {
            Domain = domain,
            Records = domain.DelegationType == "Hosted"
                ? await domains.GetHostedRecordsAsync(domain.DomainName, domain.ZoneId, AccountId)
                : [],
            AttemptedType = TempData["HostedRecordType"] as string,
            AttemptedName = TempData["HostedRecordName"] as string,
            AttemptedContent = TempData["HostedRecordContent"] as string,
            AttemptedPriority = TempData["HostedRecordPriority"] as string
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> AddNameserver(NameserverChangeModel input) => ChangeNameserverAsync(input, true);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RemoveNameserver(NameserverChangeModel input) => ChangeNameserverAsync(input, false);

    private async Task<IActionResult> ChangeNameserverAsync(NameserverChangeModel input, bool add)
    {
        var zones = await service.GetAvailableZonesAsync();
        if (!zones.TryGetValue(input.ZoneName ?? "", out var zoneId) || string.IsNullOrWhiteSpace(input.DomainName))
            return BackToList(Unavailable);

        if (!HostedRecordRules.TryNormalizeHostname(input.Nameserver, out var server))
        {
            TempData["Error"] = "Ingresá el nombre completo del servidor, por ejemplo ns1.proveedor.example.";
        }
        else
        {
            var (ok, message) = add
                ? await domains.AddNameserverAsync(input.DomainName, zoneId, server, AccountId)
                : await domains.RemoveNameserverAsync(input.DomainName, zoneId, server, AccountId);
            TempData[ok ? "Success" : "Error"] = message;
        }
        return RedirectToAction(nameof(Manage), new { id = input.DomainName, zonename = input.ZoneName });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddHostedRecord(string zoneName, string domainName, string recordType,
        string recordName, string recordContent, string? recordPriority)
    {
        var zones = await service.GetAvailableZonesAsync();
        if (!zones.TryGetValue(zoneName ?? "", out var zoneId) || string.IsNullOrWhiteSpace(domainName))
            return BackToList(Unavailable);

        bool created = false;
        try
        {
            var result = await domains.CreateHostedRecordAsync(zoneId, domainName, recordType,
                recordName, recordContent, AccountId, recordPriority);
            created = result.Ok;
            TempData[created ? "Success" : "Error"] = result.Msg;
        }
        catch (Exception ex)
        {
            logger.LogError("Record creation failed: {Error}", ex.GetType().Name);
            TempData["Error"] = "No pudimos confirmar la publicación. Revisá la lista antes de volver a intentarlo.";
        }
        if (!created)
        {
            TempData["HostedRecordType"] = recordType ?? "A";
            TempData["HostedRecordName"] = recordName ?? "";
            TempData["HostedRecordContent"] = recordContent ?? "";
            TempData["HostedRecordPriority"] = recordPriority ?? "10";
        }
        return RedirectToAction(nameof(Manage), new { id = domainName, zonename = zoneName });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteHostedRecord(string zoneName, string domainName, string recordId)
    {
        var zones = await service.GetAvailableZonesAsync();
        if (!zones.TryGetValue(zoneName ?? "", out var zoneId) || string.IsNullOrWhiteSpace(domainName))
            return BackToList(Unavailable);

        var result = await domains.DeleteHostedRecordAsync(zoneId, domainName, recordId, AccountId);
        TempData[result.Ok ? "Success" : "Error"] = result.Msg;
        return RedirectToAction(nameof(Manage), new { id = domainName, zonename = zoneName });
    }

    private async Task<DomainModel?> FindDomainAsync(string? id, string? zoneName)
    {
        var zones = await service.GetAvailableZonesAsync();
        if (string.IsNullOrWhiteSpace(id) || !zones.TryGetValue(zoneName ?? "", out var zoneId))
            return null;

        var domain = await domains.GetUserDomainAsync(id, zoneId, AccountId);
        if (domain != null)
            domain.ZoneName = zoneName;
        return domain;
    }

    private IActionResult BackToList(string message)
    {
        TempData["Error"] = message;
        return RedirectToAction(nameof(My));
    }
}
