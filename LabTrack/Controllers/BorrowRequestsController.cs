using LabTrack.Helpers;
using LabTrack.Services;
using LabTrack.Services.Borrowing;
using LabTrack.ViewModels.Borrowing;
using LabTrack.ViewModels.Students;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>
/// Borrow requests. Admin: every laboratory. Organization: only its own laboratories.
/// Whoever handles a laboratory (its organization, or the Admin when it has none) approves or rejects requests
/// and records the pick-up and the return on the request's page.
/// </summary>
[Authorize(Roles = "Admin,Organization")]
public class BorrowRequestsController : Controller
{
    private readonly IBorrowRequestService _requests;
    private readonly TimeProvider _clock;
    private readonly IBorrowingWorkflow _workflow;

    public BorrowRequestsController(IBorrowRequestService requests, TimeProvider clock, IBorrowingWorkflow workflow)
    {
        _requests = requests;
        _clock = clock;
        _workflow = workflow;
    }

    private UserScope Scope => UserScope.From(User);

    // GET /BorrowRequests?status=Overdue&search=multimeter&laboratoryId=2&borrowerType=Student&date=2026-12-08&sort=Oldest&page=2
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] BorrowRequestQuery query, CancellationToken ct)
    {
        return View(await _requests.GetIndexAsync(query, Scope, ct));
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var request = await _requests.GetDetailsAsync(id, Scope, ct);
        return request is null ? NotFound() : View(request);
    }

    // GET /BorrowRequests/Slip/12   (the lab's printable copy, with signature lines; never shows the pick-up code)
    [HttpGet]
    public async Task<IActionResult> Slip(int id, CancellationToken ct)
    {
        var request = await _requests.GetDetailsAsync(id, Scope, ct);
        if (request is null) return NotFound();
        if (!BorrowSlipRules.CanPrint(request.SavedStatus))
        {
            TempData["Flash"] = "A slip is available once the request is approved.";
            TempData["FlashType"] = "warning";
            return RedirectToAction(nameof(Details), new { id });
        }
        request.PickUpCode = null;
        return View("BorrowSlip", new BorrowSlipViewModel
        {
            Request = request,
            ForBorrower = false,
            BackUrl = Url.Action(nameof(Details), new { id })!
        });
    }

    [HttpGet]
    public async Task<IActionResult> Export([FromQuery] BorrowRequestQuery query, CancellationToken ct)
    {
        var bytes = await _requests.ExportCsvAsync(query, Scope, ct);
        var date = LocalTime.Now(_clock).ToString("yyyy-MM-dd");
        return File(bytes, "text/csv", $"labtrack-borrow-requests-{date}.csv");
    }

    // GET /BorrowRequests/Today?lab=3   the day's work for the labs this user handles
    [HttpGet]
    public async Task<IActionResult> Today(int? lab, CancellationToken ct) =>
        View(await _workflow.GetTodayAsync(Scope, lab, ct));

    // GET /BorrowRequests/Live?lab=3   {"stamp":"..."}: Today refreshes itself when this changes
    [HttpGet]
    public async Task<IActionResult> Live(int? lab, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Json(new { stamp = await _workflow.LabStampAsync(Scope, lab, ct) });
    }

    // ------------------------------------------------------------ laboratory actions (POST, from the request's page or Today)
    // returnUrl: where to go afterwards (Today); otherwise the request's page.

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, string? returnUrl, CancellationToken ct) =>
        Done(id, await _workflow.ApproveAsync(id, Scope, ct), returnUrl);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? note, string? returnUrl, CancellationToken ct) =>
        Done(id, await _workflow.RejectAsync(id, note, Scope, ct), returnUrl);

    // Approved, not picked up yet (e.g. the item broke): the student sees the reason
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelApproval(int id, string? reason, string? returnUrl, CancellationToken ct) =>
        Done(id, await _workflow.CancelApprovalAsync(id, reason, Scope, ct), returnUrl);

    // The student's pick-up code must match
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PickUp(int id, string? code, string? returnUrl, CancellationToken ct) =>
        Done(id, await _workflow.PickUpAsync(id, code, Scope, ct), returnUrl);

    // "All back": everything still out came back fine
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Return(int id, string? returnUrl, CancellationToken ct) =>
        Done(id, await _workflow.ReturnAsync(id, Scope, ct), returnUrl);

    // Part of the items, or some came back damaged / missing
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordReturn(int id, ReturnForm form, CancellationToken ct) =>
        Done(id, await _workflow.RecordReturnAsync(id, form, Scope, ct), null);

    private IActionResult Done(int id, WorkflowResult result, string? returnUrl)
    {
        if (result.NotFound) return NotFound();
        TempData["Flash"] = result.Message;
        TempData["FlashType"] = result.Ok ? "success" : "warning";
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return LocalRedirect(returnUrl);
        return RedirectToAction(nameof(Details), new { id });
    }
}
