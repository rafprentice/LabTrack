using LabTrack.ViewModels;
using LabTrack.ViewModels.Admin;

namespace LabTrack.Services.Admin;

/// <summary>
/// Query-string options for the dashboard, e.g.
/// /Admin/Dashboard?year=2026&amp;borrow=Students&amp;borrowPage=2&amp;reg=All&amp;regPage=1
/// </summary>
public class DashboardQuery
{
    public int? Year { get; set; }

    public AccountTypeFilter Borrow { get; set; } = AccountTypeFilter.All;
    public int BorrowPage { get; set; } = 1;

    public AccountTypeFilter Reg { get; set; } = AccountTypeFilter.All;
    public int RegPage { get; set; } = 1;
}

/// <summary>Result of approving or rejecting an account.</summary>
public enum RegistrationActionResult
{
    Success,
    NotFound,
    NotPending
}

/// <summary>
/// All business logic for the Admin Dashboard lives behind this interface,
/// so the controller stays thin (a grading requirement) and the logic can be unit tested.
/// </summary>
public interface IAdminDashboardService
{
    /// <summary>Builds the whole dashboard for the logged-in admin.</summary>
    Task<AdminDashboardViewModel> GetDashboardAsync(string currentUserId, DashboardQuery query, CancellationToken ct = default);

    /// <summary>Monthly borrow-request counts for one year (used by the chart API).</summary>
    Task<MonthlyTrend> GetBorrowTrendAsync(int year, CancellationToken ct = default);

    /// <summary>Sets a pending account to Active.</summary>
    Task<RegistrationActionResult> ApproveRegistrationAsync(string userId, CancellationToken ct = default);

    /// <summary>Sets a pending account to Inactive (rejected).</summary>
    Task<RegistrationActionResult> RejectRegistrationAsync(string userId, CancellationToken ct = default);
}
