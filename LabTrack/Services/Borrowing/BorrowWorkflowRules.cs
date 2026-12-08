using LabTrack.Models;
using LabTrack.Services.Accounts;
using LabTrack.Services.Inventory;

namespace LabTrack.Services.Borrowing;

/// <summary>One line of a request being made: the equipment, how many, and how many can be requested now.</summary>
public sealed record CartLine(int EquipmentId, string Name, int Quantity, int Requestable, EquipmentCondition Condition);

/// <summary>
/// Rules for making and handling borrow requests (no database code, unit tested).
/// Students request for today only, from one laboratory, until the return time (9:00 PM).
/// The laboratory's organization approves, records the pick-up and the return; the Admin does it for labs with no organization.
/// </summary>
public static class BorrowWorkflowRules
{
    public const int MaxUnitsPerItem = 5;
    public const int MaxItemsPerRequest = 10;
    public const int PurposeMaxLength = 300;
    public const int NoteMaxLength = 300;

    /// <summary>"Only 2 left today" shows at this many units or fewer.</summary>
    public const int LowStockAt = 2;

    /// <summary>Requests that expire long after their day (e.g. the first run after a holiday) are closed without a notification.</summary>
    public static readonly TimeSpan ExpiredNoticeWindow = TimeSpan.FromHours(24);

    /// <summary>Start of the note saved on a request that expired because nobody picked it up.</summary>
    public const string ExpiredNotePrefix = "Not picked up by";

    /// <summary>Damaged or under-maintenance equipment can't be requested ("Needs Repair" still can).</summary>
    public static bool IsLendable(EquipmentCondition condition) =>
        condition is EquipmentCondition.Good or EquipmentCondition.NeedsRepair;

    /// <summary>
    /// Units that can still be requested today: on the shelf, minus units approved for today and not yet picked up.
    /// Zero for equipment that can't be lent.
    /// </summary>
    public static int Requestable(int available, int reservedToday, EquipmentCondition condition) =>
        IsLendable(condition) ? Math.Max(0, available - reservedToday) : 0;

    /// <summary>1 or 2 left: worth a warning on the item.</summary>
    public static bool IsLowStock(int requestable) => requestable > 0 && requestable <= LowStockAt;

    /// <summary>The most a student can pick for one item: the stock, but never more than 5.</summary>
    public static int MaxFor(int requestable) => Math.Clamp(requestable, 0, MaxUnitsPerItem);

    /// <summary>Requests for today are taken until the return time (9:00 PM).</summary>
    public static bool IsOpen(DateTime nowLocal, TimeOnly returnTime) => TimeOnly.FromDateTime(nowLocal) < returnTime;

    /// <summary>
    /// Checks a request before it is sent: a purpose, 1 to 10 items, 1 to 5 units each, and no more than can be requested.
    /// Lines with quantity 0 are ignored (the student didn't pick them).
    /// </summary>
    public static List<FieldError> Validate(IReadOnlyList<CartLine> lines, string? purpose)
    {
        var errors = new List<FieldError>();
        var picked = lines.Where(l => l.Quantity != 0).ToList();

        if (picked.Count == 0)
            errors.Add(new("", "Choose at least one item and how many you need."));
        else if (picked.Count > MaxItemsPerRequest)
            errors.Add(new("", $"Choose at most {MaxItemsPerRequest} different items in one request."));

        foreach (var l in picked)
        {
            if (l.Quantity < 0)
                errors.Add(new($"Qty[{l.EquipmentId}]", $"{l.Name}: choose how many you need."));
            else if (!IsLendable(l.Condition))
                errors.Add(new($"Qty[{l.EquipmentId}]", $"{l.Name} is {EquipmentRules.Label(l.Condition).ToLowerInvariant()} and can't be borrowed."));
            else if (l.Requestable <= 0)
                errors.Add(new($"Qty[{l.EquipmentId}]", $"{l.Name} has none left to borrow today."));
            else if (l.Quantity > MaxUnitsPerItem)
                errors.Add(new($"Qty[{l.EquipmentId}]", $"{l.Name}: you can borrow at most {MaxUnitsPerItem} units of one item."));
            else if (l.Quantity > l.Requestable)
                errors.Add(new($"Qty[{l.EquipmentId}]", $"{l.Name}: only {l.Requestable} left to borrow today."));
        }

        var p = purpose?.Trim() ?? "";
        if (p.Length == 0)
            errors.Add(new("Purpose", "Tell the laboratory what the items are for."));
        else if (p.Length > PurposeMaxLength)
            errors.Add(new("Purpose", $"Use {PurposeMaxLength} characters or fewer."));

        return errors;
    }

    /// <summary>Who handles a laboratory's requests: its organization, or the Admin when it has none.</summary>
    public static bool CanManage(string? labOrganizationId, string userId, bool isAdmin) =>
        labOrganizationId is null ? isAdmin : labOrganizationId == userId;

    /// <summary>Approve: still pending, for today, before the return time.</summary>
    public static bool CanApprove(BorrowRequestStatus status, DateOnly borrowDate, DateOnly today, DateTime dueAtUtc, DateTime nowUtc) =>
        status == BorrowRequestStatus.Pending && borrowDate == today && nowUtc < dueAtUtc;

    /// <summary>Reject: any time while pending (also an old one nobody answered).</summary>
    public static bool CanReject(BorrowRequestStatus status) => status == BorrowRequestStatus.Pending;

    /// <summary>Picked up: approved, on the borrow date, before the return time.</summary>
    public static bool CanPickUp(BorrowRequestStatus status, DateOnly borrowDate, DateOnly today, DateTime dueAtUtc, DateTime nowUtc) =>
        status == BorrowRequestStatus.Approved && borrowDate == today && nowUtc < dueAtUtc;

    /// <summary>Returned: anything still out (on time or overdue).</summary>
    public static bool CanReturn(BorrowRequestStatus status) => status == BorrowRequestStatus.Borrowed;

    /// <summary>The student can cancel until the items are picked up.</summary>
    public static bool CanCancel(BorrowRequestStatus status) =>
        status is BorrowRequestStatus.Pending or BorrowRequestStatus.Approved;

    // ------------------------------------------------------------------ after approval

    /// <summary>The laboratory can cancel an approval (e.g. the item broke) until the items are picked up.</summary>
    public static bool CanLabCancel(BorrowRequestStatus status) => status == BorrowRequestStatus.Approved;

    /// <summary>An approved request that wasn't picked up by the return time is closed (cancelled with a note).</summary>
    public static bool ShouldExpire(BorrowRequestStatus status, DateTime dueAtUtc, DateTime nowUtc) =>
        status == BorrowRequestStatus.Approved && nowUtc >= dueAtUtc;

    /// <summary>The note saved on an expired request, e.g. "Not picked up by 9:00 PM".</summary>
    public static string ExpiredNote(string returnTimeLabel) => $"{ExpiredNotePrefix} {returnTimeLabel}";

    /// <summary>
    /// The laboratory gets one "still not picked up" notice this many minutes before the return time (8:30 PM),
    /// for approved requests that are still waiting.
    /// </summary>
    public static bool PickUpNoticeDue(BorrowRequestStatus status, DateTime dueAtUtc, DateTime nowUtc, int minutesBefore) =>
        status == BorrowRequestStatus.Approved && nowUtc < dueAtUtc && nowUtc >= dueAtUtc.AddMinutes(-minutesBefore);

    /// <summary>Who closed a cancelled request. There is no extra column: the note tells.</summary>
    public static CancelledBy WhoCancelled(string? decisionNote) =>
        string.IsNullOrWhiteSpace(decisionNote) ? CancelledBy.Student
        : decisionNote.StartsWith(ExpiredNotePrefix, StringComparison.Ordinal) ? CancelledBy.Expired
        : CancelledBy.Laboratory;

    // ------------------------------------------------------------------ student: edit, request again

    /// <summary>A pending request for today can be changed (items, quantities, purpose) until the return time.</summary>
    public static bool CanEdit(BorrowRequestStatus status, DateOnly borrowDate, DateOnly today, DateTime dueAtUtc, DateTime nowUtc) =>
        status == BorrowRequestStatus.Pending && borrowDate == today && nowUtc < dueAtUtc;

    /// <summary>A finished request can be used to start a new one with the same laboratory, items and purpose.</summary>
    public static bool CanRequestAgain(BorrowRequestStatus status) =>
        status is BorrowRequestStatus.Returned or BorrowRequestStatus.Rejected or BorrowRequestStatus.Cancelled;
}

public enum CancelledBy
{
    Student,
    Laboratory,
    Expired
}
