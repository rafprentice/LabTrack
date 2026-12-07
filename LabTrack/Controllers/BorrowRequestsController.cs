using LabTrack.Helpers;
using LabTrack.Services;
using LabTrack.Services.Borrowing;
using LabTrack.ViewModels.Borrowing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>
/// Borrow requests, read-only for now.
/// Admin: every laboratory (monitoring). Organization: only its own laboratories.
/// Approving, releasing and returning will be added on the laboratory (Organization) pages.
/// </summary>
[Authorize(Roles = "Admin,Organization")]
public class BorrowRequestsController : Controller
{
    private readonly IBorrowRequestService _requests;
    private readonly TimeProvider _clock;

    public BorrowRequestsController(IBorrowRequestService requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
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
}
