using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.Services.Admin;
using LabTrack.Services.Notifications;
using LabTrack.ViewModels;
using LabTrack.ViewModels.Inventory;
using LabTrack.ViewModels.Returns;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LabTrack.Services.Borrowing;

/// <summary>
/// Returns &amp; Overdue: what is due back tonight, what is overdue, and how returns went.
/// Admin: every laboratory. Organization: only its own laboratories.
/// The only action is an extra overdue reminder (labs record the returns themselves).
/// </summary>
public interface IReturnsService
{
    Task<ReturnsBoardViewModel> GetBoardAsync(ReturnsQuery query, UserScope scope, CancellationToken ct = default);
    Task<byte[]> ExportCsvAsync(ReturnsQuery query, UserScope scope, CancellationToken ct = default);
    Task<FollowUpResult> SendReminderAsync(int requestId, UserScope scope, CancellationToken ct = default);
}

public class ReturnsService : IReturnsService
{
    public const int PageSize = 10;
    private const int NoticeLogSize = 6;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;
    private readonly BorrowingOptions _options;
    private readonly IAdminAlerts _alerts;

    public ReturnsService(ApplicationDbContext db, TimeProvider clock, IOptions<BorrowingOptions> options, IAdminAlerts alerts)
    {
        _db = db;
        _clock = clock;
        _options = options.Value;
        _alerts = alerts;
    }

    private IQueryable<BorrowRequest> RequestsFor(UserScope scope) =>
        scope.IsAdmin ? _db.BorrowRequests : _db.BorrowRequests.Where(r => r.Laboratory!.OrganizationId == scope.UserId);

    // ---------------------------------------------------------------- filters

    private static IQueryable<BorrowRequest> ApplyFilters(IQueryable<BorrowRequest> q, ReturnsQuery query)
    {
        q = BorrowSearch.Apply(q, query.Search);
        if (query.LaboratoryId.HasValue)
            q = q.Where(r => r.LaboratoryId == query.LaboratoryId.Value);
        if (query.BorrowerType.HasValue)
            q = q.Where(r => r.BorrowerType == query.BorrowerType.Value);
        return q;
    }

    /// <summary>Rows of one tab, in that tab's order.</summary>
    private static IQueryable<BorrowRequest> ApplyTab(IQueryable<BorrowRequest> q, ReturnsTab tab, ReturnsQuery query, DateTime nowUtc)
    {
        switch (tab)
        {
            case ReturnsTab.DueTonight:
                return q.Where(r => r.Status == BorrowRequestStatus.Borrowed && r.DueAtUtc >= nowUtc)
                        .OrderBy(r => r.DueAtUtc).ThenBy(r => r.ReleasedAt).ThenBy(r => r.Id);

            case ReturnsTab.Returned:
                q = q.Where(r => r.Status == BorrowRequestStatus.Returned);
                if (query.Tab == ReturnsTab.Returned) // these two filters only exist on the Returned tab
                {
                    if (query.ReturnedOn is DateOnly day)
                    {
                        var fromUtc = LocalTime.ToUtc(day.ToDateTime(TimeOnly.MinValue));
                        var toUtc = LocalTime.ToUtc(day.AddDays(1).ToDateTime(TimeOnly.MinValue));
                        q = q.Where(r => r.ReturnedAt >= fromUtc && r.ReturnedAt < toUtc);
                    }
                    if (query.Timing == ReturnTiming.OnTime)
                        q = q.Where(r => r.ReturnedAt <= r.DueAtUtc);
                    else if (query.Timing == ReturnTiming.Late)
                        q = q.Where(r => r.ReturnedAt > r.DueAtUtc);
                }
                return q.OrderByDescending(r => r.ReturnedAt).ThenByDescending(r => r.Id);

            default: // Overdue: the one overdue the longest first
                return q.Where(r => r.Status == BorrowRequestStatus.Borrowed && r.DueAtUtc < nowUtc)
                        .OrderBy(r => r.DueAtUtc).ThenBy(r => r.Id);
        }
    }

    private static readonly Expression<Func<BorrowRequest, ReturnRow>> ToRow = r => new ReturnRow
    {
        Id = r.Id,
        BorrowerId = r.BorrowerId,
        BorrowerName = (r.Borrower!.DisplayName != "" ? r.Borrower.DisplayName : r.Borrower.Email) ?? "",
        BorrowerCode = r.BorrowerType == BorrowerType.Student ? r.Borrower.StudentId : r.Borrower.CharterCode,
        BorrowerEmail = r.Borrower.Email,
        BorrowerType = r.BorrowerType,
        LaboratoryName = r.Laboratory!.Name,
        OrganizationName = r.Laboratory.Organization == null
            ? null
            : (r.Laboratory.Organization.DisplayName != "" ? r.Laboratory.Organization.DisplayName : r.Laboratory.Organization.Email),
        // Still out: a request returned in parts only counts what the borrower still has
        FirstItemName = r.Items.Where(i => r.Status != BorrowRequestStatus.Borrowed || i.Quantity > i.ReturnedQuantity + i.DamagedQuantity + i.MissingQuantity)
            .OrderBy(i => i.Id).Select(i => i.Equipment!.Name).FirstOrDefault(),
        ItemCount = r.Items.Count(i => r.Status != BorrowRequestStatus.Borrowed || i.Quantity > i.ReturnedQuantity + i.DamagedQuantity + i.MissingQuantity),
        TotalUnits = r.Status == BorrowRequestStatus.Borrowed
            ? r.Items.Sum(i => i.Quantity - i.ReturnedQuantity - i.DamagedQuantity - i.MissingQuantity)
            : r.Items.Sum(i => i.Quantity),
        SavedStatus = r.Status,
        BorrowDate = r.BorrowDate,
        DueAtUtc = r.DueAtUtc,
        ReleasedAt = r.ReleasedAt,
        ReturnedAt = r.ReturnedAt,
        ReminderSentAt = r.ReminderSentAt,
        OverdueNoticeSentAt = r.OverdueNoticeSentAt
    };

    /// <summary>Hand-sent reminders per request: how many, the last one, and who sent it.</summary>
    private async Task<Dictionary<int, (int Count, DateTime Last, string? By)>> FollowUpsAsync(List<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return new();
        var sent = await _db.Notifications
            .Where(n => n.Type == NotificationType.OverdueFollowUp
                     && n.BorrowRequestId != null && ids.Contains(n.BorrowRequestId.Value)
                     && n.UserId == n.BorrowRequest!.BorrowerId) // the borrower's copy (the lab's copy is not counted)
            .Select(n => new
            {
                RequestId = n.BorrowRequestId!.Value,
                n.CreatedAt,
                By = n.Sender == null ? null : (n.Sender.DisplayName != "" ? n.Sender.DisplayName : n.Sender.Email)
            })
            .ToListAsync(ct);

        return sent.GroupBy(x => x.RequestId).ToDictionary(g => g.Key, g =>
        {
            var last = g.OrderByDescending(x => x.CreatedAt).First();
            return (g.Count(), last.CreatedAt, last.By);
        });
    }

    private async Task AddFollowUpsAsync(IReadOnlyList<ReturnRow> rows, DateTime nowUtc, CancellationToken ct)
    {
        var followUps = await FollowUpsAsync(rows.Select(r => r.Id).ToList(), ct);
        foreach (var row in rows)
        {
            if (followUps.TryGetValue(row.Id, out var f))
            {
                row.FollowUpCount = f.Count;
                row.LastFollowUpAt = f.Last;
                row.LastFollowUpBy = f.By;
            }
            (row.FollowUpState, row.FollowUpAvailableAtUtc) =
                ReturnRules.FollowUp(row.SavedStatus, row.DueAtUtc, row.OverdueNoticeSentAt, row.LastFollowUpAt, nowUtc);
        }
    }

    // ---------------------------------------------------------------- page

    public async Task<ReturnsBoardViewModel> GetBoardAsync(ReturnsQuery query, UserScope scope, CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var nowLocal = LocalTime.FromUtc(nowUtc);
        var today = DateOnly.FromDateTime(nowLocal);
        var todayStartUtc = LocalTime.ToUtc(nowLocal.Date);
        var monthStartUtc = LocalTime.ToUtc(new DateTime(nowLocal.Year, nowLocal.Month, 1));

        var mine = RequestsFor(scope);
        var borrowed = mine.Where(r => r.Status == BorrowRequestStatus.Borrowed);
        var returned = mine.Where(r => r.Status == BorrowRequestStatus.Returned);

        var stats = new ReturnsStats
        {
            DueTonight = await borrowed.CountAsync(r => r.DueAtUtc >= nowUtc, ct),
            DueTonightUnits = await borrowed.Where(r => r.DueAtUtc >= nowUtc).SelectMany(r => r.Items)
                .SumAsync(i => i.Quantity - i.ReturnedQuantity - i.DamagedQuantity - i.MissingQuantity, ct),
            Overdue = await borrowed.CountAsync(r => r.DueAtUtc < nowUtc, ct),
            OldestOverdueDueUtc = await borrowed.Where(r => r.DueAtUtc < nowUtc)
                .OrderBy(r => r.DueAtUtc).Select(r => (DateTime?)r.DueAtUtc).FirstOrDefaultAsync(ct),
            ReturnedToday = await returned.CountAsync(r => r.ReturnedAt >= todayStartUtc, ct),
            ReturnedTodayLate = await returned.CountAsync(r => r.ReturnedAt >= todayStartUtc && r.ReturnedAt > r.DueAtUtc, ct),
            MonthReturns = await returned.CountAsync(r => r.ReturnedAt >= monthStartUtc, ct),
            MonthOnTime = await returned.CountAsync(r => r.ReturnedAt >= monthStartUtc && r.ReturnedAt <= r.DueAtUtc, ct),
            MonthName = nowLocal.ToString("MMMM", Inv)
        };

        // Tab counts follow the search and filters
        var filtered = ApplyFilters(mine, query);
        var tabCounts = new Dictionary<ReturnsTab, int>();
        foreach (var tab in Enum.GetValues<ReturnsTab>())
            tabCounts[tab] = await ApplyTab(filtered, tab, query, nowUtc).CountAsync(ct);

        var total = tabCounts[query.Tab];
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        query.Page = Math.Clamp(query.Page, 1, totalPages);

        var rows = await ApplyTab(filtered, query.Tab, query, nowUtc)
            .Skip((query.Page - 1) * PageSize)
            .Take(PageSize)
            .Select(ToRow)
            .ToListAsync(ct);
        await AddFollowUpsAsync(rows, nowUtc, ct);

        var labs = await (scope.IsAdmin ? _db.Laboratories : _db.Laboratories.Where(l => l.OrganizationId == scope.UserId))
            .OrderBy(l => l.Name).Select(l => new { l.Id, l.Name, l.Code }).ToListAsync(ct);

        var returnTime = _options.ReturnTimeOfDay;
        return new ReturnsBoardViewModel
        {
            Query = query,
            Stats = stats,
            TabCounts = tabCounts,
            Items = new PagedResult<ReturnRow> { Items = rows, Page = query.Page, PageSize = PageSize, TotalCount = total },
            Laboratories = labs.Select(l => new SelectOption(l.Id.ToString(Inv), $"{l.Name} ({l.Code})")).ToList(),
            RepeatLate = await RepeatLateAsync(mine, nowUtc, ct),
            NoticeLog = await NoticeLogAsync(scope, ct),
            IsAdmin = scope.IsAdmin,
            ReturnTimeLabel = BorrowRules.FormatTime(returnTime),
            ReminderTimeLabel = BorrowRules.FormatTime(returnTime.AddMinutes(-_options.ReminderMinutesBefore)),
            TonightDueUtc = BorrowRules.DueAtUtc(today, returnTime),
            NowUtc = nowUtc,
            NowLocal = nowLocal
        };
    }

    /// <summary>Borrowers late at least twice in the last 90 days (returned late, or overdue now).</summary>
    private async Task<IReadOnlyList<RepeatLateBorrower>> RepeatLateAsync(IQueryable<BorrowRequest> mine, DateTime nowUtc, CancellationToken ct)
    {
        var since = nowUtc.AddDays(-ReturnRules.RepeatLateWindowDays);
        var late = await mine
            .Where(r => r.DueAtUtc >= since
                     && ((r.Status == BorrowRequestStatus.Returned && r.ReturnedAt > r.DueAtUtc)
                         || (r.Status == BorrowRequestStatus.Borrowed && r.DueAtUtc < nowUtc)))
            .Select(r => new
            {
                r.Id,
                r.BorrowerId,
                Name = (r.Borrower!.DisplayName != "" ? r.Borrower.DisplayName : r.Borrower.Email) ?? "",
                Code = r.BorrowerType == BorrowerType.Student ? r.Borrower.StudentId : r.Borrower.CharterCode,
                r.BorrowerType,
                r.DueAtUtc,
                StillOut = r.Status == BorrowRequestStatus.Borrowed
            })
            .ToListAsync(ct);

        return ReturnRules.RepeatLateBorrowers(
            late.Select(x => new LateEvent(x.Id, x.BorrowerId, x.Name, x.Code, x.BorrowerType, x.DueAtUtc, x.StillOut)));
    }

    /// <summary>The latest reminders and overdue notices borrowers received (automatic and by hand).</summary>
    private async Task<IReadOnlyList<NoticeLogEntry>> NoticeLogAsync(UserScope scope, CancellationToken ct)
    {
        var notes = _db.Notifications.Where(n =>
            n.BorrowRequestId != null
            && (n.Type == NotificationType.ReturnReminder || n.Type == NotificationType.Overdue || n.Type == NotificationType.OverdueFollowUp)
            && n.UserId == n.BorrowRequest!.BorrowerId);
        if (!scope.IsAdmin)
            notes = notes.Where(n => n.BorrowRequest!.Laboratory!.OrganizationId == scope.UserId);

        return await notes
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Take(NoticeLogSize)
            .Select(n => new NoticeLogEntry
            {
                RequestId = n.BorrowRequestId!.Value,
                BorrowerName = (n.BorrowRequest!.Borrower!.DisplayName != "" ? n.BorrowRequest.Borrower.DisplayName : n.BorrowRequest.Borrower.Email) ?? "",
                Type = n.Type,
                SentAtUtc = n.CreatedAt,
                SenderName = n.Sender == null ? null : (n.Sender.DisplayName != "" ? n.Sender.DisplayName : n.Sender.Email)
            })
            .ToListAsync(ct);
    }

    // ---------------------------------------------------------------- export

    public async Task<byte[]> ExportCsvAsync(ReturnsQuery query, UserScope scope, CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var rows = await ApplyTab(ApplyFilters(RequestsFor(scope), query), query.Tab, query, nowUtc)
            .Select(ToRow)
            .ToListAsync(ct);
        await AddFollowUpsAsync(rows, nowUtc, ct);

        var ids = rows.Select(r => r.Id).ToList();
        var lines = await _db.BorrowRequestItems
            .Where(i => ids.Contains(i.BorrowRequestId))
            .OrderBy(i => i.Id)
            .Select(i => new { i.BorrowRequestId, i.Equipment!.Name, i.Quantity })
            .ToListAsync(ct);
        var itemsByRequest = lines.GroupBy(l => l.BorrowRequestId)
            .ToDictionary(g => g.Key, g => string.Join("; ", g.Select(l => $"{l.Name} x{l.Quantity}")));

        string When(DateTime? utc) => utc is DateTime d ? LocalTime.FromUtc(d).ToString("yyyy-MM-dd HH:mm", Inv) : "";

        var sb = new StringBuilder();
        sb.AppendLine("Reference,Borrower,Type,ID / Charter,Email,Laboratory,Organization,Items,Units,Borrow Date,Return By,Picked Up,Returned,Result,Reminders Sent By Hand");
        foreach (var r in rows)
        {
            var result = query.Tab switch
            {
                ReturnsTab.Overdue => $"Overdue by {BorrowTimeline.LateBy(nowUtc - r.DueAtUtc)}",
                ReturnsTab.DueTonight => ReturnRules.TimeLeft(r.DueAtUtc, nowUtc),
                _ => r.ReturnedLate ? $"Late by {BorrowTimeline.LateBy(r.ReturnedAt!.Value - r.DueAtUtc)}" : "On time"
            };
            var cells = new[]
            {
                r.ReferenceNo,
                r.BorrowerName,
                r.BorrowerType.ToString(),
                r.BorrowerCode ?? "",
                r.BorrowerEmail ?? "",
                r.LaboratoryName,
                r.OrganizationName ?? "Admin",
                itemsByRequest.GetValueOrDefault(r.Id, ""),
                r.TotalUnits.ToString(Inv),
                r.BorrowDate.ToString("yyyy-MM-dd", Inv),
                When(r.DueAtUtc),
                When(r.ReleasedAt),
                When(r.ReturnedAt),
                result,
                r.FollowUpCount.ToString(Inv)
            };
            sb.AppendLine(string.Join(",", cells.Select(DashboardCsvExporter.Escape)));
        }

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    // ---------------------------------------------------------------- send reminder

    public async Task<FollowUpResult> SendReminderAsync(int requestId, UserScope scope, CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var request = await RequestsFor(scope)
            .Where(r => r.Id == requestId)
            .Select(r => new
            {
                r.Id,
                r.BorrowerId,
                r.Status,
                r.DueAtUtc,
                r.OverdueNoticeSentAt,
                Borrower = (r.Borrower!.DisplayName != "" ? r.Borrower.DisplayName : r.Borrower.Email) ?? "",
                Laboratory = r.Laboratory!.Name,
                r.Laboratory.OrganizationId
            })
            .FirstOrDefaultAsync(ct);
        if (request is null)
            return new(FollowUpOutcome.NotFound, "That borrow request was not found.");

        var reference = BorrowRequest.FormatReference(request.Id);
        var borrowerId = request.BorrowerId;
        var lastFollowUp = await _db.Notifications
            .Where(n => n.BorrowRequestId == requestId && n.Type == NotificationType.OverdueFollowUp && n.UserId == borrowerId)
            .OrderByDescending(n => n.CreatedAt)
            .Select(n => (DateTime?)n.CreatedAt)
            .FirstOrDefaultAsync(ct);

        var (state, availableAt) = ReturnRules.FollowUp(request.Status, request.DueAtUtc, request.OverdueNoticeSentAt, lastFollowUp, nowUtc);
        string Clock(DateTime utc) => LocalTime.FromUtc(utc).ToString("h:mm tt", Inv);
        switch (state)
        {
            case FollowUpState.NotOverdue:
                return new(FollowUpOutcome.NotAllowed, $"{reference} is not overdue, so no reminder was sent.");
            case FollowUpState.WaitingForAutomaticNotice:
                return new(FollowUpOutcome.NotAllowed, "LabTrack is sending the automatic overdue notice first. Try again in a minute.");
            case FollowUpState.CoolingDown:
                return new(FollowUpOutcome.NotAllowed,
                    $"{request.Borrower} was told at {Clock(availableAt!.Value - ReturnRules.FollowUpCooldown)}. You can send another reminder at {Clock(availableAt.Value)}.");
        }

        // Only what the borrower still has (part may already be back)
        var lines = await _db.BorrowRequestItems
            .Where(i => i.BorrowRequestId == requestId && i.Quantity > i.ReturnedQuantity + i.DamagedQuantity + i.MissingQuantity)
            .OrderBy(i => i.Id)
            .Select(i => new { i.Equipment!.Name, Quantity = i.Quantity - i.ReturnedQuantity - i.DamagedQuantity - i.MissingQuantity })
            .ToListAsync(ct);
        var items = ReturnRules.DescribeItems(lines.Select(l => (l.Name, l.Quantity)).ToList());

        var senderId = scope.UserId;
        var senderName = await _db.Users
            .Where(u => u.Id == senderId)
            .Select(u => u.DisplayName != "" ? u.DisplayName : u.Email)
            .FirstOrDefaultAsync(ct) ?? (scope.IsAdmin ? "The Admin" : "The laboratory");

        var dueLocal = LocalTime.FromUtc(request.DueAtUtc);
        var late = BorrowTimeline.LateBy(nowUtc - request.DueAtUtc);

        _db.Notifications.Add(new Notification
        {
            UserId = request.BorrowerId,
            SenderId = senderId,
            Type = NotificationType.OverdueFollowUp,
            BorrowRequestId = request.Id,
            CreatedAt = nowUtc,
            Title = "Reminder: please return your borrowed items",
            Message = Clip($"Please return {items} to {request.Laboratory}. They were due back by {dueLocal.ToString("h:mm tt", Inv)} on " +
                           $"{dueLocal.ToString("MMM dd", Inv)} and are now {late} late ({reference}). Reminder from {senderName}.", 500)
        });

        // When the Admin sends it, the lab's Organization is told too.
        var orgTold = false;
        if (scope.IsAdmin && !string.IsNullOrEmpty(request.OrganizationId) && request.OrganizationId != senderId)
        {
            _db.Notifications.Add(new Notification
            {
                UserId = request.OrganizationId,
                SenderId = senderId,
                Type = NotificationType.OverdueFollowUp,
                BorrowRequestId = request.Id,
                CreatedAt = nowUtc,
                Title = Clip($"Reminder sent for {reference}", 120),
                Message = Clip($"{senderName} reminded {request.Borrower} to return {items} to {request.Laboratory} ({late} late).", 500)
            });
            orgTold = true;
        }

        await _db.SaveChangesAsync(ct);

        await _alerts.NotifyAsync(NotificationType.ReminderSent, $"Reminder sent for {reference}",
            who => $"{who} reminded {request.Borrower} to return {items} to {request.Laboratory} ({late} late).",
            $"/BorrowRequests/Details/{request.Id}", ct);
        return new(FollowUpOutcome.Sent,
            $"Reminder sent to {request.Borrower}{(orgTold ? " (the lab's organization was told too)" : "")}.");
    }

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
