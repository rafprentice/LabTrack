using LabTrack.Models;

namespace LabTrack.Services.Borrowing;

/// <summary>Where a request stands for a hand-sent overdue reminder.</summary>
public enum FollowUpState
{
    /// <summary>Not overdue (still within the deadline, returned, or never picked up).</summary>
    NotOverdue,

    /// <summary>Overdue, but LabTrack's automatic overdue notice hasn't gone out yet (it does within a minute).</summary>
    WaitingForAutomaticNotice,

    /// <summary>The borrower was told less than an hour ago.</summary>
    CoolingDown,

    /// <summary>A reminder can be sent now.</summary>
    Available
}

/// <summary>A request that was returned late, or is overdue right now (input for the repeat-late list).</summary>
public sealed record LateEvent(
    int RequestId, string BorrowerId, string BorrowerName, string? BorrowerCode, BorrowerType BorrowerType,
    DateTime DueAtUtc, bool StillOut);

/// <summary>A borrower who was late at least twice in the period.</summary>
public sealed record RepeatLateBorrower(
    string BorrowerId, string Name, string? Code, BorrowerType Type,
    int LateCount, DateTime LastLateDueUtc, bool CurrentlyOverdue, int LatestRequestId);

/// <summary>Rules for the Returns &amp; Overdue page. No database code, so they are easy to unit test.</summary>
public static class ReturnRules
{
    /// <summary>The borrower is reminded by hand at most once an hour per request.</summary>
    public static readonly TimeSpan FollowUpCooldown = TimeSpan.FromHours(1);

    /// <summary>"Repeat late borrowers": late at least this many times...</summary>
    public const int RepeatLateMinimum = 2;

    /// <summary>...within this many days.</summary>
    public const int RepeatLateWindowDays = 90;

    /// <summary>Returned after the deadline. Returning exactly at 9:00 PM is on time.</summary>
    public static bool IsLateReturn(DateTime? returnedAtUtc, DateTime dueAtUtc) =>
        returnedAtUtc is DateTime returned && returned > dueAtUtc;

    /// <summary>
    /// Can someone send an overdue reminder now, and if not, from when?
    /// The automatic overdue notice goes first; after that, one reminder per hour
    /// counted from the last time the borrower was told (automatic notice or reminder).
    /// </summary>
    public static (FollowUpState State, DateTime? AvailableAtUtc) FollowUp(
        BorrowRequestStatus status, DateTime dueAtUtc, DateTime? overdueNoticeSentAt, DateTime? lastFollowUpAt, DateTime nowUtc)
    {
        if (!BorrowRules.IsOverdue(status, dueAtUtc, nowUtc))
            return (FollowUpState.NotOverdue, null);

        if (overdueNoticeSentAt is not DateTime notice)
            return (FollowUpState.WaitingForAutomaticNotice, null);

        var lastContact = lastFollowUpAt is DateTime f && f > notice ? f : notice;
        var next = lastContact + FollowUpCooldown;
        return nowUtc >= next ? (FollowUpState.Available, next) : (FollowUpState.CoolingDown, next);
    }

    /// <summary>On-time returns as a whole percent (11 of 12 -> 92). Null when there were no returns.</summary>
    public static int? OnTimePercent(int onTime, int total) =>
        total <= 0 ? null : (int)Math.Round(onTime * 100.0 / total, MidpointRounding.AwayFromZero);

    /// <summary>"2 h 15 min left", or "Due now" once the deadline is reached.</summary>
    public static string TimeLeft(DateTime dueAtUtc, DateTime nowUtc) =>
        dueAtUtc <= nowUtc ? "Due now" : $"{BorrowTimeline.LateBy(dueAtUtc - nowUtc)} left";

    /// <summary>"Digital Multimeter ×3", "... and 1 more item", "... and 2 more items".</summary>
    public static string DescribeItems(IReadOnlyList<(string Name, int Quantity)> lines)
    {
        if (lines.Count == 0) return "your items";
        var first = $"{lines[0].Name} ×{lines[0].Quantity}";
        if (lines.Count == 1) return first;
        var more = lines.Count - 1;
        return $"{first} and {more} more {(more == 1 ? "item" : "items")}";
    }

    /// <summary>
    /// Borrowers late at least <paramref name="minimum"/> times, most late first
    /// (ties: most recent first), at most <paramref name="take"/> of them.
    /// </summary>
    public static IReadOnlyList<RepeatLateBorrower> RepeatLateBorrowers(IEnumerable<LateEvent> events, int minimum = RepeatLateMinimum, int take = 5) =>
        events
            .GroupBy(e => e.BorrowerId)
            .Where(g => g.Count() >= minimum)
            .Select(g =>
            {
                var latest = g.OrderByDescending(e => e.DueAtUtc).ThenByDescending(e => e.RequestId).First();
                return new RepeatLateBorrower(g.Key, latest.BorrowerName, latest.BorrowerCode, latest.BorrowerType,
                    g.Count(), latest.DueAtUtc, g.Any(e => e.StillOut), latest.RequestId);
            })
            .OrderByDescending(b => b.LateCount)
            .ThenByDescending(b => b.LastLateDueUtc)
            .Take(take)
            .ToList();
}
