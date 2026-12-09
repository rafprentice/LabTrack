using LabTrack.Services;
using LabTrack.Services.Accounts;
using LabTrack.Services.Email;
using Microsoft.Extensions.Options;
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

    // POST /Settings/TestEmail   (Admin, to=...) sends a test email right away and says what happened
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> TestEmail(string? to, [FromServices] IMailTransport transport, [FromServices] IOptionsMonitor<EmailOptions> email,
        [FromServices] IOptions<PrivacyOptions> privacy, [FromServices] EmailStatus status, [FromServices] TimeProvider clock, CancellationToken ct)
    {
        var me = await _settings.GetAsync(UserId, ct);
        if (me is null) return NotFound();
        var o = email.CurrentValue;
        string message;
        var ok = false;
        if (!o.Enabled) message = "Email is off. Turn it on with scripts\\setup-email.ps1 (see docs/SHOULD-FEATURES.md), then restart the app.";
        else if (EmailRules.ConfigProblem(o) is string problem) message = problem;
        else if (!EmailRules.CanDeliver(to)) message = "Type an email address that can receive mail, e.g. your Gmail address.";
        else
        {
            var name = me.Details.Name;
            var address = to!.Trim();
            var (subject, html, text) = EmailTemplate.Build(new EmailContent(name, "Test email",
                "LabTrack can send emails. Students and organizations will get their approvals, reminders and overdue notices here too.",
                EmailRules.Link(o.SiteUrl, "/Settings"), "Open LabTrack", privacy.Value.SchoolName));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(40));
            try
            {
                await transport.SendAsync(new EmailMessage(address, name, subject, html, text), timeout.Token);
                status.Success(clock.GetUtcNow().UtcDateTime);
                message = $"Test email sent to {address}. Check the inbox (and Spam) in a minute.";
                ok = true;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                message = $"Couldn't send the test email. {EmailRules.Explain(ex)}";
                status.Failure(clock.GetUtcNow().UtcDateTime, EmailRules.Explain(ex));
            }
        }
        TempData["Flash"] = message;
        TempData["FlashType"] = ok ? "success" : "warning";
        return RedirectToAction(nameof(Index), null, null, "email");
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
