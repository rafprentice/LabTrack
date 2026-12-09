using LabTrack.Helpers;
using LabTrack.Services;
using LabTrack.Services.Borrowing;
using LabTrack.Services.Students;
using LabTrack.ViewModels.Borrowing;
using LabTrack.ViewModels.Students;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>
/// The Student portal: the dashboard, Request Equipment (pick a laboratory, items and quantities, review, send),
/// My Requests and each request's details (Edit while pending, Cancel until pick-up, Request again when finished).
/// A student only ever sees their own requests.
/// </summary>
[Authorize(Roles = "Student")]
public class StudentController : Controller
{
    private readonly IStudentPortalService _portal;
    private readonly IBorrowRequestService _requests;
    private readonly IBorrowingWorkflow _workflow;

    public StudentController(IStudentPortalService portal, IBorrowRequestService requests, IBorrowingWorkflow workflow)
    {
        _portal = portal;
        _requests = requests;
        _workflow = workflow;
    }

    private string UserId => UserScope.From(User).UserId;

    // GET /Student
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var model = await _portal.GetDashboardAsync(UserId, ct);
        if (model is null) return NotFound();
        ViewData["LiveStamp"] = await _workflow.StudentStampAsync(UserId, ct);
        return View(model);
    }

    // GET /Student/Live   {"stamp":"..."}: the dashboard and request pages refresh themselves when this changes
    [HttpGet]
    public async Task<IActionResult> Live(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Json(new { stamp = await _workflow.StudentStampAsync(UserId, ct) });
    }

    // GET /Student/Requests?tab=Returned&search=multimeter&page=2
    [HttpGet]
    public async Task<IActionResult> Requests([FromQuery] StudentRequestsQuery query, CancellationToken ct)
    {
        ViewData["LiveStamp"] = await _workflow.StudentStampAsync(UserId, ct);
        return View(await _portal.GetRequestsAsync(UserId, query, ct));
    }

    // GET /Student/Requests/12
    [HttpGet("Student/Requests/{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var model = await _requests.GetDetailsForBorrowerAsync(id, UserId, ct);
        if (model is null) return NotFound();
        ViewData["LiveStamp"] = await _workflow.StudentStampAsync(UserId, ct);
        return View(model);
    }

    // POST /Student/Requests/12/Cancel
    [HttpPost("Student/Requests/{id:int}/Cancel")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, CancellationToken ct)
    {
        var result = await _workflow.CancelAsync(UserId, id, ct);
        if (result.NotFound) return NotFound();
        Flash(result);
        return RedirectToAction(nameof(Details), new { id });
    }

    // POST /Student/Requests/12/Problem   (equipmentId, message): something is wrong with a borrowed item
    [HttpPost("Student/Requests/{id:int}/Problem")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReportProblem(int id, int? equipmentId, string? message, CancellationToken ct)
    {
        var result = await _workflow.ReportProblemAsync(UserId, id, equipmentId, message, ct);
        if (result.NotFound) return NotFound();
        // Done, or it can't be reported any more (returned meanwhile, too many reports): the reason at the top
        if (result.Ok || result.Errors is not { Count: > 0 } || result.Errors.All(e => e.Field == string.Empty))
        {
            Flash(result);
            return RedirectToAction(nameof(Details), new { id });
        }
        // A field problem: keep what they typed and show the reason next to the form
        TempData["ProblemError"] = result.Message;
        TempData["ProblemDraft"] = message;
        TempData["ProblemItem"] = equipmentId?.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return RedirectToAction(nameof(Details), null, new { id }, "report-problem");
    }

    // GET /Student/Requests/12/Slip   (printable; "Save as PDF" in the print window makes the PDF)
    [HttpGet("Student/Requests/{id:int}/Slip")]
    public async Task<IActionResult> Slip(int id, CancellationToken ct)
    {
        var request = await _requests.GetDetailsForBorrowerAsync(id, UserId, ct);
        if (request is null) return NotFound();
        if (!BorrowSlipRules.CanPrint(request.SavedStatus)) return BackToRequest(id, "A slip is available once the lab approves the request.");

        var nowUtc = LocalTime.ToUtc(request.NowLocal);
        var canPickUp = BorrowWorkflowRules.CanPickUp(request.SavedStatus, request.BorrowDate, DateOnly.FromDateTime(request.NowLocal), request.DueAtUtc, nowUtc);
        Response.Headers.CacheControl = "no-store";
        return View("BorrowSlip", new BorrowSlipViewModel
        {
            Request = request,
            ForBorrower = true,
            ShowCode = BorrowSlipRules.ShowCode(true, request.PickUpCode, canPickUp),
            BackUrl = Url.Action(nameof(Details), new { id })!
        });
    }

    // ------------------------------------------------------------ Request Equipment

    // GET /Student/Request?lab=2      GET /Student/Request?again=12  (Request again: same lab, items and purpose as BR-00012)
    [HttpGet("Student/Request")]
    public async Task<IActionResult> Catalog(int? lab, int? again, CancellationToken ct)
    {
        if (again is int sourceId)
        {
            var copy = await _workflow.RequestAgainAsync(UserId, sourceId, ct);
            return copy is null ? NotFound() : View("Request", copy);
        }
        return View("Request", await _workflow.GetCatalogAsync(UserId, lab, null, ct));
    }

    // GET /Student/Requests/12/Edit   (a pending request: items, quantities and purpose; same laboratory)
    [HttpGet("Student/Requests/{id:int}/Edit")]
    public async Task<IActionResult> EditRequest(int id, CancellationToken ct)
    {
        var model = await _workflow.GetEditAsync(UserId, id, ct);
        if (model is null) return NotFound();
        if (model.EditProblem is not null) return BackToRequest(id, model.EditProblem);
        return View("Request", model);
    }

    // POST /Student/Request/Review   ("Review request")
    [HttpPost("Student/Request/Review")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(RequestForm form, CancellationToken ct)
    {
        ModelState.Clear(); // the workflow checks everything
        var (review, catalog, errors) = await _workflow.ReviewAsync(UserId, form, ct);
        if (review is not null) return View("Review", review);
        if (catalog.EditProblem is not null && form.EditingId is int editId) return BackToRequest(editId, catalog.EditProblem);

        foreach (var e in errors) ModelState.AddModelError(e.Field, e.Message);
        return View("Request", catalog);
    }

    // POST /Student/Request/Edit   ("Back to edit" on the review page: keeps what was picked)
    [HttpPost("Student/Request/Edit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(RequestForm form, CancellationToken ct)
    {
        ModelState.Clear();
        return View("Request", await _workflow.GetCatalogAsync(UserId, form.LabId, form, ct));
    }

    // POST /Student/Request/Submit   ("Send request")
    [HttpPost("Student/Request/Submit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(RequestForm form, CancellationToken ct)
    {
        ModelState.Clear();
        var result = await _workflow.SubmitAsync(UserId, form, ct);
        if (result.Ok)
        {
            Flash(result);
            return RedirectToAction(nameof(Details), new { id = result.Id });
        }

        // Something changed since the review (stock, time, an overdue item): show the catalog with the reason.
        var catalog = await _workflow.GetCatalogAsync(UserId, form.LabId, form, ct);
        if (catalog.EditProblem is not null && form.EditingId is int editId) return BackToRequest(editId, catalog.EditProblem);
        foreach (var e in result.Errors ?? [new(string.Empty, result.Message)]) ModelState.AddModelError(e.Field, e.Message);
        return View("Request", catalog);
    }

    /// <summary>The request can't be changed (the lab already handled it, or it's too late): back to its page with the reason.</summary>
    private IActionResult BackToRequest(int id, string message)
    {
        TempData["Flash"] = message;
        TempData["FlashType"] = "warning";
        return RedirectToAction(nameof(Details), new { id });
    }

    private void Flash(WorkflowResult result)
    {
        TempData["Flash"] = result.Message;
        TempData["FlashType"] = result.Ok ? "success" : "warning";
    }
}
