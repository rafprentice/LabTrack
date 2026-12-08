using LabTrack.Services;
using LabTrack.Services.Borrowing;
using LabTrack.Services.Students;
using LabTrack.ViewModels.Students;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>
/// The Student portal: the dashboard, Request Equipment (pick a laboratory, items and quantities, review, send),
/// My Requests and each request's details (with Cancel until pick-up). A student only ever sees their own requests.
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
        return model is null ? NotFound() : View(model);
    }

    // GET /Student/Requests?tab=Returned&search=multimeter&page=2
    [HttpGet]
    public async Task<IActionResult> Requests([FromQuery] StudentRequestsQuery query, CancellationToken ct)
    {
        return View(await _portal.GetRequestsAsync(UserId, query, ct));
    }

    // GET /Student/Requests/12
    [HttpGet("Student/Requests/{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var model = await _requests.GetDetailsForBorrowerAsync(id, UserId, ct);
        return model is null ? NotFound() : View(model);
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

    // ------------------------------------------------------------ Request Equipment

    // GET /Student/Request?lab=2
    [HttpGet("Student/Request")]
    public async Task<IActionResult> Catalog(int? lab, CancellationToken ct)
    {
        return View("Request", await _workflow.GetCatalogAsync(UserId, lab, null, ct));
    }

    // POST /Student/Request/Review   ("Review request")
    [HttpPost("Student/Request/Review")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(RequestForm form, CancellationToken ct)
    {
        ModelState.Clear(); // the workflow checks everything
        var (review, catalog, errors) = await _workflow.ReviewAsync(UserId, form, ct);
        if (review is not null) return View("Review", review);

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
        foreach (var e in result.Errors ?? [new(string.Empty, result.Message)]) ModelState.AddModelError(e.Field, e.Message);
        return View("Request", catalog);
    }

    private void Flash(WorkflowResult result)
    {
        TempData["Flash"] = result.Message;
        TempData["FlashType"] = result.Ok ? "success" : "warning";
    }
}
