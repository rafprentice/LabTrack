using LabTrack.Data;
using LabTrack.Services;
using LabTrack.Services.Notifications;
using LabTrack.ViewModels.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>
/// The bell in the top bar and the Notifications page (Admin, organizations and students).
/// Everyone sees only their own notifications. Opening one marks it as read and goes to the page it is about.
/// </summary>
[Authorize(Roles = "Admin,Organization,Student")]
public class NotificationsController : Controller
{
    private readonly INotificationCenter _center;

    public NotificationsController(INotificationCenter center)
    {
        _center = center;
    }

    private string UserId => UserScope.From(User).UserId;
    private bool IsStudent => User.IsInRole(DbSeeder.StudentRole);

    /// <summary>Called by the bell's JavaScript (fetch); a normal form post is redirected instead.</summary>
    private bool FromScript => Request.Headers["X-Requested-With"] == "fetch";

    // GET /Notifications?filter=Unread&page=2
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] NotificationsQuery query, CancellationToken ct)
    {
        return View(await _center.GetPageAsync(UserId, query, IsStudent, ct));
    }

    // GET /Notifications/Bell   (refreshes the open dropdown)
    [HttpGet]
    public async Task<IActionResult> Bell(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return PartialView("~/Views/Shared/Components/NotificationBell/_BellBody.cshtml", await _center.GetBellAsync(UserId, IsStudent, ct: ct));
    }

    // POST /Notifications/Open/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Open(int id, CancellationToken ct)
    {
        var (found, link) = await _center.OpenAsync(UserId, id, IsStudent, ct);
        if (!found) return NotFound();

        // Only pages of this app (never another site)
        return link is not null && Url.IsLocalUrl(link)
            ? LocalRedirect(link)
            : RedirectToAction(nameof(Index));
    }

    // POST /Notifications/MarkAllRead
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead(string? returnUrl, CancellationToken ct)
    {
        var count = await _center.MarkAllReadAsync(UserId, ct);
        if (FromScript) return NoContent();

        TempData["Flash"] = count == 0 ? "You have no unread notifications." : $"Marked {count} {(count == 1 ? "notification" : "notifications")} as read.";
        TempData["FlashType"] = "success";
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(Index));
    }
}
