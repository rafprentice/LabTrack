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

    /// <summary>Damaged or under-maintenance equipment can't be requested ("Needs Repair" still can).</summary>
    public static bool IsLendable(EquipmentCondition condition) =>
        condition is EquipmentCondition.Good or EquipmentCondition.NeedsRepair;

    /// <summary>
    /// Units that can still be requested today: on the shelf, minus units approved for today and not yet picked up.
    /// Zero for equipment that can't be lent.
    /// </summary>
    public static int Requestable(int available, int reservedToday, EquipmentCondition condition) =>
        IsLendable(condition) ? Math.Max(0, available - reservedToday) : 0;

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
}
