using LabTrack.Data;
using LabTrack.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LabTrack.Services.Borrowing;

/// <summary>Creates the return reminders and overdue notices.</summary>
public interface IBorrowNotifier
{
    /// <summary>Sends whatever is due right now. Returns how many notifications were created.</summary>
    Task<int> SendDueNotificationsAsync(CancellationToken ct = default);
}

public class BorrowNotifier : IBorrowNotifier
{
    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;
    private readonly BorrowingOptions _options;

    public BorrowNotifier(ApplicationDbContext db, TimeProvider clock, IOptions<BorrowingOptions> options)
    {
        _db = db;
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

        if (reminders.Count == 0 && overdue.Count == 0) return 0;

        var ids = reminders.Concat(overdue).Select(r => r.Id).Distinct().ToList();
        var summaries = await DescribeAsync(ids, ct);

        foreach (var r in reminders)
        {
            if (!BorrowRules.ReminderDue(r.Status, r.DueAtUtc, r.ReminderSentAt, nowUtc, minutes)) continue;
            var s = summaries[r.Id];

            _db.Notifications.Add(new Notification
            {
                UserId = r.BorrowerId,
                Type = NotificationType.ReturnReminder,
                Title = $"Return by {returnLabel} today",
                Message = $"Please return {s.Items} to {s.Laboratory} before {returnLabel} today ({r.ReferenceNo}).",
                BorrowRequestId = r.Id,
                CreatedAt = nowUtc
            });
            r.ReminderSentAt = nowUtc;
            created++;
        }

        foreach (var r in overdue)
        {
            if (!BorrowRules.OverdueNoticeDue(r.Status, r.DueAtUtc, r.OverdueNoticeSentAt, nowUtc)) continue;
            var s = summaries[r.Id];

            _db.Notifications.Add(new Notification
            {
                UserId = r.BorrowerId,
                Type = NotificationType.Overdue,
                Title = "Your borrowed items are overdue",
                Message = $"{s.Items} from {s.Laboratory} should have been returned by {returnLabel}. Please return them as soon as possible ({r.ReferenceNo}).",
                BorrowRequestId = r.Id,
                CreatedAt = nowUtc
            });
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

        await _db.SaveChangesAsync(ct);
        return created;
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

        var lines = await _db.BorrowRequestItems
            .Where(i => ids.Contains(i.BorrowRequestId))
            .OrderBy(i => i.Id)
            .Select(i => new { i.BorrowRequestId, i.Equipment!.Name, i.Quantity })
            .ToListAsync(ct);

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
