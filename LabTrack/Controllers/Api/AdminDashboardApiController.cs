using LabTrack.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LabTrack.Controllers.Api;

/// <summary>
/// RESTful JSON endpoint used by the dashboard chart (fetch) when the year changes.
/// Covers the "Web API consumed by the front-end" requirement.
/// Also testable in Swagger or Postman.
/// </summary>
[ApiController]
[Route("api/admin/dashboard")]
[Authorize(Roles = "Admin")]
public class AdminDashboardApiController : ControllerBase
{
    private readonly IAdminDashboardService _dashboard;

    public AdminDashboardApiController(IAdminDashboardService dashboard)
    {
        _dashboard = dashboard;
    }

    // GET /api/admin/dashboard/borrow-trend?year=2026
    // -> { "year": 2026, "counts": [0,0,...], "total": 0, "peakMonth": null, "peakCount": 0 }
    [HttpGet("borrow-trend")]
    public async Task<IActionResult> GetBorrowTrend([FromQuery] int year, CancellationToken ct)
    {
        if (year < 2000 || year > 2100)
        {
            return BadRequest(new { message = "Year must be between 2000 and 2100." });
        }

        var trend = await _dashboard.GetBorrowTrendAsync(year, ct);

        return Ok(new
        {
            year = trend.Year,
            counts = trend.Counts,
            total = trend.Total,
            peakMonth = trend.PeakMonth,
            peakCount = trend.PeakCount
        });
    }
}
