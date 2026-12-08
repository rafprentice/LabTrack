using LabTrack.Models;
using LabTrack.ViewModels.Admin;
using LabTrack.ViewModels.Notifications;

namespace LabTrack.ViewModels.Students;

/// <summary>Something the student has out right now (Borrowed), with its deadline.</summary>
public sealed record StudentLoan(
    int Id, string Laboratory, string? LaboratoryLocation, IReadOnlyList<(string Name, int Quantity)> Items, int Units,
    DateTime? PickedUpLocal, DateTime DueAtUtc, bool IsOverdue)
{
    public string ReferenceNo => BorrowRequest.FormatReference(Id);
}

/// <summary>One of the student's requests in a list.</summary>
public sealed record StudentRequestRow(
    int Id, string Laboratory, string ItemsText, int Units, DateOnly BorrowDate, DateTime RequestedLocal,
    BorrowStatus Status, string ResultText, string ResultTone, string Purpose)
{
    public string ReferenceNo => BorrowRequest.FormatReference(Id);
}

public class StudentDashboardViewModel
{
    public string FirstName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? StudentId { get; set; }
    public string? Course { get; set; }
    public string? YearLevel { get; set; }

    public DateTime NowLocal { get; set; }
    public DateTime NowUtc { get; set; }
    public string ReturnTimeLabel { get; set; } = "9:00 PM";
    public string ReminderTimeLabel { get; set; } = "8:00 PM";

    /// <summary>Items out now: overdue first, then by deadline.</summary>
    public IReadOnlyList<StudentLoan> OutNow { get; set; } = [];
    public int OverdueCount => OutNow.Count(l => l.IsOverdue);
    public int UnitsOut => OutNow.Sum(l => l.Units);

    public int Pending { get; set; }
    public int ReadyToPickUp => PickUps.Count;

    /// <summary>Approved for today, not picked up yet (before the return time).</summary>
    public IReadOnlyList<PickUpCard> PickUps { get; set; } = [];

    /// <summary>Why "Request Equipment" is closed right now (overdue items, after 9:00 PM). Null = open.</summary>
    public string? RequestBlockedReason { get; set; }

    /// <summary>This semester (by borrow date).</summary>
    public string TermLabel { get; set; } = string.Empty;
    public int TermRequests { get; set; }
    public int TermUnits { get; set; }

    /// <summary>All time.</summary>
    public int Returned { get; set; }
    public int ReturnedOnTime { get; set; }
    public int? OnTimePercent { get; set; }
    public int TotalRequests { get; set; }

    public IReadOnlyList<StudentRequestRow> Recent { get; set; } = [];
    public NotificationBellViewModel Notifications { get; set; } = new();
}

public enum StudentRequestTab
{
    All,
    Active,    // pending, approved, borrowed (incl. overdue)
    Returned,
    Closed     // rejected or cancelled
}

/// <summary>/Student/Requests?tab=Returned&amp;search=multimeter&amp;page=2</summary>
public class StudentRequestsQuery
{
    public StudentRequestTab Tab { get; set; } = StudentRequestTab.All;
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
}

public class StudentRequestsViewModel
{
    public StudentRequestsQuery Query { get; set; } = new();
    public IReadOnlyDictionary<StudentRequestTab, int> TabCounts { get; set; } = new Dictionary<StudentRequestTab, int>();
    public PagedResult<StudentRequestRow> Items { get; set; } = PagedResult<StudentRequestRow>.Empty(10);
    public string ReturnTimeLabel { get; set; } = "9:00 PM";
    public DateTime NowLocal { get; set; }
}
