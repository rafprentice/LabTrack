using System.Globalization;
using System.Text;
using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Admin;
using LabTrack.Services.Borrowing;
using LabTrack.ViewModels;
using LabTrack.ViewModels.Reports;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Services.Reports;

/// <summary>
/// The Activity Log ("View all audit logs" on the Dashboard): everything that happened in a period, newest first.
/// It is built from the dates LabTrack already saves on each record (requested, approved, picked up, returned,
/// reminders sent, accounts signed up and changed, reports generated), so it needs no extra table.
/// Admin: everything. Organization: its own laboratories' requests and its own reports (no accounts).
/// </summary>
public interface IActivityLogService
{
    Task<ActivityLogViewModel> GetPageAsync(ActivityLogQuery query, UserScope scope, CancellationToken ct = default);
    Task<(byte[] Content, string FileName)> ExportCsvAsync(ActivityLogQuery query, UserScope scope, CancellationToken ct = default);
}

public class ActivityLogService : IActivityLogService
{
    public const int PageSize = 15;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;

    public ActivityLogService(ApplicationDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<ActivityLogViewModel> GetPageAsync(ActivityLogQuery query, UserScope scope, CancellationToken ct = default)
    {
        var (all, nowLocal, years) = await LoadAsync(query, scope, ct);
        var entries = OfKind(all, query.Kind);
        var total = entries.Count;
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        query.Page = Math.Clamp(query.Page, 1, pages);

        return new ActivityLogViewModel
        {
            Query = query,
            PeriodLabel = AcademicCalendar.Label(query.Ay!.Value, query.Term),
            AvailableYears = years,
            IsAdmin = scope.IsAdmin,
            NowLocal = nowLocal,
            Counts = Enum.GetValues<ActivityKind>()
                .Where(k => k != ActivityKind.All)
                .ToDictionary(k => k, k => all.Count(e => e.Kind == k)),
            Entries = new PagedResult<ActivityEntry>
            {
                Items = entries.Skip((query.Page - 1) * PageSize).Take(PageSize).ToList(),
                Page = query.Page,
                PageSize = PageSize,
                TotalCount = total
            }
        };
    }

    public async Task<(byte[] Content, string FileName)> ExportCsvAsync(ActivityLogQuery query, UserScope scope, CancellationToken ct = default)
    {
        var (all, _, _) = await LoadAsync(query, scope, ct);
        var entries = OfKind(all, query.Kind);
        var sb = new StringBuilder();
        sb.AppendLine("Date,Time,Type,Activity,Reference");
        foreach (var e in entries)
            sb.AppendLine(string.Join(",", new[]
            {
                e.AtLocal.ToString("yyyy-MM-dd", Inv), e.AtLocal.ToString("HH:mm", Inv), ActivityUi.Label(e.Kind), CsvText.Safe(e.Sentence), e.Reference ?? ""
            }.Select(DashboardCsvExporter.Escape)));

        var period = ReportCatalog.Slug(AcademicCalendar.Label(query.Ay!.Value, query.Term).Split('(')[0]);
        var kind = query.Kind == ActivityKind.All ? "" : $"-{ReportCatalog.Slug(ActivityUi.Label(query.Kind))}";
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return (bytes, $"labtrack-activity-log{kind}-{period}.csv");
    }

    private static List<ActivityEntry> OfKind(List<ActivityEntry> all, ActivityKind kind) =>
        kind == ActivityKind.All ? all : all.Where(e => e.Kind == kind).ToList();

    // ---------------------------------------------------------------- building the log

    private async Task<(List<ActivityEntry> Entries, DateTime NowLocal, IReadOnlyList<int> Years)> LoadAsync(
        ActivityLogQuery query, UserScope scope, CancellationToken ct)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var nowLocal = LocalTime.FromUtc(nowUtc);
        var currentAy = AcademicCalendar.AcademicYearOf(DateOnly.FromDateTime(nowLocal));

        var requests = scope.IsAdmin ? _db.BorrowRequests : _db.BorrowRequests.Where(r => r.Laboratory!.OrganizationId == scope.UserId);
        var firstAt = await requests.OrderBy(r => r.RequestedAt).Select(r => (DateTime?)r.RequestedAt).FirstOrDefaultAsync(ct);
        var firstAy = firstAt is DateTime f ? Math.Min(AcademicCalendar.AcademicYearOf(DateOnly.FromDateTime(LocalTime.FromUtc(f))), currentAy) : currentAy;
        var years = Enumerable.Range(firstAy, currentAy - firstAy + 1).Reverse().ToList();

        query.Ay = query.Ay is int y && years.Contains(y) ? y : currentAy;
        if (!Enum.IsDefined(query.Term)) query.Term = AcademicTerm.WholeYear;
        if (!Enum.IsDefined(query.Kind) || (query.Kind == ActivityKind.Accounts && !scope.IsAdmin)) query.Kind = ActivityKind.All;
        query.Q = string.IsNullOrWhiteSpace(query.Q) ? null : query.Q.Trim();

        var (fromDate, toDate) = AcademicCalendar.Range(query.Ay.Value, query.Term);
        var fromUtc = LocalTime.ToUtc(fromDate.ToDateTime(TimeOnly.MinValue));
        var toUtc = LocalTime.ToUtc(toDate.ToDateTime(TimeOnly.MinValue));
        // Nothing "happens" in the future: the queries stop at the end of the period or now, whichever is first.
        var untilUtc = toUtc <= nowUtc ? toUtc.AddTicks(-1) : nowUtc;

        var entries = new List<ActivityEntry>();
        // Every kind is loaded so the tabs can show their counts; the chosen tab is applied by the caller.
        bool Want(ActivityKind k) => k != ActivityKind.Accounts || scope.IsAdmin;
        void Add(DateTime atUtc, ActivityKind kind, string tone, string actor, string action, string target, string? trailing,
                 int? requestId = null, string? userId = null, int? runId = null)
        {
            if (atUtc < fromUtc || atUtc >= toUtc || atUtc > nowUtc || !Want(kind)) return;
            entries.Add(new ActivityEntry(LocalTime.FromUtc(atUtc), atUtc, kind, tone, actor, action, target, trailing,
                requestId is int id ? BorrowRequest.FormatReference(id) : null, requestId, userId, runId));
        }

        // ---------- borrow requests: every saved date in the period ----------
        if (Want(ActivityKind.Borrowing) || Want(ActivityKind.Returns))
        {
            var rows = await requests
                .Where(r => r.RequestedAt <= untilUtc
                         && (r.RequestedAt >= fromUtc || r.DecidedAt >= fromUtc || r.ReleasedAt >= fromUtc || r.ReturnedAt >= fromUtc
                             || r.CancelledAt >= fromUtc || r.ReminderSentAt >= fromUtc || r.OverdueNoticeSentAt >= fromUtc || r.DueAtUtc >= fromUtc))
                .Select(r => new
                {
                    r.Id,
                    Borrower = (r.Borrower!.DisplayName != "" ? r.Borrower.DisplayName : r.Borrower.Email) ?? "",
                    r.BorrowerId,
                    Decider = r.DecidedBy == null ? null : (r.DecidedBy.DisplayName != "" ? r.DecidedBy.DisplayName : r.DecidedBy.Email),
                    Lab = r.Laboratory!.Name,
                    Units = r.Items.Sum(i => i.Quantity),
                    r.Status, r.RequestedAt, r.DecidedAt, r.ReleasedAt, r.ReturnedAt, r.CancelledAt, r.DueAtUtc,
                    r.ReminderSentAt, r.OverdueNoticeSentAt, r.DecisionNote
                })
                .ToListAsync(ct);

            foreach (var r in rows)
            {
                var units = r.Units == 1 ? "1 unit" : $"{r.Units} units";
                Add(r.RequestedAt, ActivityKind.Borrowing, "blue", r.Borrower, "requested", units, $"from {r.Lab}", r.Id);
                if (r.DecidedAt is DateTime decided)
                {
                    var rejected = r.Status == BorrowRequestStatus.Rejected;
                    Add(decided, ActivityKind.Borrowing, rejected ? "rose" : "emerald", r.Decider ?? r.Lab, rejected ? "rejected" : "approved",
                        BorrowRequest.FormatReference(r.Id), $"({r.Borrower})", r.Id);
                }
                if (r.ReleasedAt is DateTime released)
                    Add(released, ActivityKind.Borrowing, "blue", r.Borrower, "picked up", units, $"from {r.Lab}", r.Id);
                if (r.CancelledAt is DateTime cancelled)
                {
                    var reference = BorrowRequest.FormatReference(r.Id);
                    switch (BorrowWorkflowRules.WhoCancelled(r.DecisionNote))
                    {
                        case CancelledBy.Expired:      // approved, nobody picked it up by 9:00 PM
                            Add(cancelled, ActivityKind.Borrowing, "slate", reference, "expired:", "not picked up", $"in time ({r.Borrower})", r.Id);
                            break;
                        case CancelledBy.Laboratory:
                            Add(cancelled, ActivityKind.Borrowing, "rose", r.Decider ?? r.Lab, "cancelled the approval of", reference, $"({r.Borrower})", r.Id);
                            break;
                        default:
                            Add(cancelled, ActivityKind.Borrowing, "slate", r.Borrower, "cancelled", reference, null, r.Id);
                            break;
                    }
                }
                if (r.ReminderSentAt is DateTime reminded)
                    Add(reminded, ActivityKind.Returns, "slate", "LabTrack", "reminded", r.Borrower, $"to return {BorrowRequest.FormatReference(r.Id)} by the deadline", r.Id);

                var wentOverdue = (r.Status == BorrowRequestStatus.Borrowed && nowUtc > r.DueAtUtc)
                               || (r.ReturnedAt is DateTime back && back > r.DueAtUtc);
                if (wentOverdue)
                    Add(r.DueAtUtc, ActivityKind.Returns, "rose", BorrowRequest.FormatReference(r.Id), "became", "overdue", $"({r.Borrower})", r.Id);
                if (r.OverdueNoticeSentAt is DateTime noticed)
                    Add(noticed, ActivityKind.Returns, "amber", "LabTrack", "sent an overdue notice to", r.Borrower, $"for {BorrowRequest.FormatReference(r.Id)}", r.Id);
                if (r.ReturnedAt is DateTime returned)
                {
                    var late = returned > r.DueAtUtc;
                    Add(returned, ActivityKind.Returns, late ? "amber" : "emerald", r.Borrower, "returned", units,
                        late ? $"to {r.Lab}, late by {BorrowTimeline.LateBy(returned - r.DueAtUtc)}" : $"to {r.Lab}, on time", r.Id);
                }
            }

            // Reminders the lab or Admin sent by hand (Returns & Overdue -> "Send reminder").
            if (Want(ActivityKind.Returns))
            {
                var requestIds = requests.Select(r => r.Id);
                var sent = await _db.Notifications
                    .Where(n => n.Type == NotificationType.OverdueFollowUp && n.CreatedAt >= fromUtc && n.CreatedAt <= untilUtc
                             && n.BorrowRequestId != null && requestIds.Contains(n.BorrowRequestId.Value)
                             && n.UserId == n.BorrowRequest!.BorrowerId)
                    .Select(n => new
                    {
                        n.CreatedAt,
                        RequestId = n.BorrowRequestId!.Value,
                        Sender = n.Sender == null ? null : (n.Sender.DisplayName != "" ? n.Sender.DisplayName : n.Sender.Email),
                        To = (n.User!.DisplayName != "" ? n.User.DisplayName : n.User.Email) ?? ""
                    })
                    .ToListAsync(ct);
                foreach (var n in sent)
                    Add(n.CreatedAt, ActivityKind.Returns, "amber", n.Sender ?? "A removed account", "sent a return reminder to", n.To,
                        $"for {BorrowRequest.FormatReference(n.RequestId)}", n.RequestId);
            }
        }

        // ---------- accounts (Admin only) ----------
        if (scope.IsAdmin && Want(ActivityKind.Accounts))
        {
            var roles = await _db.Roles.Select(r => new { r.Id, r.Name }).ToListAsync(ct);
            var studentRole = roles.FirstOrDefault(r => r.Name == DbSeeder.StudentRole)?.Id ?? "-";
            var orgRole = roles.FirstOrDefault(r => r.Name == DbSeeder.OrganizationRole)?.Id ?? "-";

            var users = await _db.Users
                .Where(u => (u.RegisteredAt >= fromUtc && u.RegisteredAt <= untilUtc) || (u.StatusChangedAt >= fromUtc && u.StatusChangedAt <= untilUtc))
                .Select(u => new
                {
                    u.Id,
                    Name = (u.DisplayName != "" ? u.DisplayName : u.Email) ?? "",
                    u.RegisteredAt, u.StatusChangedAt, u.Status,
                    IsStudent = _db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == studentRole),
                    IsOrganization = _db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == orgRole)
                })
                .ToListAsync(ct);

            foreach (var u in users.Where(u => u.IsStudent || u.IsOrganization))
            {
                var kind = u.IsOrganization ? "an organization" : "a student";
                if (u.RegisteredAt is DateTime reg)
                    Add(reg, ActivityKind.Accounts, "blue", u.Name, "signed up as", kind, null, userId: u.Id);

                // Only the latest status change is saved, so older changes of the same account are not listed.
                if (u.StatusChangedAt is DateTime changed)
                {
                    (string action, string tone)? change = u.Status switch
                    {
                        AccountState.Active => ("activated", "emerald"),
                        AccountState.Rejected => ("rejected", "rose"),
                        AccountState.Deactivated => ("deactivated", "slate"),
                        _ => null
                    };
                    if (change is { } c)
                        Add(changed, ActivityKind.Accounts, c.tone, "Admin", c.action, u.Name, u.IsOrganization ? "(organization)" : "(student)", userId: u.Id);
                }
            }
        }

        // ---------- reports generated ----------
        if (Want(ActivityKind.Reports))
        {
            var runs = scope.IsAdmin ? _db.ReportRuns : _db.ReportRuns.Where(r => r.GeneratedById == scope.UserId);
            var list = await runs.Where(r => r.GeneratedAt >= fromUtc && r.GeneratedAt <= untilUtc)
                .Select(r => new
                {
                    r.Id, r.Report, r.Format, r.GeneratedAt, r.AcademicYear, r.Term, r.Month,
                    By = r.GeneratedBy == null ? null : (r.GeneratedBy.DisplayName != "" ? r.GeneratedBy.DisplayName : r.GeneratedBy.Email)
                })
                .ToListAsync(ct);
            foreach (var r in list)
            {
                var period = r.Month is DateOnly m ? AcademicCalendar.MonthLabel(m) : AcademicCalendar.Label(r.AcademicYear, r.Term).Split(" (")[0];
                Add(r.GeneratedAt, ActivityKind.Reports, "blue", r.By ?? "A removed account", $"exported {(r.Format == ReportFormat.Pdf ? "PDF" : "CSV")}",
                    ReportCatalog.For(r.Report).Title, $"({period})", runId: r.Id);
            }
        }

        IEnumerable<ActivityEntry> result = entries;
        if (query.Q is string q)
            result = result.Where(e => e.Sentence.Contains(q, StringComparison.OrdinalIgnoreCase)
                                    || (e.Reference?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));

        // Newest first; for the same moment, keep the natural order (requested before approved, overdue before returned).
        var ordered = result.Select((e, i) => (e, i)).OrderByDescending(x => x.e.AtUtc).ThenByDescending(x => x.i).Select(x => x.e).ToList();
        return (ordered, nowLocal, years);
    }
}

public static class ActivityUi
{
    public static string Label(ActivityKind kind) => kind switch
    {
        ActivityKind.Borrowing => "Borrowing",
        ActivityKind.Returns => "Returns",
        ActivityKind.Accounts => "Accounts",
        ActivityKind.Reports => "Reports",
        _ => "All activity"
    };

    public static string Icon(ActivityKind kind) => kind switch
    {
        ActivityKind.Borrowing => "clipboard",
        ActivityKind.Returns => "undo",
        ActivityKind.Accounts => "users",
        ActivityKind.Reports => "chart",
        _ => "history"
    };
}
