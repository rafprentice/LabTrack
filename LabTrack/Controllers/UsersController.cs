using System.Security.Claims;
using LabTrack.Helpers;
using LabTrack.Services.Accounts;
using LabTrack.ViewModels.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>
/// Users (Admin only). People sign up on the Register page; here the Admin approves or rejects
/// organizations, edits details, deactivates / reactivates accounts and resets passwords.
/// </summary>
[Authorize(Roles = "Admin")]
public class UsersController : Controller
{
    private readonly IUserAdminService _accounts;
    private readonly TimeProvider _clock;

    public UsersController(IUserAdminService accounts, TimeProvider clock)
    {
        _accounts = accounts;
        _clock = clock;
    }

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    // GET /Users?role=Organizations&status=Pending&search=physics&sort=Name&page=2
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] UsersQuery query, CancellationToken ct) =>
        View(await _accounts.GetIndexAsync(query, CurrentUserId, ct));

    [HttpGet]
    public async Task<IActionResult> Export([FromQuery] UsersQuery query, CancellationToken ct)
    {
        var bytes = await _accounts.ExportCsvAsync(query, ct);
        return File(bytes, "text/csv", $"labtrack-users-{LocalTime.Now(_clock):yyyy-MM-dd}.csv");
    }

    [HttpGet]
    public async Task<IActionResult> Details(string id, CancellationToken ct)
    {
        var vm = await _accounts.GetDetailsAsync(id, CurrentUserId, ct);
        return vm is null ? NotFound() : View(vm);
    }

    // ---------------------------------------------------------------- add organization

    // GET /Users/AddOrganization
    [HttpGet]
    public IActionResult AddOrganization() => View(new AddOrganizationForm());

    // POST: creates the account and shows its temporary password once (no redirect, so it isn't stored anywhere)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddOrganization(AddOrganizationForm form, CancellationToken ct)
    {
        var (added, errors) = await _accounts.AddOrganizationAsync(form, ct);
        if (added is null)
        {
            foreach (var e in errors)
                ModelState.AddModelError(e.Field, e.Message);
            return View(form);
        }
        Response.Headers.CacheControl = "no-store"; // the temporary password must not stay in the browser's cache
        return View("OrganizationAdded", added);
    }

    // ---------------------------------------------------------------- edit

    [HttpGet]
    public async Task<IActionResult> Edit(string id, CancellationToken ct)
    {
        var form = await _accounts.GetEditFormAsync(id, ct);
        return form is null ? NotFound() : View(form);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, UserEditForm form, CancellationToken ct)
    {
        var result = await _accounts.UpdateAsync(id, form, ct);
        if (result.Outcome == UserActionOutcome.NotFound) return NotFound();
        if (result.Outcome == UserActionOutcome.Done) return Done(result, id);

        foreach (var e in result.Errors ?? [])
            ModelState.AddModelError(e.Field, e.Message);
        if (result.Errors is null or { Count: 0 })
            ModelState.AddModelError(string.Empty, result.Message);

        // Fill in the read-only parts (name, email) again
        var saved = await _accounts.GetEditFormAsync(id, ct);
        if (saved is null) return NotFound();
        form.Id = saved.Id;
        form.Name = saved.Name;
        form.Email = saved.Email;
        form.Kind = saved.Kind;
        return View(form);
    }

    // ---------------------------------------------------------------- approve / reject

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(string id, string? returnUrl, CancellationToken ct) =>
        Done(await _accounts.ApproveAsync(id, ct), id, returnUrl);

    [HttpGet]
    public Task<IActionResult> Reject(string id, CancellationToken ct) => StatusChangePage(id, deactivate: false, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(string id, [Bind(Prefix = "Form")] StatusChangeForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid) return await StatusChangePage(id, deactivate: false, ct, form);
        return Done(await _accounts.RejectAsync(id, form.Reason, ct), id);
    }

    // ---------------------------------------------------------------- deactivate / reactivate

    [HttpGet]
    public Task<IActionResult> Deactivate(string id, CancellationToken ct) => StatusChangePage(id, deactivate: true, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Deactivate(string id, [Bind(Prefix = "Form")] StatusChangeForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid) return await StatusChangePage(id, deactivate: true, ct, form);
        return Done(await _accounts.DeactivateAsync(id, form.Reason, CurrentUserId, ct), id);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reactivate(string id, CancellationToken ct) =>
        Done(await _accounts.ReactivateAsync(id, ct), id);

    // ---------------------------------------------------------------- password

    [HttpGet]
    public async Task<IActionResult> ResetPassword(string id, CancellationToken ct)
    {
        var vm = await _accounts.GetResetPasswordAsync(id, ct);
        return vm is null ? NotFound() : View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(string id, [Bind(Prefix = "Form")] ResetPasswordForm form, CancellationToken ct)
    {
        var vm = await _accounts.GetResetPasswordAsync(id, ct);
        if (vm is null) return NotFound();
        vm.Form = form;
        if (!ModelState.IsValid) return View(vm);

        var result = await _accounts.ResetPasswordAsync(id, form.NewPassword, ct);
        if (result.Outcome == UserActionOutcome.Done) return Done(result, id);
        foreach (var e in result.Errors ?? [])
            ModelState.AddModelError($"Form.{e.Field}", e.Message);
        if (result.Errors is null or { Count: 0 })
            ModelState.AddModelError(string.Empty, result.Message);
        return View(vm);
    }

    // ---------------------------------------------------------------- helpers

    private async Task<IActionResult> StatusChangePage(string id, bool deactivate, CancellationToken ct, StatusChangeForm? form = null)
    {
        var vm = await _accounts.GetStatusChangeAsync(id, deactivate, ct);
        if (vm is null) return NotFound();
        if (form is not null) vm.Form = form;
        return View("StatusChange", vm);
    }

    /// <summary>Shows the result as a one-time message and goes back to the account (or a page of this app).</summary>
    private IActionResult Done(UserActionResult result, string id, string? returnUrl = null)
    {
        if (result.Outcome == UserActionOutcome.NotFound) return NotFound();
        TempData["Flash"] = result.Message;
        TempData["FlashType"] = result.Outcome == UserActionOutcome.Done ? "success" : "warning";
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(Details), new { id });
    }
}
