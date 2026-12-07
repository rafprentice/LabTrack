using LabTrack.Helpers;
using LabTrack.ViewModels;
using LabTrack.ViewModels.Admin;

namespace LabTrack.Services.Admin;

/// <summary>
/// TEMPORARY implementation: returns an empty dashboard (all zeros, empty lists)
/// so the page can run before it is connected to the database.
///
/// Replace it with the EF Core implementation (AdminDashboardService) once the
/// project's entities and DbContext are in place. Only the line in Program.cs
/// that registers the service needs to change.
/// </summary>
public class ZeroStateAdminDashboardService : IAdminDashboardService
{
    private readonly TimeProvider _clock;

    public ZeroStateAdminDashboardService(TimeProvider clock)
    {
        _clock = clock;
    }

    public Task<AdminDashboardViewModel> GetDashboardAsync(string currentUserId, DashboardQuery query, CancellationToken ct = default)
    {
        var now = LocalTime.Now(_clock);
        var thisYear = now.Year;
        var year = query.Year ?? thisYear;

        var vm = new AdminDashboardViewModel
        {
            UserDisplayName = string.Empty,
            Now = now,
            UserRoleLabel = "Administrator",
            BorrowTrend = MonthlyTrend.Empty(year),
            AvailableYears = [thisYear],
            BorrowFilter = query.Borrow,
            RegistrationFilter = query.Reg
        };

        return Task.FromResult(vm);
    }

    public Task<MonthlyTrend> GetBorrowTrendAsync(int year, CancellationToken ct = default) =>
        Task.FromResult(MonthlyTrend.Empty(year));

    public Task<RegistrationActionResult> ApproveRegistrationAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult(RegistrationActionResult.NotFound);

    public Task<RegistrationActionResult> RejectRegistrationAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult(RegistrationActionResult.NotFound);
}
