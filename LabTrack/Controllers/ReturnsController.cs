using LabTrack.Helpers;
using LabTrack.Services;
using LabTrack.Services.Borrowing;
using LabTrack.ViewModels.Returns;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>
/// Returns &amp; Overdue. Admin: every laboratory. Organization: only its own laboratories.
/// Both can send an overdue borrower an extra reminder (at most once an hour).
/// Recording a return happens on the laboratory (Organization) pages.
/// </summary>
[Authorize(Roles = "Admin,Organization")]
public class ReturnsController : Controller
{
    private readonly IReturnsService _returns;
    private readonly TimeProvider _clock;

    public ReturnsController(IReturnsService returns, TimeProvider clock)
    {
        _returns = returns;
        _clock = clock;
    }

    private UserScope Scope => UserScope.From(User);

    // GET /Returns?tab=Returned&search=multimeter&laboratoryId=2&borrowerType=Student&returnedOn=2026-12-08&timing=Late&page=2
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] ReturnsQuery query, CancellationToken ct)
    {
        return View(await _returns.GetBoardAsync(query, Scope, ct));
    }

    [HttpGet]
    public async Task<IActionResult> Export([FromQuery] ReturnsQuery query, CancellationToken ct)
    {
        var bytes = await _returns.ExportCsvAsync(query, Scope, ct);
        var date = LocalTime.Now(_clock).ToString("yyyy-MM-dd");
        var tab = query.Tab switch
        {
            ReturnsTab.DueTonight => "due-tonight",
            ReturnsTab.Returned => "returned",
            _ => "overdue"
        };
        return File(bytes, "text/csv", $"labtrack-returns-{tab}-{date}.csv");
    }

    // POST /Returns/SendReminder/12   (from the Overdue tab or the request's details page)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendReminder(int id, string? returnUrl, CancellationToken ct)
    {
        var result = await _returns.SendReminderAsync(id, Scope, ct);
        if (result.Outcome == FollowUpOutcome.NotFound)
            return NotFound();

        TempData["Flash"] = result.Message;
        TempData["FlashType"] = result.Outcome == FollowUpOutcome.Sent ? "success" : "warning";

        // Only go back to a page of this app (never to another site)
        return Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl!)
            : RedirectToAction(nameof(Index));
    }
}
