using LabTrack.Models;
using LabTrack.Services.Borrowing;
using LabTrack.ViewModels.Admin;
using LabTrack.ViewModels.Inventory;
using Microsoft.AspNetCore.Routing;

namespace LabTrack.ViewModels.Borrowing;

/// <summary>Status tab on the Borrow Requests page ("All" = no status filter).</summary>
public enum BorrowTab
{
    All,
    Pending,
    Approved,
    Borrowed,
    Overdue,
    Returned,
    Rejected,
    Cancelled
}

public enum BorrowSort
{
    Newest,
    Oldest,
    BorrowDate
}

/// <summary>Search, filters, sort and page from the query string.</summary>
public class BorrowRequestQuery
{
    public BorrowTab Status { get; set; } = BorrowTab.All;
    public string? Search { get; set; }
    public int? LaboratoryId { get; set; }
    public BorrowerType? BorrowerType { get; set; }

    /// <summary>Only requests for this borrow date (yyyy-MM-dd).</summary>
    public DateOnly? Date { get; set; }

    public BorrowSort Sort { get; set; } = BorrowSort.Newest;
    public int Page { get; set; } = 1;

    public bool HasFilters =>
        !string.IsNullOrWhiteSpace(Search) || LaboratoryId.HasValue || BorrowerType.HasValue || Date.HasValue;

    public RouteValueDictionary ToRouteValues(BorrowTab? status = null, int? page = null)
    {
        var values = new RouteValueDictionary();
        var tab = status ?? Status;
        if (tab != BorrowTab.All) values["status"] = tab.ToString();
        if (!string.IsNullOrWhiteSpace(Search)) values["search"] = Search.Trim();
        if (LaboratoryId.HasValue) values["laboratoryId"] = LaboratoryId.Value.ToString();
        if (BorrowerType.HasValue) values["borrowerType"] = BorrowerType.Value.ToString();
        if (Date.HasValue) values["date"] = Date.Value.ToString("yyyy-MM-dd");
        if (Sort != BorrowSort.Newest) values["sort"] = Sort.ToString();
        // Changing the tab starts again at page 1
        var p = status.HasValue ? 1 : (page ?? Page);
        if (p > 1) values["page"] = p.ToString();
        return values;
    }
}

public class BorrowRequestRow
{
    public int Id { get; set; }
    public string ReferenceNo => BorrowRequest.FormatReference(Id);
    public string BorrowerName { get; set; } = string.Empty;
    public string? BorrowerCode { get; set; }
    public BorrowerType BorrowerType { get; set; }
    public string LaboratoryName { get; set; } = string.Empty;
    public string? FirstItemName { get; set; }
    public int ItemCount { get; set; }
    public int TotalUnits { get; set; }
    public DateOnly BorrowDate { get; set; }
    public DateTime DueAtUtc { get; set; }
    public BorrowRequestStatus SavedStatus { get; set; }
    public BorrowStatus Status { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? ReminderSentAt { get; set; }
}

public class BorrowRequestStats
{
    public int Pending { get; set; }
    public int OutNow { get; set; }
    public int UnitsOut { get; set; }
    public int Overdue { get; set; }
    public int ReturnedToday { get; set; }
    public int DueTonight { get; set; }
}

public class BorrowRequestIndexViewModel
{
    public BorrowRequestQuery Query { get; set; } = new();
    public BorrowRequestStats Stats { get; set; } = new();
    public Dictionary<BorrowTab, int> TabCounts { get; set; } = new();
    public PagedResult<BorrowRequestRow> Items { get; set; } = PagedResult<BorrowRequestRow>.Empty(10);
    public IReadOnlyList<SelectOption> Laboratories { get; set; } = [];
    public bool IsAdmin { get; set; }
    public string ReturnTimeLabel { get; set; } = "9:00 PM";
    public DateTime NowLocal { get; set; }
}

public class BorrowRequestLine
{
    /// <summary>The BorrowRequestItem id (used by the "record return" form).</summary>
    public int ItemId { get; set; }
    public int EquipmentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Brand { get; set; }
    public string? Model { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string? PhotoPath { get; set; }
    public int Quantity { get; set; }

    // What came back so far (filled for every request; see ReturnCheckRules.Outcome for old ones)
    public int ReturnedQuantity { get; set; }
    public int DamagedQuantity { get; set; }
    public int MissingQuantity { get; set; }
    public int Outstanding { get; set; }

    public string BrandModel => string.Join(" ", new[] { Brand, Model }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

/// <summary>A problem the borrower reported ("the probe is loose").</summary>
public sealed record ProblemView(DateTime AtUtc, string? ItemName, string Message);

/// <summary>One "items came back" entry recorded by the lab.</summary>
public sealed record ReturnRecordView(DateTime AtUtc, string? ByName, int Good, int Damaged, int Missing, string Summary, string? Note);

/// <summary>One step in the request's history, oldest first.</summary>
public sealed record TimelineStep(string Title, string? Detail, DateTime AtLocal, string Icon, string Tone);

/// <summary>An overdue reminder sent by hand (Returns &amp; Overdue). SenderName null = unknown/deleted account.</summary>
public sealed record FollowUpEntry(DateTime SentAtUtc, string? SenderName);

public class BorrowRequestDetailsViewModel
{
    public int Id { get; set; }

    /// <summary>
    /// The logged-in user handles this laboratory (its organization, or the Admin for a lab without one),
    /// so the page shows Approve / Reject / Picked up / Returned.
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>Who manages the laboratory (null = the Admin).</summary>
    public string? LaboratoryOrganizationId { get; set; }
    public string ReferenceNo => BorrowRequest.FormatReference(Id);

    public string BorrowerName { get; set; } = string.Empty;
    public string? BorrowerEmail { get; set; }
    public string? BorrowerCode { get; set; }
    public string? BorrowerPhone { get; set; }
    public string? BorrowerCourse { get; set; }
    public BorrowerType BorrowerType { get; set; }

    public int LaboratoryId { get; set; }
    public string LaboratoryName { get; set; } = string.Empty;
    public string LaboratoryCode { get; set; } = string.Empty;
    public string? LaboratoryLocation { get; set; }
    public string? OrganizationName { get; set; }

    public string Purpose { get; set; } = string.Empty;
    public DateOnly BorrowDate { get; set; }
    public DateTime DueAtUtc { get; set; }
    public BorrowRequestStatus SavedStatus { get; set; }
    public BorrowStatus Status { get; set; }

    /// <summary>The code the student shows at pick-up (only shown to the student).</summary>
    public string? PickUpCode { get; set; }

    /// <summary>Each time the lab recorded items coming back, oldest first.</summary>
    public IReadOnlyList<ReturnRecordView> Returns { get; set; } = [];

    /// <summary>Problems the borrower reported while the items were out, oldest first.</summary>
    public IReadOnlyList<ProblemView> Problems { get; set; } = [];

    public int OutstandingUnits => Items.Sum(i => i.Outstanding);
    public bool PartlyReturned => SavedStatus == BorrowRequestStatus.Borrowed && Returns.Count > 0;

    public DateTime RequestedAt { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecidedByName { get; set; }
    public string? DecisionNote { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public DateTime? ReturnedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public DateTime? ReminderSentAt { get; set; }
    public DateTime? OverdueNoticeSentAt { get; set; }

    public IReadOnlyList<BorrowRequestLine> Items { get; set; } = [];

    /// <summary>Overdue reminders sent by hand, oldest first.</summary>
    public IReadOnlyList<FollowUpEntry> FollowUps { get; set; } = [];
    public FollowUpState FollowUpState { get; set; }
    public DateTime? FollowUpAvailableAtUtc { get; set; }

    public IReadOnlyList<TimelineStep> Timeline { get; set; } = [];
    public string ReturnTimeLabel { get; set; } = "9:00 PM";
    public DateTime NowLocal { get; set; }

    public int TotalUnits => Items.Sum(i => i.Quantity);
}

/// <summary>One request on the lab's Today page.</summary>
public sealed record TodayCard(
    int Id, string Borrower, string? BorrowerCode, string Laboratory, string ItemsText, int Units, string Purpose,
    DateTime RequestedAtUtc, DateTime? ApprovedAtUtc, DateTime DueAtUtc, bool NeedsCode, bool PartlyReturned, int Problems = 0)
{
    public string ReferenceNo => BorrowRequest.FormatReference(Id);
}

/// <summary>/BorrowRequests/Today: the day's work for the laboratories this user handles.</summary>
public class LabTodayViewModel
{
    /// <summary>Laboratories this user handles (its organization's, or the Admin's labs without one).</summary>
    public IReadOnlyList<LabOption> Labs { get; set; } = [];
    public int? LabId { get; set; }

    public IReadOnlyList<TodayCard> ToApprove { get; set; } = [];
    public IReadOnlyList<TodayCard> ToHandOut { get; set; } = [];
    public IReadOnlyList<TodayCard> OutNow { get; set; } = [];
    public IReadOnlyList<TodayCard> Overdue { get; set; } = [];
    public int ReturnedToday { get; set; }

    /// <summary>Laboratories (of this user's) closed today, with why: no new requests come in.</summary>
    public IReadOnlyList<(string Laboratory, string Reason)> ClosedToday { get; set; } = [];

    public DateTime NowLocal { get; set; }
    public DateTime NowUtc { get; set; }
    public string ReturnTimeLabel { get; set; } = "9:00 PM";
    public bool RequestsOpen { get; set; }
    public string LiveStamp { get; set; } = string.Empty;
}

/// <summary>A laboratory in the Today filter.</summary>
public sealed record LabOption(int Id, string Name);

/// <summary>The printable borrow slip (the student's copy or the lab's copy).</summary>
public sealed class BorrowSlipViewModel
{
    public required BorrowRequestDetailsViewModel Request { get; init; }

    /// <summary>The borrower's copy (may show the pick-up code) or the lab's copy (never does).</summary>
    public bool ForBorrower { get; init; }
    public bool ShowCode { get; init; }
    public required string BackUrl { get; init; }
}
