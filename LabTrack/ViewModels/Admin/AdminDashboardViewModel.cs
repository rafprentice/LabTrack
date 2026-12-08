using LabTrack.Helpers;

namespace LabTrack.ViewModels.Admin;

/// <summary>
/// Everything the Admin Dashboard view needs.
/// Every number starts at 0 and every list starts empty, so the page
/// renders cleanly on an empty database and fills in automatically
/// once records exist. No sample data lives here.
/// </summary>
public class AdminDashboardViewModel
{
    // ---------- Logged-in user (top-right profile block) ----------
    public string UserDisplayName { get; set; } = string.Empty;
    public string UserRoleLabel { get; set; } = "Administrator";
    public string? UserAvatarUrl { get; set; }
    public int UnreadNotifications { get; set; }

    public string UserInitials => DisplayFormat.Initials(UserDisplayName);
    public string UserFirstName => DisplayFormat.FirstName(UserDisplayName);

    /// <summary>Philippine time when the page was built (greeting, "5m ago" labels).</summary>
    public DateTime Now { get; set; } = DateTime.Now;

    // ---------- KPI cards ----------
    /// <summary>Card 1 (blue): all equipment across all labs.</summary>
    public int TotalEquipment { get; set; }

    /// <summary>Card 1 pill: % change in equipment count vs. last month.</summary>
    public decimal EquipmentGrowthPercent { get; set; }

    /// <summary>Card 2: items currently out with borrowers.</summary>
    public int CurrentlyBorrowed { get; set; }

    /// <summary>Card 2 pill: borrowed requests still out that are due back tonight (9:00 PM).</summary>
    public int DueToday { get; set; }

    /// <summary>Card 3 (rose): borrow requests waiting for a lab's approval.</summary>
    public int PendingRequests { get; set; }

    /// <summary>Card 4: items past their due date and not yet returned.</summary>
    public int OverdueReturns { get; set; }

    /// <summary>Card 4 pill: requests returned today.</summary>
    public int ReturnedToday { get; set; }

    /// <summary>Daily return deadline shown on the cards, e.g. "9:00 PM".</summary>
    public string ReturnTimeLabel { get; set; } = "9:00 PM";

    // ---------- "Borrow Requests" monthly chart ----------
    public MonthlyTrend BorrowTrend { get; set; } = MonthlyTrend.Empty(DateTime.Today.Year);

    /// <summary>Years shown in the "Year:" dropdown (newest first).</summary>
    public IReadOnlyList<int> AvailableYears { get; set; } = [];

    // ---------- Recent Activity timeline ----------
    public IReadOnlyList<ActivityItemViewModel> RecentActivity { get; set; } = [];

    // ---------- Tables ----------
    public AccountTypeFilter BorrowFilter { get; set; } = AccountTypeFilter.All;
    public PagedResult<BorrowRequestRowViewModel> BorrowRequests { get; set; } = PagedResult<BorrowRequestRowViewModel>.Empty();

    public AccountTypeFilter RegistrationFilter { get; set; } = AccountTypeFilter.All;
    public PagedResult<RegistrationRowViewModel> Registrations { get; set; } = PagedResult<RegistrationRowViewModel>.Empty();
}

/// <summary>Segmented filter used by both tables: All / Students / Organizations.</summary>
public enum AccountTypeFilter
{
    All,
    Students,
    Organizations
}

public enum AccountType
{
    Student,
    Organization
}

/// <summary>Status of a user account, shown in "Recent Registrations".</summary>
public enum AccountStatus
{
    Pending,
    Active,
    Inactive
}

/// <summary>
/// Status of a borrow request, shown in "Recent Borrow Requests".
/// Map your entity's status to one of these in the service.
/// </summary>
public enum BorrowStatus
{
    Pending,   // waiting for the lab (organization) to approve
    Approved,  // approved, not yet picked up
    Borrowed,  // items released to the borrower
    Returned,  // all items returned
    Overdue,   // past due date, not yet returned
    Rejected,
    Cancelled,
    Expired    // Reports only: approved, not picked up by the return time (saved as Cancelled)
}
