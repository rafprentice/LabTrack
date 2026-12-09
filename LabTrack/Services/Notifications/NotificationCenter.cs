using LabTrack.Data;
using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.ViewModels;
using LabTrack.ViewModels.Notifications;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Services.Notifications;

/// <summary>
/// The logged-in user's own notifications: the bell, the Notifications page, opening and marking as read.
/// <c>forStudent</c>: a borrow request opens in the Student portal instead of the Admin / lab pages.
/// </summary>
public interface INotificationCenter
{
    Task<NotificationBellViewModel> GetBellAsync(string userId, bool forStudent = false, int take = NotificationBellViewModel.Shown, CancellationToken ct = default);
    Task<NotificationsPageViewModel> GetPageAsync(string userId, NotificationsQuery query, bool forStudent = false, CancellationToken ct = default);

    /// <summary>Marks it as read. Found = false when it isn't this user's; Link = the page to open (null = none).</summary>
    Task<(bool Found, string? Link)> OpenAsync(string userId, int id, bool forStudent = false, CancellationToken ct = default);

    /// <summary>Marks every unread notification as read; returns how many.</summary>
    Task<int> MarkAllReadAsync(string userId, CancellationToken ct = default);
}

public class NotificationCenter : INotificationCenter
{
    public const int PageSize = 15;

    private readonly ApplicationDbContext _db;
    private readonly TimeProvider _clock;

    public NotificationCenter(ApplicationDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    private IQueryable<Notification> Mine(string userId) => _db.Notifications.Where(n => n.UserId == userId);

    private static IQueryable<NotificationItemRow> Rows(IQueryable<Notification> q) =>
        q.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
         .Select(n => new NotificationItemRow(n.Id, n.Type, n.Title, n.Message, n.CreatedAt, n.ReadAt != null, n.Link, n.BorrowRequestId));

    private sealed record NotificationItemRow(int Id, NotificationType Type, string Title, string Message, DateTime CreatedAt, bool IsRead, string? Link, int? RequestId)
    {
        public NotificationItem ToItem(bool forStudent) =>
            new(Id, Type, Title, Message, LocalTime.FromUtc(CreatedAt), IsRead, NotificationLinks.Resolve(Link, RequestId, forStudent));
    }

    public async Task<NotificationBellViewModel> GetBellAsync(string userId, bool forStudent = false, int take = NotificationBellViewModel.Shown,
                                                              CancellationToken ct = default)
    {
        var latest = await Rows(Mine(userId)).Take(take).ToListAsync(ct);
        return new NotificationBellViewModel
        {
            Unread = await Mine(userId).CountAsync(n => n.ReadAt == null, ct),
            Total = await Mine(userId).CountAsync(ct),
            Latest = latest.Select(r => r.ToItem(forStudent)).ToList(),
            NowLocal = LocalTime.Now(_clock)
        };
    }

    public async Task<NotificationsPageViewModel> GetPageAsync(string userId, NotificationsQuery query, bool forStudent = false, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(query.Filter)) query.Filter = NotificationFilter.All;

        var q = query.Filter == NotificationFilter.Unread ? Mine(userId).Where(n => n.ReadAt == null) : Mine(userId);
        var count = await q.CountAsync(ct);
        var pages = Math.Max(1, (int)Math.Ceiling(count / (double)PageSize));
        query.Page = Math.Clamp(query.Page, 1, pages);

        var rows = await Rows(q).Skip((query.Page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new NotificationsPageViewModel
        {
            Query = query,
            Unread = await Mine(userId).CountAsync(n => n.ReadAt == null, ct),
            Total = await Mine(userId).CountAsync(ct),
            Items = new PagedResult<NotificationItem>
            {
                Items = rows.Select(r => r.ToItem(forStudent)).ToList(),
                Page = query.Page,
                PageSize = PageSize,
                TotalCount = count
            },
            NowLocal = LocalTime.Now(_clock)
        };
    }

    public async Task<(bool Found, string? Link)> OpenAsync(string userId, int id, bool forStudent = false, CancellationToken ct = default)
    {
        var note = await Mine(userId).FirstOrDefaultAsync(n => n.Id == id, ct);
        if (note is null) return (false, null);

        if (note.ReadAt is null)
        {
            note.ReadAt = _clock.GetUtcNow().UtcDateTime;
            await _db.SaveChangesAsync(ct);
        }
        return (true, NotificationLinks.Resolve(note.Link, note.BorrowRequestId, forStudent));
    }

    public async Task<int> MarkAllReadAsync(string userId, CancellationToken ct = default)
    {
        var unread = await Mine(userId).Where(n => n.ReadAt == null).ToListAsync(ct);
        if (unread.Count == 0) return 0;

        var now = _clock.GetUtcNow().UtcDateTime;
        foreach (var n in unread) n.ReadAt = now;
        await _db.SaveChangesAsync(ct);
        return unread.Count;
    }
}

/// <summary>Where a notification leads, and how it looks (no database code, unit tested).</summary>
public static class NotificationLinks
{
    /// <summary>
    /// The saved link if it is a page of this app ("/..."), otherwise the borrow request's page
    /// (in the Student portal for a student), otherwise null.
    /// "//other.site" and "/\other.site" are refused: browsers treat them as other websites.
    /// </summary>
    public static string? Resolve(string? link, int? borrowRequestId, bool forStudent = false)
    {
        if (IsLocal(link)) return link;
        if (borrowRequestId is not int id) return null;
        return forStudent ? $"/Student/Requests/{id}" : $"/BorrowRequests/Details/{id}";
    }

    public static bool IsLocal(string? link) =>
        !string.IsNullOrEmpty(link) && link[0] == '/' && (link.Length == 1 || (link[1] != '/' && link[1] != '\\'));

    /// <summary>Icon name and colors for each kind of notification.</summary>
    public static (string Icon, string Tone) Look(NotificationType type) => type switch
    {
        NotificationType.ReturnDeadline => ("clock", "blue"),
        NotificationType.ReturnReminder => ("alarm", "amber"),
        NotificationType.Overdue => ("alert-triangle", "rose"),
        NotificationType.RequestUpdate => ("clipboard", "blue"),
        NotificationType.OverdueFollowUp => ("send", "amber"),
        NotificationType.AccountUpdate => ("badge-check", "emerald"),
        NotificationType.NewAccount => ("user-plus", "blue"),
        NotificationType.AccountChange => ("users", "slate"),
        NotificationType.EquipmentChange => ("package", "blue"),
        NotificationType.LaboratoryChange => ("building", "blue"),
        NotificationType.ReminderSent => ("send", "amber"),
        NotificationType.RequestDecision => ("badge-check", "emerald"),
        NotificationType.NewRequest => ("inbox", "blue"),
        NotificationType.PickUpPending => ("shopping-bag", "amber"),
        NotificationType.ProblemReported => ("alert-triangle", "amber"),
        _ => ("bell", "slate")
    };
}
