using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.ViewModels.Admin;

namespace LabTrack.Services.Borrowing;

/// <summary>
/// Borrowing settings. Defaults: return by 9:00 PM, reminder 60 minutes before.
/// To change them, add to appsettings.json:
///   "Borrowing": { "ReturnTime": "21:00", "ReminderMinutesBefore": 60 }
/// </summary>
public class BorrowingOptions
{
    public const string Section = "Borrowing";

    /// <summary>Daily return deadline, Philippine time (24-hour "HH:mm").</summary>
    public string ReturnTime { get; set; } = "21:00";

    /// <summary>How long before the deadline the reminder is sent.</summary>
    public int ReminderMinutesBefore { get; set; } = 60;

    /// <summary>How long before the deadline the laboratory hears about approved requests nobody picked up yet.</summary>
    public int PickUpNoticeMinutesBefore { get; set; } = 30;

    public TimeOnly ReturnTimeOfDay =>
        TimeOnly.TryParse(ReturnTime, System.Globalization.CultureInfo.InvariantCulture, out var t) ? t : new TimeOnly(21, 0);
}

/// <summary>Borrowing rules. No database code, so they are easy to unit test.</summary>
public static class BorrowRules
{
    /// <summary>Return deadline in UTC for a borrow date: that date at the return time, Philippine time.</summary>
    public static DateTime DueAtUtc(DateOnly borrowDate, TimeOnly returnTime) =>
        LocalTime.ToUtc(borrowDate.ToDateTime(returnTime));

    /// <summary>A borrowed request whose deadline has passed is overdue.</summary>
    public static bool IsOverdue(BorrowRequestStatus status, DateTime dueAtUtc, DateTime nowUtc) =>
        status == BorrowRequestStatus.Borrowed && nowUtc > dueAtUtc;

    /// <summary>Status to show: the saved status, except Borrowed becomes Overdue after the deadline.</summary>
    public static BorrowStatus DisplayStatus(BorrowRequestStatus status, DateTime dueAtUtc, DateTime nowUtc) => status switch
    {
        BorrowRequestStatus.Pending => BorrowStatus.Pending,
        BorrowRequestStatus.Approved => BorrowStatus.Approved,
        BorrowRequestStatus.Rejected => BorrowStatus.Rejected,
        BorrowRequestStatus.Cancelled => BorrowStatus.Cancelled,
        BorrowRequestStatus.Returned => BorrowStatus.Returned,
        _ => nowUtc > dueAtUtc ? BorrowStatus.Overdue : BorrowStatus.Borrowed
    };

    /// <summary>
    /// Should the "return before 9 PM" reminder go out now?
    /// Only for items still out, once, starting X minutes before the deadline and not after it.
    /// </summary>
    public static bool ReminderDue(BorrowRequestStatus status, DateTime dueAtUtc, DateTime? reminderSentAt,
                                   DateTime nowUtc, int minutesBefore) =>
        status == BorrowRequestStatus.Borrowed
        && reminderSentAt is null
        && nowUtc >= dueAtUtc.AddMinutes(-minutesBefore)
        && nowUtc <= dueAtUtc;

    /// <summary>Should the overdue notice go out now? Once, after the deadline, for items still out.</summary>
    public static bool OverdueNoticeDue(BorrowRequestStatus status, DateTime dueAtUtc, DateTime? overdueNoticeSentAt, DateTime nowUtc) =>
        IsOverdue(status, dueAtUtc, nowUtc) && overdueNoticeSentAt is null;

    /// <summary>Allowed status changes (used by the lab and student pages).</summary>
    public static bool CanChange(BorrowRequestStatus from, BorrowRequestStatus to) => (from, to) switch
    {
        (BorrowRequestStatus.Pending, BorrowRequestStatus.Approved) => true,
        (BorrowRequestStatus.Pending, BorrowRequestStatus.Rejected) => true,
        (BorrowRequestStatus.Pending, BorrowRequestStatus.Cancelled) => true,
        (BorrowRequestStatus.Approved, BorrowRequestStatus.Cancelled) => true,
        (BorrowRequestStatus.Approved, BorrowRequestStatus.Borrowed) => true,
        (BorrowRequestStatus.Borrowed, BorrowRequestStatus.Returned) => true,
        _ => false
    };

    /// <summary>"9:00 PM" for display.</summary>
    public static string FormatTime(TimeOnly time) =>
        time.ToString("h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
}
