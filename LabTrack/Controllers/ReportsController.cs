using LabTrack.Models;
using LabTrack.Services;
using LabTrack.Services.Reports;
using LabTrack.ViewModels.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers;

/// <summary>
/// Reports &amp; Analytics. Admin: every laboratory. Organization: only its own laboratories.
/// Reports download as CSV (opens in Excel) or open as a print page ("Save as PDF" in the print window).
/// Every report generated is listed in Report History and can be downloaded again.
/// The Activity Log (/Reports/AuditLogs) lists everything that happened in a period.
/// </summary>
[Authorize(Roles = "Admin,Organization")]
public class ReportsController : Controller
{
    private readonly IReportService _reports;
    private readonly IActivityLogService _activity;

    public ReportsController(IReportService reports, IActivityLogService activity)
    {
        _reports = reports;
        _activity = activity;
    }

    private UserScope Scope => UserScope.From(User);

    // GET /Reports?ay=2026&term=First&page=2
    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] ReportsQuery query, CancellationToken ct)
    {
        return View(await _reports.GetPageAsync(query, Scope, ct));
    }

    // POST /Reports/Generate   (the CSV and PDF buttons)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate([FromForm] GenerateReportForm form, CancellationToken ct)
    {
        // A value that isn't on the page (e.g. Report=9) fails binding: never fall back to another report.
        var result = ModelState.IsValid
            ? await _reports.GenerateAsync(form, Scope, ct)
            : ReportResult.Invalid("Choose a report from the list.");
        if (result.Document is null)
        {
            TempData["Flash"] = result.Error;
            TempData["FlashType"] = "warning";
            return RedirectToAction(nameof(Index), new { ay = form.Ay, term = form.Term });
        }

        return form.Format == ReportFormat.Csv
            ? File(result.Document.ToCsv(), "text/csv", result.FileName("csv"))
            : RedirectToAction(nameof(Print), new { id = result.RunId, print = true });
    }

    // GET /Reports/Download/5   (Report History: the same CSV again; not added to the history again)
    [HttpGet]
    public async Task<IActionResult> Download(int id, CancellationToken ct)
    {
        var result = await _reports.OpenAsync(id, Scope, ct);
        if (result.Document is null) return NotFound();
        return File(result.Document.ToCsv(), "text/csv", result.FileName("csv"));
    }

    // GET /Reports/Print/5?print=true   (the print page; print=true opens the print window right away)
    [HttpGet]
    public async Task<IActionResult> Print(int id, bool print, CancellationToken ct)
    {
        var result = await _reports.OpenAsync(id, Scope, ct);
        if (result.Document is null) return NotFound();

        ViewData["AutoPrint"] = print;
        ViewData["FileName"] = result.FileName("pdf");
        ViewData["RunId"] = id;
        return View(result.Document);
    }

    // GET /Reports/AuditLogs?ay=2026&term=First&kind=Returns&q=BR-00012&page=2   ("View all audit logs" on the Dashboard)
    [HttpGet]
    public async Task<IActionResult> AuditLogs([FromQuery] ActivityLogQuery query, CancellationToken ct)
    {
        return View(await _activity.GetPageAsync(query, Scope, ct));
    }

    [HttpGet]
    public async Task<IActionResult> ExportAuditLogs([FromQuery] ActivityLogQuery query, CancellationToken ct)
    {
        var (content, fileName) = await _activity.ExportCsvAsync(query, Scope, ct);
        return File(content, "text/csv", fileName);
    }
}
