using System.ComponentModel.DataAnnotations;

namespace LabTrack.Models;

/// <summary>
/// An in-app message for one user, e.g. "Return the Digital Multimeter before 9:00 PM".
/// The Admin and organizations see theirs under the bell icon; students will see theirs in their portal.
/// </summary>
public class Notification
{
    public int Id { get; set; }

    /// <summary>Who receives it.</summary>
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    public NotificationType Type { get; set; }

    [Required, MaxLength(120)]
    public string Title { get; set; } = string.Empty;

    [Required, MaxLength(500)]
    public string Message { get; set; } = string.Empty;

    /// <summary>The request it is about, if any (link target).</summary>
    public int? BorrowRequestId { get; set; }
    public BorrowRequest? BorrowRequest { get; set; }

    /// <summary>
    /// Who sent it by hand (the Admin or the lab's Organization, from Returns &amp; Overdue),
    /// or who did the thing an Admin alert is about. Null = sent automatically by LabTrack.
    /// </summary>
    public string? SenderId { get; set; }
    public ApplicationUser? Sender { get; set; }

    /// <summary>
    /// Page to open when the notification is clicked, e.g. "/Users/Details/abc" or "/Equipment/Details/5".
    /// Null = the borrow request's page (if any), otherwise the Notifications page.
    /// </summary>
    [MaxLength(300)]
    public string? Link { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Null until the user opens it.</summary>
    public DateTime? ReadAt { get; set; }
}

public enum NotificationType
{
    ReturnDeadline,  // sent when items are picked up: "return before 9:00 PM today"
    ReturnReminder,  // sent before the deadline if not yet returned
    Overdue,         // sent once the deadline passes
    RequestUpdate,   // approved, rejected, etc.
    OverdueFollowUp, // extra reminder sent by hand from Returns & Overdue (at most once an hour)
    AccountUpdate,   // the Admin approved the account, etc.

    // ---- Admin alerts (sent to every Admin except the one who did it) ----
    NewAccount,       // a student signed up, or an organization signed up and waits for approval
    AccountChange,    // an account was approved, rejected, deactivated, reactivated or edited, or its password reset
    EquipmentChange,  // equipment added, edited or deleted
    LaboratoryChange, // laboratory added, edited or deleted
    ReminderSent,     // a laboratory sent an overdue borrower a reminder
    RequestDecision,  // a laboratory approved or rejected a borrow request

    // ---- to the laboratory (its organization, or the Admin for labs without one) ----
    NewRequest,       // a student asked to borrow, changed or cancelled a request
    PickUpPending,    // 8:30 PM: an approved request is still not picked up
    ProblemReported   // a borrower reported a problem with borrowed equipment
}
