using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.ViewModels;
using LabTrack.ViewModels.Admin;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Services.Admin;

/// <summary>
/// Admin Dashboard backed by the database.
///   Live now:   Total Equipment, equipment growth this month, Currently Borrowed.
///   Still zero: borrow requests, overdue, activity and registrations. Those modules
///               don't exist yet; each section below says where to plug them in.
/// </summary>
public class AdminDashboardService : IAdminDashboardService
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;

    public AdminDashboardService(ApplicationDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<AdminDashboardViewModel> GetDashboardAsync(string currentUserId, DashboardQuery query, CancellationToken ct = default)
    {
        var now = LocalTime.Now(_clock);
        var year = query.Year ?? now.Year;

        // ---------- Equipment (live) ----------
        var totalUnits = await _db.Equipment.SumAsync(e => e.TotalQuantity, ct);
        var availableUnits = await _db.Equipment.SumAsync(e => e.AvailableQuantity, ct);

        var monthStartUtc = LocalTime.ToUtc(new DateTime(now.Year, now.Month, 1));
        var unitsBeforeThisMonth = await _db.Equipment
            .Where(e => e.CreatedAt < monthStartUtc)
            .SumAsync(e => e.TotalQuantity, ct);

        return new AdminDashboardViewModel
        {
            Now = now,
            UserRoleLabel = "Administrator",

            TotalEquipment = totalUnits,
            EquipmentGrowthPercent = GrowthPercent(unitsBeforeThisMonth, totalUnits),
            CurrentlyBorrowed = Math.Max(0, totalUnits - availableUnits),

            // ---------- Borrowing module (not built yet) ----------
            DueToday = 0,
            PendingRequests = 0,
            OverdueReturns = 0,
            DueThisWeek = 0,
            BorrowTrend = MonthlyTrend.Empty(year),
            AvailableYears = [now.Year],
            BorrowFilter = query.Borrow,
            BorrowRequests = PagedResult<BorrowRequestRowViewModel>.Empty(),

            // ---------- Activity log and account approval (not built yet) ----------
            RecentActivity = [],
            RegistrationFilter = query.Reg,
            Registrations = PagedResult<RegistrationRowViewModel>.Empty()
        };
    }

    public Task<MonthlyTrend> GetBorrowTrendAsync(int year, CancellationToken ct = default) =>
        Task.FromResult(MonthlyTrend.Empty(year)); // borrowing module not built yet

    public Task<RegistrationActionResult> ApproveRegistrationAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult(RegistrationActionResult.NotFound); // account approval not built yet

    public Task<RegistrationActionResult> RejectRegistrationAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult(RegistrationActionResult.NotFound);

    /// <summary>
    /// Growth of total units this month: 40 units before, 50 now -> +25%.
    /// When there was nothing before the month, any new equipment counts as +100%.
    /// </summary>
    public static decimal GrowthPercent(int before, int now)
    {
        if (before <= 0) return now > 0 ? 100m : 0m;
        return (now - before) * 100m / before;
    }
}
