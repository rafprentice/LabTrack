using System.ComponentModel.DataAnnotations;

namespace LabTrack.Models;

/// <summary>
/// A request to borrow equipment from ONE laboratory for ONE day.
/// Everything must be returned by the lab's return time (9:00 PM) on the borrow date.
/// </summary>
public class BorrowRequest
{
    public int Id { get; set; }

    /// <summary>Shown to users, e.g. "BR-00012". Calculated from Id, not stored.</summary>
    public string ReferenceNo => FormatReference(Id);

    public string BorrowerId { get; set; } = string.Empty;
    public ApplicationUser? Borrower { get; set; }

    /// <summary>Student or Organization, saved when the request is made.</summary>
    public BorrowerType BorrowerType { get; set; }

    /// <summary>The single laboratory that lends the items and approves the request.</summary>
    public int LaboratoryId { get; set; }
    public Laboratory? Laboratory { get; set; }

    [Required, MaxLength(300)]
    public string Purpose { get; set; } = string.Empty;

    /// <summary>The day the items are picked up and returned (Philippine date).</summary>
    public DateOnly BorrowDate { get; set; }

    /// <summary>Return deadline in UTC: BorrowDate at 9:00 PM Philippine time.</summary>
    public DateTime DueAtUtc { get; set; }

    public BorrowRequestStatus Status { get; set; } = BorrowRequestStatus.Pending;

    // ----- What happened, and when (all UTC) -----
    public DateTime RequestedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public DateTime? DecidedAt { get; set; }
    public string? DecidedById { get; set; }
    public ApplicationUser? DecidedBy { get; set; }

    /// <summary>
    /// Reason given when a request is rejected, or when an approval is cancelled by the lab;
    /// "Not picked up by 9:00 PM" when an approval expired.
    /// </summary>
    [MaxLength(300)]
    public string? DecisionNote { get; set; }

    /// <summary>Code the student shows at pick-up (made when the request is approved).</summary>
    [MaxLength(6)]
    public string? PickUpCode { get; set; }

    public DateTime? ReleasedAt { get; set; }
    public DateTime? ReturnedAt { get; set; }
    public DateTime? CancelledAt { get; set; }

    /// <summary>When the "return before 9 PM" reminder was sent (null = not yet).</summary>
    public DateTime? ReminderSentAt { get; set; }

    /// <summary>When the overdue notice was sent (null = not yet).</summary>
    public DateTime? OverdueNoticeSentAt { get; set; }

    public ICollection<BorrowRequestItem> Items { get; set; } = new List<BorrowRequestItem>();

    /// <summary>Each time the lab recorded items coming back (one for a full return, several for a return in parts).</summary>
    public ICollection<ReturnRecord> ReturnRecords { get; set; } = new List<ReturnRecord>();

    public static string FormatReference(int id) => $"BR-{id:D5}";
}

/// <summary>
/// Saved status. "Overdue" is not saved: a Borrowed request becomes overdue
/// automatically once its deadline passes (see BorrowRules.DisplayStatus).
/// </summary>
public enum BorrowRequestStatus
{
    Pending,   // waiting for the lab to approve
    Approved,  // approved, not picked up yet
    Rejected,
    Cancelled, // cancelled by the borrower or the lab, or the approval expired (see DecisionNote)
    Borrowed,  // items handed over
    Returned
}

public enum BorrowerType
{
    Student,
    Organization
}
