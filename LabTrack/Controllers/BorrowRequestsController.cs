using LabTrack.Helpers;
using LabTrack.Services;
using LabTrack.Services.Borrowing;
using LabTrack.ViewModels.Borrowing;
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

    [HttpGet]
    public async Task<IActionResult> Export([FromQuery] BorrowRequestQuery query, CancellationToken ct)
    {
        var bytes = await _requests.ExportCsvAsync(query, Scope, ct);
        var date = LocalTime.Now(_clock).ToString("yyyy-MM-dd");
        return File(bytes, "text/csv", $"labtrack-borrow-requests-{date}.csv");
    }

    // ------------------------------------------------------------ laboratory actions (POST, from the request's page)

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, CancellationToken ct) => Done(id, await _workflow.ApproveAsync(id, Scope, ct));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? note, CancellationToken ct) => Done(id, await _workflow.RejectAsync(id, note, Scope, ct));

    // Approved, not picked up yet (e.g. the item broke): the student sees the reason
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelApproval(int id, string? reason, CancellationToken ct) => Done(id, await _workflow.CancelApprovalAsync(id, reason, Scope, ct));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PickUp(int id, CancellationToken ct) => Done(id, await _workflow.PickUpAsync(id, Scope, ct));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Return(int id, CancellationToken ct) => Done(id, await _workflow.ReturnAsync(id, Scope, ct));

    private IActionResult Done(int id, WorkflowResult result)
    {
        if (result.NotFound) return NotFound();
        TempData["Flash"] = result.Message;
        TempData["FlashType"] = result.Ok ? "success" : "warning";
        return RedirectToAction(nameof(Details), new { id });
    }
}
