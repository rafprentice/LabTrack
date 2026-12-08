using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Accounts;
using LabTrack.Services.Borrowing;
using LabTrack.Services.Notifications;
using LabTrack.Services.Reports;
using LabTrack.ViewModels;
using LabTrack.ViewModels.Admin;
using LabTrack.ViewModels.Students;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LabTrack.Services.Students;

/// <summary>The Student portal: the logged-in student's own borrowing only.</summary>
public interface IStudentPortalService
{
    Task<StudentDashboardViewModel?> GetDashboardAsync(string userId, CancellationToken ct = default);
    Task<StudentRequestsViewModel> GetRequestsAsync(string userId, StudentRequestsQuery query, CancellationToken ct = default);
}

public class StudentPortalService : IStudentPortalService
{
    public const int PageSize = 10;
    public const int RecentShown = 6;

    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;
    private readonly BorrowingOptions _options;
    private readonly INotificationCenter _notifications;
    private readonly IBorrowingWorkflow _workflow;

    public StudentPortalService(ApplicationDbContext db, TimeProvider clock, IOptions<BorrowingOptions> options, INotificationCenter notifications,
                                IBorrowingWorkflow workflow)
    {
        _db = db;
        _clock = clock;
        _options = options.Value;
        _notifications = notifications;
        _workflow = workflow;
    }

    private sealed record Fact(
        int Id, string Lab, string? LabLocation, BorrowRequestStatus Status, DateOnly BorrowDate, DateTime DueAtUtc,
        DateTime RequestedAt, DateTime? ReleasedAt, DateTime? ReturnedAt, string Purpose, string? DecisionNote,
        IReadOnlyList<(string Name, int Quantity)> Items)
    {
        public int Units => Items.Sum(i => i.Quantity);
    }

    /// <summary>Every request of this student, newest first (a student has a few dozen at most).</summary>
    private async Task<List<Fact>> FactsAsync(string userId, CancellationToken ct)
    {
        var raw = await _db.BorrowRequests
            .Where(r => r.BorrowerId == userId)
            .OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id)
            .Select(r => new
            {
                r.Id, Lab = r.Laboratory!.Name, r.Laboratory.Location, r.Status, r.BorrowDate, r.DueAtUtc, r.RequestedAt,
                r.ReleasedAt, r.ReturnedAt, r.Purpose, r.DecisionNote,
                Items = r.Items.OrderBy(i => i.Id)
                    .Select(i => new { i.Equipment!.Name, i.Quantity, i.ReturnedQuantity, i.DamagedQuantity, i.MissingQuantity }).ToList()
            })
            .ToListAsync(ct);

        // Out now: only what the student still has (part of a request may already be back)
        return raw.Select(r => new Fact(r.Id, r.Lab, r.Location, r.Status, r.BorrowDate, r.DueAtUtc, r.RequestedAt, r.ReleasedAt,
                r.ReturnedAt, r.Purpose, r.DecisionNote,
                r.Status == BorrowRequestStatus.Borrowed
                    ? r.Items.Select(i => (i.Name, Quantity: ReturnCheckRules.Outstanding(i.Quantity, i.ReturnedQuantity, i.DamagedQuantity, i.MissingQuantity)))
                             .Where(i => i.Quantity > 0).ToList()
                    : r.Items.Select(i => (i.Name, i.Quantity)).ToList()))
            .ToList();
    }

    private StudentRequestRow Row(Fact f, DateOnly today, DateTime nowUtc)
    {
        var (text, tone) = StudentRules.Result(f.Status, f.BorrowDate, f.DueAtUtc, f.ReturnedAt, f.DecisionNote, today, nowUtc,
            BorrowRules.FormatTime(_options.ReturnTimeOfDay));
        return new StudentRequestRow(f.Id, f.Lab, ReturnRules.DescribeItems(f.Items), f.Units, f.BorrowDate, LocalTime.FromUtc(f.RequestedAt),
            BorrowRules.DisplayStatus(f.Status, f.DueAtUtc, nowUtc), text, tone, f.Purpose);
    }

    public async Task<StudentDashboardViewModel?> GetDashboardAsync(string userId, CancellationToken ct = default)
    {
        var user = await _db.Users.Where(u => u.Id == userId)
            .Select(u => new { u.DisplayName, u.Email, u.FirstName, u.StudentId, u.Course, u.YearLevel })
            .FirstOrDefaultAsync(ct);
        if (user is null) return null;

        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var nowLocal = LocalTime.FromUtc(nowUtc);
        var today = DateOnly.FromDateTime(nowLocal);
        var facts = await FactsAsync(userId, ct);

        var ay = AcademicCalendar.AcademicYearOf(today);
        var term = AcademicCalendar.TermOf(today);
        var (termFrom, termTo) = AcademicCalendar.Range(ay, term);
        var inTerm = facts.Where(f => f.BorrowDate >= termFrom && f.BorrowDate < termTo).ToList();

        var returned = facts.Where(f => f.Status == BorrowRequestStatus.Returned).ToList();
        var onTime = returned.Count(f => !ReturnRules.IsLateReturn(f.ReturnedAt, f.DueAtUtc));
        var name = string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email ?? "Student" : user.DisplayName;
        var returnTime = _options.ReturnTimeOfDay;

        return new StudentDashboardViewModel
        {
            FirstName = !string.IsNullOrWhiteSpace(user.FirstName) ? user.FirstName : name.Split(' ')[0],
            Name = name,
            StudentId = user.StudentId,
            Course = user.Course,
            YearLevel = AccountRules.YearLevelLabel(user.YearLevel),
            NowLocal = nowLocal,
            NowUtc = nowUtc,
            ReturnTimeLabel = BorrowRules.FormatTime(returnTime),
            ReminderTimeLabel = BorrowRules.FormatTime(returnTime.AddMinutes(-_options.ReminderMinutesBefore)),
            OutNow = facts
                .Where(f => f.Status == BorrowRequestStatus.Borrowed)
                .OrderBy(f => f.DueAtUtc).ThenBy(f => f.Id)
                .Select(f => new StudentLoan(f.Id, f.Lab, f.LabLocation, f.Items, f.Units,
                    f.ReleasedAt is DateTime r ? LocalTime.FromUtc(r) : null, f.DueAtUtc, nowUtc > f.DueAtUtc))
                .ToList(),
            Pending = facts.Count(f => f.Status == BorrowRequestStatus.Pending),
            PickUps = await _workflow.ReadyToPickUpAsync(userId, ct),
            RequestBlockedReason = facts.Any(f => BorrowRules.IsOverdue(f.Status, f.DueAtUtc, nowUtc))
                ? "Return your overdue items first"
                : !BorrowWorkflowRules.IsOpen(nowLocal, returnTime) ? "Requests reopen tomorrow" : null,
            TermLabel = AcademicCalendar.Label(ay, term).Split(" (")[0],
            TermRequests = inTerm.Count,
            TermUnits = inTerm.Where(f => f.Status is BorrowRequestStatus.Borrowed or BorrowRequestStatus.Returned).Sum(f => f.Units),
            Returned = returned.Count,
            ReturnedOnTime = onTime,
            OnTimePercent = ReturnRules.OnTimePercent(onTime, returned.Count),
            TotalRequests = facts.Count,
            Recent = facts.Take(RecentShown).Select(f => Row(f, today, nowUtc)).ToList(),
            Notifications = await _notifications.GetBellAsync(userId, forStudent: true, take: 4, ct: ct)
        };
    }

    public async Task<StudentRequestsViewModel> GetRequestsAsync(string userId, StudentRequestsQuery query, CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var nowLocal = LocalTime.FromUtc(nowUtc);
        var today = DateOnly.FromDateTime(nowLocal);
        if (!Enum.IsDefined(query.Tab)) query.Tab = StudentRequestTab.All;
        query.Search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();

        var facts = (await FactsAsync(userId, ct))
            .Where(f => StudentRules.Matches(query.Search, f.Id, f.Lab, f.Purpose, f.Items.Select(i => i.Name)))
            .ToList();

        var counts = Enum.GetValues<StudentRequestTab>().ToDictionary(t => t, t => facts.Count(f => StudentRules.InTab(t, f.Status)));
        var shown = facts.Where(f => StudentRules.InTab(query.Tab, f.Status)).ToList();
        var pages = Math.Max(1, (int)Math.Ceiling(shown.Count / (double)PageSize));
        query.Page = Math.Clamp(query.Page, 1, pages);

        return new StudentRequestsViewModel
        {
            Query = query,
            TabCounts = counts,
            Items = new PagedResult<StudentRequestRow>
            {
                Items = shown.Skip((query.Page - 1) * PageSize).Take(PageSize).Select(f => Row(f, today, nowUtc)).ToList(),
                Page = query.Page,
                PageSize = PageSize,
                TotalCount = shown.Count
            },
            ReturnTimeLabel = BorrowRules.FormatTime(_options.ReturnTimeOfDay),
            NowLocal = nowLocal
        };
    }
}

/// <summary>Student portal wording and filters (no database code, unit tested).</summary>
public static class StudentRules
{
    /// <summary>
    /// What a request means for the student right now (shown under its status badge), and its color:
    /// "Waiting for the lab to approve", "Pick it up today", "Return by 9:00 PM today", "2 h late: return it now",
    /// "On time", "Late by 15 min", the lab's note for a rejected request, "You cancelled it".
    /// </summary>
    public static (string Text, string Tone) Result(BorrowRequestStatus status, DateOnly borrowDate, DateTime dueAtUtc, DateTime? returnedAtUtc,
                                                    string? decisionNote, DateOnly today, DateTime nowUtc, string returnTimeLabel) => status switch
    {
        BorrowRequestStatus.Pending => ("Waiting for the lab to approve", "blue"),
        BorrowRequestStatus.Approved when borrowDate == today => ("Pick it up today", "blue"),
        BorrowRequestStatus.Approved when borrowDate < today => ("Not picked up", "slate"),
        BorrowRequestStatus.Approved => ("Waiting for the borrow date", "blue"),
        BorrowRequestStatus.Borrowed when nowUtc > dueAtUtc => ($"{BorrowTimeline.LateBy(nowUtc - dueAtUtc)} late: return it now", "rose"),
        BorrowRequestStatus.Borrowed => ($"Return by {returnTimeLabel}{(borrowDate == today ? " today" : "")}", "amber"),
        BorrowRequestStatus.Returned when ReturnRules.IsLateReturn(returnedAtUtc, dueAtUtc) =>
            ($"Late by {BorrowTimeline.LateBy(returnedAtUtc!.Value - dueAtUtc)}", "amber"),
        BorrowRequestStatus.Returned => ("On time", "emerald"),
        BorrowRequestStatus.Rejected => (string.IsNullOrWhiteSpace(decisionNote) ? "No reason given" : decisionNote.Trim(), "slate"),
        _ => BorrowWorkflowRules.WhoCancelled(decisionNote) switch
        {
            CancelledBy.Expired => (decisionNote!.Trim(), "slate"),                      // "Not picked up by 9:00 PM"
            CancelledBy.Laboratory => ($"Cancelled by the lab: {decisionNote!.Trim()}", "rose"),
            _ => ("You cancelled it", "slate")
        }
    };

    public static bool InTab(StudentRequestTab tab, BorrowRequestStatus status) => tab switch
    {
        StudentRequestTab.Active => status is BorrowRequestStatus.Pending or BorrowRequestStatus.Approved or BorrowRequestStatus.Borrowed,
        StudentRequestTab.Returned => status == BorrowRequestStatus.Returned,
        StudentRequestTab.Closed => status is BorrowRequestStatus.Rejected or BorrowRequestStatus.Cancelled,
        _ => true
    };

    /// <summary>Search by BR number ("BR-00012" or "12"), laboratory, equipment or purpose; empty matches everything.</summary>
    public static bool Matches(string? search, int id, string lab, string purpose, IEnumerable<string> items)
    {
        if (string.IsNullOrWhiteSpace(search)) return true;
        var s = search.Trim();
        bool Has(string? text) => text is not null && text.Contains(s, StringComparison.OrdinalIgnoreCase);
        return Has(BorrowRequest.FormatReference(id)) || s.TrimStart('0') == id.ToString() || Has(lab) || Has(purpose) || items.Any(Has);
    }

    /// <summary>Text color for a result's tone.</summary>
    public static string ToneText(string tone) => tone switch
    {
        "emerald" => "text-emerald-700",
        "amber" => "text-amber-700",
        "rose" => "text-rose-600",
        "blue" => "text-royal",
        _ => "text-slate-500"
    };
}
