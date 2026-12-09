using LabTrack.Data;
using LabTrack.Models;
using LabTrack.Services.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LabTrack.Services.Borrowing;

/// <summary>
/// The once-a-minute borrowing check: return reminders (8:00 PM), overdue notices (after 9:00 PM),
/// the laboratory's "not picked up yet" notice (8:30 PM), and closing approved requests nobody picked up (9:00 PM).
/// </summary>
public interface IBorrowNotifier
{
    /// <summary>Does whatever is due right now. Returns how many notifications were created.</summary>
    Task<int> SendDueNotificationsAsync(CancellationToken ct = default);
}

public class BorrowNotifier : IBorrowNotifier
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;
    private readonly BorrowingOptions _options;
    private readonly INotificationMailer _mail;

    public BorrowNotifier(ApplicationDbContext db, TimeProvider clock, IOptions<BorrowingOptions> options, INotificationMailer mail)
    {
        _db = db;
        _mail = mail;
        _clock = clock;
        _options = options.Value;
    }

    public async Task<int> SendDueNotificationsAsync(CancellationToken ct = default)
    {
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var minutes = _options.ReminderMinutesBefore;
        var returnLabel = BorrowRules.FormatTime(_options.ReturnTimeOfDay);
        var reminderWindowEnd = nowUtc.AddMinutes(minutes);
        var created = 0;

        // ---------- 1. Reminder: "return before 9:00 PM" ----------
        var reminders = await _db.BorrowRequests
            .Where(r => r.Status == BorrowRequestStatus.Borrowed
                     && r.ReminderSentAt == null
                     && r.DueAtUtc >= nowUtc
                     && r.DueAtUtc <= reminderWindowEnd)
            .ToListAsync(ct);

        // ---------- 2. Overdue notice: deadline passed, still not returned ----------
        var overdue = await _db.BorrowRequests
            .Where(r => r.Status == BorrowRequestStatus.Borrowed
                     && r.OverdueNoticeSentAt == null
                     && r.DueAtUtc < nowUtc)
            .ToListAsync(ct);

        // ---------- 3. Laboratory: approved for today, still not picked up (8:30 PM) ----------
        var pickUpWindowEnd = nowUtc.AddMinutes(_options.PickUpNoticeMinutesBefore);
        var waiting = await _db.BorrowRequests
            .Where(r => r.Status == BorrowRequestStatus.Approved && r.DueAtUtc > nowUtc && r.DueAtUtc <= pickUpWindowEnd)
            .ToListAsync(ct);
        if (waiting.Count > 0)
        {
            // Once per request: skip the ones the laboratory already heard about.
            var waitingIds = waiting.Select(r => (int?)r.Id).ToList();
            var told = await _db.Notifications
                .Where(n => n.Type == NotificationType.PickUpPending && waitingIds.Contains(n.BorrowRequestId))
                .Select(n => n.BorrowRequestId)
                .Distinct()
                .ToListAsync(ct);
            waiting = waiting.Where(r => !told.Contains(r.Id)).ToList();
        }

        // ---------- 4. Approved but not picked up by 9:00 PM: close it ----------
        var expired = await _db.BorrowRequests
            .Where(r => r.Status == BorrowRequestStatus.Approved && r.DueAtUtc <= nowUtc)
            .ToListAsync(ct);

        if (reminders.Count == 0 && overdue.Count == 0 && waiting.Count == 0 && expired.Count == 0) return 0;

        var ids = reminders.Concat(overdue).Concat(waiting).Concat(expired).Select(r => r.Id).Distinct().ToList();
        var summaries = await DescribeAsync(ids, ct);
        var emails = new List<Notification>(); // the borrower's copies: reminder, overdue, expired

        foreach (var r in reminders)
        {
            if (!BorrowRules.ReminderDue(r.Status, r.DueAtUtc, r.ReminderSentAt, nowUtc, minutes)) continue;
            var s = summaries[r.Id];

            var note = new Notification
            {
                UserId = r.BorrowerId,
                Type = NotificationType.ReturnReminder,
                Title = $"Return by {returnLabel} today",
                Message = $"Please return {s.Items} to {s.Laboratory} before {returnLabel} today ({r.ReferenceNo}).",
                BorrowRequestId = r.Id,
                CreatedAt = nowUtc
            };
            _db.Notifications.Add(note);
            emails.Add(note);
            r.ReminderSentAt = nowUtc;
            created++;
        }

        foreach (var r in overdue)
        {
            if (!BorrowRules.OverdueNoticeDue(r.Status, r.DueAtUtc, r.OverdueNoticeSentAt, nowUtc)) continue;
            var s = summaries[r.Id];

            var note = new Notification
            {
                UserId = r.BorrowerId,
                Type = NotificationType.Overdue,
                Title = "Your borrowed items are overdue",
                Message = $"{s.Items} from {s.Laboratory} should have been returned by {returnLabel}. Please return them as soon as possible ({r.ReferenceNo}).",
                BorrowRequestId = r.Id,
                CreatedAt = nowUtc
            };
            _db.Notifications.Add(note);
            emails.Add(note);
            created++;

            // Tell the lab's organization too, so they can follow up.
            if (!string.IsNullOrEmpty(s.OrganizationId))
            {
                _db.Notifications.Add(new Notification
                {
                    UserId = s.OrganizationId,
                    Type = NotificationType.Overdue,
                    Title = $"{r.ReferenceNo} is overdue",
                    Message = $"{s.Borrower} has not returned {s.Items} to {s.Laboratory} (due {returnLabel}).",
                    BorrowRequestId = r.Id,
                    CreatedAt = nowUtc
                });
                created++;
            }
            r.OverdueNoticeSentAt = nowUtc;
        }

        List<string>? admins = null;
        foreach (var r in waiting)
        {
            if (!BorrowWorkflowRules.PickUpNoticeDue(r.Status, r.DueAtUtc, nowUtc, _options.PickUpNoticeMinutesBefore)) continue;
            var s = summaries[r.Id];

            // The lab's organization, or every Admin for a laboratory without one
            List<string> to = !string.IsNullOrEmpty(s.OrganizationId) ? [s.OrganizationId!] : admins ??= await AdminIdsAsync(ct);
            foreach (var userId in to)
            {
                _db.Notifications.Add(new Notification
                {
                    UserId = userId,
                    Type = NotificationType.PickUpPending,
                    Title = $"{r.ReferenceNo} not picked up yet",
                    Message = $"{s.Borrower} hasn't picked up {s.Items} from {s.Laboratory}. The approval ends at {returnLabel} if nobody comes.",
                    BorrowRequestId = r.Id,
                    CreatedAt = nowUtc
                });
                created++;
            }
        }

        foreach (var r in expired)
        {
            if (!BorrowWorkflowRules.ShouldExpire(r.Status, r.DueAtUtc, nowUtc)) continue;
            var s = summaries[r.Id];

            r.Status = BorrowRequestStatus.Cancelled;
            r.CancelledAt = nowUtc;
            r.UpdatedAt = nowUtc;
            r.DecisionNote = BorrowWorkflowRules.ExpiredNote(returnLabel);

            // An old one (e.g. the app was off over a holiday) closes quietly.
            if (nowUtc - r.DueAtUtc > BorrowWorkflowRules.ExpiredNoticeWindow) continue;
            var note = new Notification
            {
                UserId = r.BorrowerId,
                Type = NotificationType.RequestUpdate,
                Title = "Request expired",
                Message = $"{r.ReferenceNo} for {s.Items} from {s.Laboratory} wasn't picked up by {returnLabel}, so it was closed. You can request again tomorrow.",
                BorrowRequestId = r.Id,
                CreatedAt = nowUtc
            };
            _db.Notifications.Add(note);
            emails.Add(note);
            created++;
        }

        await _db.SaveChangesAsync(ct);
        await _mail.CopyAsync(emails, ct);
        return created;
    }

    private async Task<List<string>> AdminIdsAsync(CancellationToken ct)
    {
        var roleId = await _db.Roles.Where(r => r.Name == DbSeeder.AdminRole).Select(r => r.Id).FirstOrDefaultAsync(ct);
        if (roleId is null) return [];
        return await _db.UserRoles.Where(ur => ur.RoleId == roleId).Select(ur => ur.UserId).ToListAsync(ct);
    }

    private sealed record Summary(string Items, string Laboratory, string? OrganizationId, string Borrower);

    /// <summary>Short text for each request, e.g. "Digital Multimeter ×2 and 1 more item".</summary>
    private async Task<Dictionary<int, Summary>> DescribeAsync(List<int> ids, CancellationToken ct)
    {
        var heads = await _db.BorrowRequests
            .Where(r => ids.Contains(r.Id))
            .Select(r => new
            {
                r.Id,
                Laboratory = r.Laboratory!.Name,
                r.Laboratory.OrganizationId,
                Borrower = (r.Borrower!.DisplayName != "" ? r.Borrower.DisplayName : r.Borrower.Email) ?? ""
            })
            .ToListAsync(ct);

        // Borrowed requests: only what is still out (part may already be back)
        var lines = (await _db.BorrowRequestItems
                .Where(i => ids.Contains(i.BorrowRequestId))
                .OrderBy(i => i.Id)
                .Select(i => new
                {
                    i.BorrowRequestId, i.Equipment!.Name, i.Quantity,
                    Out = i.Quantity - i.ReturnedQuantity - i.DamagedQuantity - i.MissingQuantity,
                    Status = i.BorrowRequest!.Status
                })
                .ToListAsync(ct))
            .Select(i => new { i.BorrowRequestId, i.Name, Quantity = i.Status == BorrowRequestStatus.Borrowed ? i.Out : i.Quantity })
            .Where(i => i.Quantity > 0)
            .ToList();

        return heads.ToDictionary(h => h.Id, h =>
        {
            var mine = lines.Where(l => l.BorrowRequestId == h.Id).ToList();
            var first = mine.Count == 0 ? "your items" : $"{mine[0].Name} ×{mine[0].Quantity}";
            var more = mine.Count > 1 ? $" and {mine.Count - 1} more {(mine.Count == 2 ? "item" : "items")}" : "";
            return new Summary(first + more, h.Laboratory, h.OrganizationId, h.Borrower);
        });
    }
}

/// <summary>Runs BorrowNotifier every minute while the app is running.</summary>
public class BorrowReminderService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<BorrowReminderService> _logger;

    public BorrowReminderService(IServiceScopeFactory scopes, ILogger<BorrowReminderService> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var notifier = scope.ServiceProvider.GetRequiredService<IBorrowNotifier>();
                var sent = await notifier.SendDueNotificationsAsync(stoppingToken);
                if (sent > 0)
                    _logger.LogInformation("Sent {Count} borrowing notification(s).", sent);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Never stop the app because of a reminder problem; try again next minute.
                _logger.LogError(ex, "Borrowing reminder check failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
