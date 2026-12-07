using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Accounts;
using LabTrack.Services.Borrowing;
using LabTrack.ViewModels;
using LabTrack.ViewModels.Admin;
using LabTrack.ViewModels.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LabTrack.Services.Admin;

/// <summary>
/// Admin Dashboard backed by the database.
///   Live: equipment cards, borrowing cards, monthly chart, recent activity, recent borrow requests,
///         and Recent Registrations (approve / reject organizations, from IUserAdminService).
/// </summary>
public class AdminDashboardService : IAdminDashboardService
{
    private const int TablePageSize = 5;

    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;
    private readonly BorrowingOptions _options;
    private readonly IUserAdminService _accounts;

    public AdminDashboardService(ApplicationDbContext db, TimeProvider clock, IOptions<BorrowingOptions> options, IUserAdminService accounts)
    {
        _db = db;
        _clock = clock;
        _options = options.Value;
        _accounts = accounts;
    }

    public async Task<AdminDashboardViewModel> GetDashboardAsync(string currentUserId, DashboardQuery query, CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var now = LocalTime.FromUtc(nowUtc);
        var todayStartUtc = LocalTime.ToUtc(now.Date);
        var tomorrowStartUtc = LocalTime.ToUtc(now.Date.AddDays(1));

        // ---------- Equipment ----------
        var totalUnits = await _db.Equipment.SumAsync(e => e.TotalQuantity, ct);
        var availableUnits = await _db.Equipment.SumAsync(e => e.AvailableQuantity, ct);
        var monthStartUtc = LocalTime.ToUtc(new DateTime(now.Year, now.Month, 1));
        var unitsBeforeThisMonth = await _db.Equipment
            .Where(e => e.CreatedAt < monthStartUtc)
            .SumAsync(e => e.TotalQuantity, ct);

        // ---------- Borrowing ----------
        var borrowed = _db.BorrowRequests.Where(r => r.Status == BorrowRequestStatus.Borrowed);
        var pending = await _db.BorrowRequests.CountAsync(r => r.Status == BorrowRequestStatus.Pending, ct);
        var overdue = await borrowed.CountAsync(r => r.DueAtUtc < nowUtc, ct);
        var dueTonight = await borrowed.CountAsync(r => r.DueAtUtc >= nowUtc && r.DueAtUtc < tomorrowStartUtc, ct);
        var returnedToday = await _db.BorrowRequests.CountAsync(
            r => r.Status == BorrowRequestStatus.Returned && r.ReturnedAt >= todayStartUtc, ct);

        var years = await AvailableYearsAsync(now.Year, ct);
        var year = query.Year is int y && years.Contains(y) ? y : now.Year;

        return new AdminDashboardViewModel
        {
            Now = now,
            UserRoleLabel = "Administrator",
            ReturnTimeLabel = BorrowRules.FormatTime(_options.ReturnTimeOfDay),

            TotalEquipment = totalUnits,
            EquipmentGrowthPercent = GrowthPercent(unitsBeforeThisMonth, totalUnits),
            CurrentlyBorrowed = Math.Max(0, totalUnits - availableUnits),
            DueToday = dueTonight,
            PendingRequests = pending,
            OverdueReturns = overdue,
            ReturnedToday = returnedToday,

            BorrowTrend = await GetBorrowTrendAsync(year, ct),
            AvailableYears = years,
            RecentActivity = await RecentActivityAsync(nowUtc, ct),

            BorrowFilter = query.Borrow,
            BorrowRequests = await RecentRequestsAsync(query.Borrow, query.BorrowPage, nowUtc, ct),

            RegistrationFilter = query.Reg,
            Registrations = await _accounts.RecentRegistrationsAsync(query.Reg, query.RegPage, ct)
        };
    }

    /// <summary>Requests made in each month of a year (Philippine time).</summary>
    public async Task<MonthlyTrend> GetBorrowTrendAsync(int year, CancellationToken ct = default)
    {
        var fromUtc = LocalTime.ToUtc(new DateTime(year, 1, 1));
        var toUtc = LocalTime.ToUtc(new DateTime(year + 1, 1, 1));
        var times = await _db.BorrowRequests
            .Where(r => r.RequestedAt >= fromUtc && r.RequestedAt < toUtc)
            .Select(r => r.RequestedAt)
            .ToListAsync(ct);

        return MonthlyTrend.FromMonthCounts(year,
            times.GroupBy(t => LocalTime.FromUtc(t).Month).Select(g => (g.Key, g.Count())));
    }

    private async Task<IReadOnlyList<int>> AvailableYearsAsync(int currentYear, CancellationToken ct)
    {
        var first = await _db.BorrowRequests.OrderBy(r => r.RequestedAt).Select(r => (DateTime?)r.RequestedAt).FirstOrDefaultAsync(ct);
        var firstYear = first is DateTime f ? Math.Min(LocalTime.FromUtc(f).Year, currentYear) : currentYear;
        return Enumerable.Range(firstYear, currentYear - firstYear + 1).Reverse().ToList();
    }

    private async Task<PagedResult<BorrowRequestRowViewModel>> RecentRequestsAsync(
        AccountTypeFilter filter, int page, DateTime nowUtc, CancellationToken ct)
    {
        var q = _db.BorrowRequests.AsQueryable();
        if (filter == AccountTypeFilter.Students) q = q.Where(r => r.BorrowerType == BorrowerType.Student);
        if (filter == AccountTypeFilter.Organizations) q = q.Where(r => r.BorrowerType == BorrowerType.Organization);

        var total = await q.CountAsync(ct);
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)TablePageSize));
        page = Math.Clamp(page, 1, pages);

        var rows = await q.OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * TablePageSize).Take(TablePageSize)
            .Select(r => new
            {
                r.Id,
                Borrower = (r.Borrower!.DisplayName != "" ? r.Borrower.DisplayName : r.Borrower.Email) ?? "",
                r.BorrowerType,
                Code = r.BorrowerType == BorrowerType.Student ? r.Borrower.StudentId : r.Borrower.CharterCode,
                FirstItem = r.Items.OrderBy(i => i.Id).Select(i => i.Equipment!.Name).FirstOrDefault(),
                ItemCount = r.Items.Count(),
                Laboratory = r.Laboratory!.Name,
                r.BorrowDate,
                r.DueAtUtc,
                r.Status
            })
            .ToListAsync(ct);

        return new PagedResult<BorrowRequestRowViewModel>
        {
            Items = rows.Select(r => new BorrowRequestRowViewModel
            {
                Id = r.Id,
                ReferenceNo = BorrowRequest.FormatReference(r.Id),
                BorrowerName = r.Borrower,
                BorrowerType = r.BorrowerType == BorrowerType.Student ? AccountType.Student : AccountType.Organization,
                BorrowerCode = r.Code ?? "—",
                FirstItemName = r.FirstItem ?? "—",
                ItemCount = r.ItemCount,
                LaboratoryName = r.Laboratory,
                BorrowDate = r.BorrowDate.ToDateTime(TimeOnly.MinValue),
                DueDate = LocalTime.FromUtc(r.DueAtUtc),
                Status = BorrowRules.DisplayStatus(r.Status, r.DueAtUtc, nowUtc)
            }).ToList(),
            Page = page,
            PageSize = TablePageSize,
            TotalCount = total
        };
    }

    /// <summary>The latest thing that happened to each recently changed request.</summary>
    private async Task<IReadOnlyList<ActivityItemViewModel>> RecentActivityAsync(DateTime nowUtc, CancellationToken ct)
    {
        var recent = await _db.BorrowRequests
            .OrderByDescending(r => r.UpdatedAt).ThenByDescending(r => r.Id)
            .Take(15)
            .Select(r => new
            {
                r.Id,
                Borrower = (r.Borrower!.DisplayName != "" ? r.Borrower.DisplayName : r.Borrower.Email) ?? "",
                Decider = r.DecidedBy == null ? null : (r.DecidedBy.DisplayName != "" ? r.DecidedBy.DisplayName : r.DecidedBy.Email),
                Laboratory = r.Laboratory!.Name,
                ItemCount = r.Items.Count(),
                r.Status,
                r.RequestedAt,
                r.DecidedAt,
                r.ReleasedAt,
                r.ReturnedAt,
                r.CancelledAt,
                r.DueAtUtc
            })
            .ToListAsync(ct);

        var items = new List<(DateTime AtUtc, ActivityItemViewModel Item)>();
        foreach (var r in recent)
        {
            var reference = BorrowRequest.FormatReference(r.Id);
            var units = $"{r.ItemCount} {(r.ItemCount == 1 ? "item" : "items")}";
            (DateTime at, string actor, string action, string target, string? trailing) e = r.Status switch
            {
                BorrowRequestStatus.Approved => (r.DecidedAt ?? r.RequestedAt, r.Decider ?? r.Laboratory, "approved", reference, null),
                BorrowRequestStatus.Rejected => (r.DecidedAt ?? r.RequestedAt, r.Decider ?? r.Laboratory, "rejected", reference, null),
                BorrowRequestStatus.Cancelled => (r.CancelledAt ?? r.RequestedAt, r.Borrower, "cancelled", reference, null),
                BorrowRequestStatus.Returned => (r.ReturnedAt ?? r.RequestedAt, r.Borrower, "returned", units, $"to {r.Laboratory}"),
                BorrowRequestStatus.Borrowed when nowUtc > r.DueAtUtc => (r.DueAtUtc, reference, "is", "overdue", $"({r.Borrower})"),
                BorrowRequestStatus.Borrowed => (r.ReleasedAt ?? r.RequestedAt, r.Borrower, "picked up", units, $"from {r.Laboratory}"),
                _ => (r.RequestedAt, r.Borrower, "requested", units, $"from {r.Laboratory}")
            };
            items.Add((e.at, new ActivityItemViewModel
            {
                ActorName = e.actor,
                ActionText = e.action,
                TargetText = e.target,
                TrailingText = e.trailing,
                OccurredAt = LocalTime.FromUtc(e.at)
            }));
        }

        return items.OrderByDescending(i => i.AtUtc).Take(5).Select(i => i.Item).ToList();
    }

    public async Task<RegistrationActionResult> ApproveRegistrationAsync(string userId, CancellationToken ct = default) =>
        ToRegistrationResult(await _accounts.ApproveAsync(userId, ct));

    public async Task<RegistrationActionResult> RejectRegistrationAsync(string userId, CancellationToken ct = default) =>
        ToRegistrationResult(await _accounts.RejectAsync(userId, reason: null, ct));

    private static RegistrationActionResult ToRegistrationResult(UserActionResult r) => r.Outcome switch
    {
        UserActionOutcome.Done => RegistrationActionResult.Success,
        UserActionOutcome.NotFound => RegistrationActionResult.NotFound,
        _ => RegistrationActionResult.NotPending
    };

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
