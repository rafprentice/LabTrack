using LabTrack.Services;
using LabTrack.Services.Accounts;
using LabTrack.ViewModels.Accounts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>Settings for the logged-in Admin, Organization or Student: account details and password.</summary>
[Authorize(Roles = "Admin,Organization,Student")]
public class SettingsController : Controller
{
    private readonly IAccountSettingsService _settings;

    public SettingsController(IAccountSettingsService settings)
    {
        _settings = settings;
    }

    private string UserId => UserScope.From(User).UserId;

    // GET /Settings
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var model = await _settings.GetAsync(UserId, ct);
        return model is null ? NotFound() : View(model);
    }

    // GET /Settings/FirstLogin   a temporary password (from the Admin) must be replaced before anything else
    [HttpGet]
    public async Task<IActionResult> FirstLogin(CancellationToken ct)
    {
        var info = await _settings.FirstLoginInfoAsync(UserId, ct);
        if (info is null) return NotFound();
        if (!info.Value.MustChange) return LocalRedirect("~/");
        ViewData["Name"] = info.Value.Name;
        ViewData["NeedsPrivacy"] = info.Value.NeedsPrivacy;
        return View(new FirstLoginForm());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FirstLogin(FirstLoginForm form, CancellationToken ct)
    {
        var info = await _settings.FirstLoginInfoAsync(UserId, ct);
        if (info is null) return NotFound();
        if (!info.Value.MustChange) return LocalRedirect("~/");

        if (ModelState.IsValid)
        {
            var result = await _settings.FinishFirstLoginAsync(UserId, form, ct);
            if (result.Succeeded)
            {
                TempData["Flash"] = result.Message;
                TempData["FlashType"] = "success";
                return LocalRedirect("~/");
            }
            foreach (var e in result.Errors)
                ModelState.AddModelError(e.Field, e.Message);
        }
        ViewData["Name"] = info.Value.Name;
        ViewData["NeedsPrivacy"] = info.Value.NeedsPrivacy;
        return View(form);
    }

    // POST /Settings/Details
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Details([Bind(Prefix = nameof(SettingsViewModel.Details))] AccountDetailsForm form, CancellationToken ct)
    {
        // The service checks everything (the Admin's email is not posted, so it can't use [Required] here).
        var result = await _settings.UpdateDetailsAsync(UserId, form, ct);
        if (result.Succeeded)
        {
            TempData["Flash"] = result.Message;
            TempData["FlashType"] = "success";
            return RedirectToAction(nameof(Index));
        }

        ModelState.Clear();
        foreach (var e in result.Errors)
            ModelState.AddModelError(e.Field.Length == 0 ? "" : $"{nameof(SettingsViewModel.Details)}.{e.Field}", e.Message);
        return await Redisplay(details: form, ct: ct);
    }

    // POST /Settings/Password
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Password([Bind(Prefix = nameof(SettingsViewModel.Password))] ChangePasswordForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return await Redisplay(password: form, ct: ct);

        var result = await _settings.ChangePasswordAsync(UserId, form, ct);
        if (result.Succeeded)
        {
            TempData["Flash"] = result.Message;
            TempData["FlashType"] = "success";
            return RedirectToAction(nameof(Index));
        }

        foreach (var e in result.Errors)
            ModelState.AddModelError(e.Field.Length == 0 ? "" : $"{nameof(SettingsViewModel.Password)}.{e.Field}", e.Message);
        return await Redisplay(password: form, ct: ct);
    }

    private async Task<IActionResult> Redisplay(AccountDetailsForm? details = null, ChangePasswordForm? password = null, CancellationToken ct = default)
    {
        var model = await _settings.GetAsync(UserId, ct);
        if (model is null) return NotFound();
        if (details is not null)
        {
            details.CurrentPassword = null; // never send a password back to the page
            model.Details = details;
        }
        model.Password = new ChangePasswordForm(); // password boxes always start empty
        ViewData["Section"] = details is not null ? "details" : "password";
        return View(nameof(Index), model);
    }
}
