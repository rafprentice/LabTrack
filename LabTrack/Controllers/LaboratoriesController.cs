using LabTrack.Services;
using LabTrack.Services.Inventory;
using LabTrack.ViewModels.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>
/// Laboratories. Admins manage all labs and choose which Organization runs each one.
/// An Organization manages only its own labs (labs it creates are assigned to it).
/// </summary>
[Authorize(Roles = "Admin,Organization")]
public class LaboratoriesController : Controller
{
    private readonly ILaboratoryService _labs;
    private readonly ILabCalendarService _calendar;

    public LaboratoriesController(ILaboratoryService labs, ILabCalendarService calendar)
    {
        _labs = labs;
        _calendar = calendar;
    }

    private UserScope Scope => UserScope.From(User);

    [HttpGet]
    public async Task<IActionResult> Index(string? search, CancellationToken ct)
    {
        return View(await _labs.GetIndexAsync(search, Scope, ct));
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        return View(await _labs.NewFormAsync(Scope, ct));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LaboratoryFormViewModel form, CancellationToken ct)
    {
        form.Id = null;
        if (!ModelState.IsValid)
        {
            await _labs.FillFormAsync(form, Scope, ct);
            return View(form);
        }

        var result = await _labs.CreateAsync(form, Scope, ct);
        if (!result.Succeeded)
        {
            AddErrors(result);
            await _labs.FillFormAsync(form, Scope, ct);
            return View(form);
        }

        TempData["Flash"] = $"Laboratory “{form.Name!.Trim()}” was added. You can now add its equipment.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var form = await _labs.GetEditFormAsync(id, Scope, ct);
        return form is null ? NotFound() : View(form);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, LaboratoryFormViewModel form, CancellationToken ct)
    {
        form.Id = id;
        if (!ModelState.IsValid)
        {
            await _labs.FillFormAsync(form, Scope, ct);
            return View(form);
        }

        var result = await _labs.UpdateAsync(id, form, Scope, ct);
        if (result.NotFound) return NotFound();
        if (!result.Succeeded)
        {
            AddErrors(result);
            await _labs.FillFormAsync(form, Scope, ct);
            return View(form);
        }

        TempData["Flash"] = "Laboratory updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var lab = await _labs.GetRowAsync(id, Scope, ct);
        return lab is null ? NotFound() : View(lab);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id, CancellationToken ct)
    {
        var result = await _labs.DeleteAsync(id, Scope, ct);
        if (result.NotFound) return NotFound();

        if (!result.Succeeded)
        {
            TempData["Flash"] = result.Errors.Values.First();
            TempData["FlashType"] = "error";
            return RedirectToAction(nameof(Index));
        }

        TempData["Flash"] = "Laboratory deleted.";
        return RedirectToAction(nameof(Index));
    }

    private void AddErrors(ServiceResult result)
    {
        foreach (var (field, message) in result.Errors)
            ModelState.AddModelError(field, message);
    }

    // ------------------------------------------------------------ closed days

    // GET /Laboratories/ClosedDays   school holidays (Admin) and each lab's closed dates
    [HttpGet]
    public async Task<IActionResult> ClosedDays(CancellationToken ct) =>
        View(await _calendar.GetPageAsync(Scope, null, ct));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddClosedDay([Bind(Prefix = "Form")] ClosedDayForm form, CancellationToken ct)
    {
        var result = await _calendar.AddAsync(form, Scope, ct);
        if (!result.Succeeded)
        {
            foreach (var (field, message) in result.Errors)
                ModelState.AddModelError(string.IsNullOrEmpty(field) ? "" : $"Form.{field}", message);
            return View(nameof(ClosedDays), await _calendar.GetPageAsync(Scope, form, ct));
        }
        TempData["Flash"] = form.LaboratoryId is null
            ? "School holiday added. Students can't request equipment from any laboratory on that day."
            : "Closed day added. Students can't request equipment from that laboratory on that day.";
        TempData["FlashType"] = "success";
        return RedirectToAction(nameof(ClosedDays));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveClosedDay(int id, CancellationToken ct)
    {
        var result = await _calendar.RemoveAsync(id, Scope, ct);
        if (result.NotFound) return NotFound();
        TempData["Flash"] = result.Succeeded ? "Closed day removed." : result.Errors.Values.First();
        TempData["FlashType"] = result.Succeeded ? "success" : "warning";
        return RedirectToAction(nameof(ClosedDays));
    }
}
