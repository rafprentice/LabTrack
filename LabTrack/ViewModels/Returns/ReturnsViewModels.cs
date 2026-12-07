using LabTrack.Models;
using LabTrack.Services.Borrowing;
using LabTrack.ViewModels.Inventory;
using Microsoft.AspNetCore.Routing;

namespace LabTrack.ViewModels.Returns;

/// <summary>Tabs on the Returns &amp; Overdue page.</summary>
public enum ReturnsTab
{
    Overdue,     // borrowed, deadline passed, not returned
    DueTonight,  // borrowed, deadline not reached yet
    Returned     // returned (on time or late)
}

/// <summary>Returned tab only: on time or late.</summary>
public enum ReturnTiming
{
    All,
    OnTime,
    Late
}

/// <summary>Search, filters and page from the query string.</summary>
public class ReturnsQuery
{
    public ReturnsTab Tab { get; set; } = ReturnsTab.Overdue;
    public string? Search { get; set; }
    public int? LaboratoryId { get; set; }
    public BorrowerType? BorrowerType { get; set; }

    /// <summary>Returned tab only: returned on this day (Philippine date, yyyy-MM-dd).</summary>
    public DateOnly? ReturnedOn { get; set; }

    /// <summary>Returned tab only.</summary>
    public ReturnTiming Timing { get; set; } = ReturnTiming.All;

    public int Page { get; set; } = 1;

    public bool HasFilters =>
        !string.IsNullOrWhiteSpace(Search) || LaboratoryId.HasValue || BorrowerType.HasValue
        || (Tab == ReturnsTab.Returned && (ReturnedOn.HasValue || Timing != ReturnTiming.All));

    /// <summary>
    /// Query string for links. Changing the tab starts again at page 1 and drops the
    /// Returned-only filters (returned on, on time / late).
    /// </summary>
    public RouteValueDictionary ToRouteValues(ReturnsTab? tab = null, int? page = null)
    {
        var values = new RouteValueDictionary();
        var target = tab ?? Tab;
        if (target != ReturnsTab.Overdue) values["tab"] = target.ToString();
        if (!string.IsNullOrWhiteSpace(Search)) values["search"] = Search.Trim();
        if (LaboratoryId.HasValue) values["laboratoryId"] = LaboratoryId.Value.ToString();
        if (BorrowerType.HasValue) values["borrowerType"] = BorrowerType.Value.ToString();
        if (target == ReturnsTab.Returned && Tab == ReturnsTab.Returned)
        {
            if (ReturnedOn.HasValue) values["returnedOn"] = ReturnedOn.Value.ToString("yyyy-MM-dd");
            if (Timing != ReturnTiming.All) values["timing"] = Timing.ToString();
        }
        var p = tab.HasValue && tab != Tab ? 1 : (page ?? Page);
        if (p > 1) values["page"] = p.ToString();
        return values;
    }
}

public class ReturnRow
{
    public int Id { get; set; }
    public string ReferenceNo => BorrowRequest.FormatReference(Id);

    public string BorrowerId { get; set; } = string.Empty;
    public string BorrowerName { get; set; } = string.Empty;
    public string? BorrowerCode { get; set; }
    public string? BorrowerEmail { get; set; }
    public BorrowerType BorrowerType { get; set; }

    public string LaboratoryName { get; set; } = string.Empty;

    /// <summary>The Organization in charge of the lab (null = run by the Admin).</summary>
    public string? OrganizationName { get; set; }

    public string? FirstItemName { get; set; }
    public int ItemCount { get; set; }
    public int TotalUnits { get; set; }

    public BorrowRequestStatus SavedStatus { get; set; }
    public DateOnly BorrowDate { get; set; }
    public DateTime DueAtUtc { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public DateTime? ReturnedAt { get; set; }
    public DateTime? ReminderSentAt { get; set; }
    public DateTime? OverdueNoticeSentAt { get; set; }

    // ----- Reminders sent by hand -----
    public int FollowUpCount { get; set; }
    public DateTime? LastFollowUpAt { get; set; }
    public string? LastFollowUpBy { get; set; }
    public FollowUpState FollowUpState { get; set; }
    public DateTime? FollowUpAvailableAtUtc { get; set; }

    public bool ReturnedLate => ReturnRules.IsLateReturn(ReturnedAt, DueAtUtc);
}

public class ReturnsStats
{
    public int DueTonight { get; set; }
    public int DueTonightUnits { get; set; }

    public int Overdue { get; set; }

    /// <summary>Deadline of the request that has been overdue the longest.</summary>
    public DateTime? OldestOverdueDueUtc { get; set; }

    public int ReturnedToday { get; set; }
    public int ReturnedTodayLate { get; set; }

    public int MonthReturns { get; set; }
    public int MonthOnTime { get; set; }
    public string MonthName { get; set; } = string.Empty;
    public int? MonthOnTimePercent => ReturnRules.OnTimePercent(MonthOnTime, MonthReturns);
}

/// <summary>One line of the notification log: what the borrower was told, and by whom.</summary>
public class NoticeLogEntry
{
    public int RequestId { get; set; }
    public string ReferenceNo => BorrowRequest.FormatReference(RequestId);
    public string BorrowerName { get; set; } = string.Empty;
    public NotificationType Type { get; set; }
    public DateTime SentAtUtc { get; set; }

    /// <summary>Null = sent automatically by LabTrack.</summary>
    public string? SenderName { get; set; }
}

public class ReturnsBoardViewModel
{
    public ReturnsQuery Query { get; set; } = new();
    public ReturnsStats Stats { get; set; } = new();
    public Dictionary<ReturnsTab, int> TabCounts { get; set; } = new();
    public PagedResult<ReturnRow> Items { get; set; } = PagedResult<ReturnRow>.Empty(10);
    public IReadOnlyList<SelectOption> Laboratories { get; set; } = [];
    public IReadOnlyList<RepeatLateBorrower> RepeatLate { get; set; } = [];
    public IReadOnlyList<NoticeLogEntry> NoticeLog { get; set; } = [];

    public bool IsAdmin { get; set; }
    public string ReturnTimeLabel { get; set; } = "9:00 PM";
    public string ReminderTimeLabel { get; set; } = "8:00 PM";

    /// <summary>Today's deadline (9:00 PM Philippine time) in UTC.</summary>
    public DateTime TonightDueUtc { get; set; }
    public DateTime NowUtc { get; set; }
    public DateTime NowLocal { get; set; }

    public bool TonightDeadlinePassed => NowUtc > TonightDueUtc;
}

/// <summary>Outcome of "Send reminder".</summary>
public enum FollowUpOutcome
{
    Sent,
    NotFound,
    NotAllowed
}

public sealed record FollowUpResult(FollowUpOutcome Outcome, string Message);
