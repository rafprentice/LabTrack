using LabTrack.Services;
using LabTrack.Services.Inventory;
using LabTrack.ViewModels.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>
/// Equipment inventory. Admins manage all equipment; an Organization manages
/// only the equipment in its own laboratories (enforced in EquipmentService).
/// </summary>
[Authorize(Roles = "Admin,Organization")]
public class EquipmentController : Controller
{
    private readonly IEquipmentService _equipment;
    private readonly TimeProvider _clock;

    public EquipmentController(IEquipmentService equipment, TimeProvider clock)
    {
        _equipment = equipment;
        _clock = clock;
    }

    private UserScope Scope => UserScope.From(User);

    // GET /Equipment?search=scope&categoryId=1&laboratoryId=2&condition=Good&sort=Newest&page=2
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] EquipmentQuery query, CancellationToken ct)
    {
        return View(await _equipment.GetIndexAsync(query, Scope, ct));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var item = await _equipment.GetDetailsAsync(id, Scope, ct);
        return item is null ? NotFound() : View(item);
    }

    // GET /Equipment/Create?laboratoryId=3
    [HttpGet]
    public async Task<IActionResult> Create(int? laboratoryId, CancellationToken ct)
    {
        var form = await _equipment.NewFormAsync(Scope, laboratoryId, ct);
        if (form.Laboratories.Count == 0)
        {
            TempData["Flash"] = "Add a laboratory first. Every equipment item belongs to a laboratory.";
            TempData["FlashType"] = "warning";
            return RedirectToAction("Create", "Laboratories");
        }
        return View(form);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> Create(EquipmentFormViewModel form, CancellationToken ct)
    {
        form.Id = null;
        if (!ModelState.IsValid)
        {
            await _equipment.FillFormAsync(form, Scope, ct);
            return View(form);
        }

        var result = await _equipment.CreateAsync(form, Scope, ct);
        if (!result.Succeeded)
        {
            AddErrors(result);
            await _equipment.FillFormAsync(form, Scope, ct);
            return View(form);
        }

        TempData["Flash"] = $"“{form.Name!.Trim()}” was added.";
        return RedirectToAction(nameof(Details), new { id = result.Id });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var form = await _equipment.GetEditFormAsync(id, Scope, ct);
        return form is null ? NotFound() : View(form);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> Edit(int id, EquipmentFormViewModel form, CancellationToken ct)
    {
        form.Id = id; // the route decides which item is edited, not a form field
        if (!ModelState.IsValid)
        {
            await _equipment.FillFormAsync(form, Scope, ct);
            return View(form);
        }

        var result = await _equipment.UpdateAsync(id, form, Scope, ct);
        if (result.NotFound) return NotFound();
        if (!result.Succeeded)
        {
            AddErrors(result);
            await _equipment.FillFormAsync(form, Scope, ct);
            return View(form);
        }

        TempData["Flash"] = "Changes saved.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // GET shows a confirmation page; POST does the delete.
    [HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var item = await _equipment.GetDetailsAsync(id, Scope, ct);
        return item is null ? NotFound() : View(item);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken ct)
    {
        var result = await _equipment.DeleteAsync(id, Scope, ct);
        if (result.NotFound) return NotFound();

        if (!result.Succeeded)
        {
            TempData["Flash"] = result.Errors.Values.First();
            TempData["FlashType"] = "error";
            return RedirectToAction(nameof(Details), new { id });
        }

        TempData["Flash"] = "Equipment deleted.";
        return RedirectToAction(nameof(Index));
    }

    // POST /Equipment/Repair/5   count=1, writeOff=false: units set aside for repair are fixed (back on the shelf)
    //                           count=1, writeOff=true:  they can't be fixed (taken off the total)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Repair(int id, int count, bool writeOff, CancellationToken ct)
    {
        var result = await _equipment.FinishRepairAsync(id, count, writeOff, Scope, ct);
        if (result.NotFound) return NotFound();
        var units = count == 1 ? "1 unit" : $"{count} units";
        TempData["Flash"] = result.Succeeded
            ? writeOff ? $"{units} written off." : $"{units} back on the shelf."
            : result.Errors.Values.First();
        TempData["FlashType"] = result.Succeeded ? "success" : "warning";
        return RedirectToAction(nameof(Details), new { id });
    }

    // GET /Equipment/Export?...same filters as Index  -> CSV download
    [HttpGet]
    public async Task<IActionResult> Export([FromQuery] EquipmentQuery query, CancellationToken ct)
    {
        var bytes = await _equipment.ExportCsvAsync(query, Scope, ct);
        var date = Helpers.LocalTime.Now(_clock).ToString("yyyy-MM-dd");
        return File(bytes, "text/csv", $"labtrack-equipment-{date}.csv");
    }

    private void AddErrors(ServiceResult result)
    {
        foreach (var (field, message) in result.Errors)
            ModelState.AddModelError(field, message);
    }
}
