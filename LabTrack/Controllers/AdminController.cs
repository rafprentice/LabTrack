using System.Security.Claims;
using LabTrack.Helpers;
using LabTrack.Services.Admin;
using LabTrack.ViewModels.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>
/// Admin pages. Thin on purpose: it only reads the request, calls the service,
/// and returns a view, file, or redirect. All logic is in IAdminDashboardService.
/// </summary>
[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private readonly IAdminDashboardService _dashboard;
    private readonly TimeProvider _clock;

    public AdminController(IAdminDashboardService dashboard, TimeProvider clock)
    {
        _dashboard = dashboard;
        _clock = clock;
    }

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    // GET /Admin  and  /Admin/Dashboard?year=2026&borrow=Students&borrowPage=1&reg=All&regPage=1
    [HttpGet]
    public async Task<IActionResult> Dashboard([FromQuery] DashboardQuery query, CancellationToken ct)
    {
        var vm = await _dashboard.GetDashboardAsync(CurrentUserId, query, ct);
        return View(vm);
    }

    [HttpGet]
    public IActionResult Index() => RedirectToAction(nameof(Dashboard));

    // GET /Admin/ExportSummary  -> downloads labtrack-summary-2026-12-07.csv
    [HttpGet]
    public async Task<IActionResult> ExportSummary(int? year, CancellationToken ct)
    {
        var vm = await _dashboard.GetDashboardAsync(CurrentUserId, new DashboardQuery { Year = year }, ct);
        var now = LocalTime.Now(_clock);
        var bytes = DashboardCsvExporter.Build(vm, now);
        return File(bytes, "text/csv", $"labtrack-summary-{now:yyyy-MM-dd}.csv");
    }

    // POST /Admin/ApproveRegistration   (form includes the anti-forgery token)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveRegistration(string id, [FromForm] DashboardQuery query, CancellationToken ct)
    {
        var result = await _dashboard.ApproveRegistrationAsync(id, ct);
        TempData["DashboardMessage"] = result switch
        {
            RegistrationActionResult.Success => "Account approved.",
            RegistrationActionResult.NotPending => "That account is no longer pending.",
            _ => "Account not found."
        };
        return RedirectToDashboard(query);
    }

    // POST /Admin/RejectRegistration   (form includes the anti-forgery token)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectRegistration(string id, [FromForm] DashboardQuery query, CancellationToken ct)
    {
        var result = await _dashboard.RejectRegistrationAsync(id, ct);
        TempData["DashboardMessage"] = result switch
        {
            RegistrationActionResult.Success => "Account rejected.",
            RegistrationActionResult.NotPending => "That account is no longer pending.",
            _ => "Account not found."
        };
        return RedirectToDashboard(query);
    }

    /// <summary>Goes back to the dashboard with the same filters and pages the admin was on.</summary>
    private IActionResult RedirectToDashboard(DashboardQuery q) =>
        RedirectToAction(nameof(Dashboard), new
        {
            year = q.Year,
            borrow = q.Borrow == AccountTypeFilter.All ? null : q.Borrow.ToString(),
            borrowPage = q.BorrowPage > 1 ? q.BorrowPage : (int?)null,
            reg = q.Reg == AccountTypeFilter.All ? null : q.Reg.ToString(),
            regPage = q.RegPage > 1 ? q.RegPage : (int?)null
        });
}
