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
    public int EquipmentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Brand { get; set; }
    public string? Model { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string? PhotoPath { get; set; }
    public int Quantity { get; set; }

    public string BrandModel => string.Join(" ", new[] { Brand, Model }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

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
