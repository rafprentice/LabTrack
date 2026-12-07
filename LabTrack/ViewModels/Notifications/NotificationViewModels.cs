using LabTrack.Models;

namespace LabTrack.ViewModels.Notifications;

/// <summary>One notification under the bell or on the Notifications page.</summary>
public sealed record NotificationItem(
    int Id,
    NotificationType Type,
    string Title,
    string Message,
    DateTime AtLocal,
    bool IsRead,
    string? Link);

/// <summary>The bell in the top bar: unread count and the latest few.</summary>
public class NotificationBellViewModel
{
    public const int Shown = 8;

    public int Unread { get; set; }
    public int Total { get; set; }
    public IReadOnlyList<NotificationItem> Latest { get; set; } = [];
    public DateTime NowLocal { get; set; }
}

public enum NotificationFilter
{
    All,
    Unread
}

/// <summary>/Notifications?filter=Unread&amp;page=2</summary>
public class NotificationsQuery
{
    public NotificationFilter Filter { get; set; } = NotificationFilter.All;
    public int Page { get; set; } = 1;
}

public class NotificationsPageViewModel
{
    public NotificationsQuery Query { get; set; } = new();
    public int Unread { get; set; }
    public int Total { get; set; }
    public PagedResult<NotificationItem> Items { get; set; } = PagedResult<NotificationItem>.Empty(15);
    public DateTime NowLocal { get; set; }
}
