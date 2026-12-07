using LabTrack.Services;
using LabTrack.Services.Borrowing;
using LabTrack.Services.Students;
using LabTrack.ViewModels.Students;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>
/// The Student portal: the student's dashboard, their requests and each request's details.
/// A student only ever sees their own requests. Requesting equipment comes with the laboratory pages.
/// </summary>
[Authorize(Roles = "Student")]
public class StudentController : Controller
{
    private readonly IStudentPortalService _portal;
    private readonly IBorrowRequestService _requests;

    public StudentController(IStudentPortalService portal, IBorrowRequestService requests)
    {
        _portal = portal;
        _requests = requests;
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
}
