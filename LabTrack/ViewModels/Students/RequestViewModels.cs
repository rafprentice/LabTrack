using LabTrack.Models;
using LabTrack.Services.Borrowing;

namespace LabTrack.ViewModels.Students;

/// <summary>
/// What the student picked: one laboratory, a purpose, and how many of each item (Qty[equipmentId] = units).
/// EditingId is set when the student is changing one of their pending requests instead of making a new one.
/// </summary>
public class RequestForm
{
    public int LabId { get; set; }
    public int? EditingId { get; set; }
    public string? Purpose { get; set; }
    public Dictionary<int, int> Qty { get; set; } = new();

    public int QuantityOf(int equipmentId) => Qty.TryGetValue(equipmentId, out var q) ? q : 0;
}

/// <summary>A laboratory to borrow from.</summary>
public sealed record LabChoice(int Id, string Name, string Code, string? Location, string ManagedBy, int Items, int Requestable,
    string? ClosedToday = null)
{
    public bool IsClosed => ClosedToday is not null;
}

/// <summary>One piece of equipment in the catalog, with what can still be requested today.</summary>
public sealed record RequestableItem(
    int Id, string Name, string Category, string? BrandModel, string? PhotoPath, string? Description,
    EquipmentCondition Condition, int Requestable)
{
    public int Max => BorrowWorkflowRules.MaxFor(Requestable);
    public bool CanRequest => Max > 0;
    public bool IsLowStock => BorrowWorkflowRules.IsLowStock(Requestable);
}

/// <summary>/Student/Request: pick a laboratory, then items and quantities.</summary>
public class RequestCatalogViewModel
{
    public IReadOnlyList<LabChoice> Labs { get; set; } = [];
    public LabChoice? Lab { get; set; }
    public IReadOnlyList<RequestableItem> Items { get; set; } = [];
    public IReadOnlyList<string> Categories { get; set; } = [];
    public RequestForm Form { get; set; } = new();

    /// <summary>Why the student can't send a request right now (overdue items, after 9:00 PM). Null = they can.</summary>
    public string? BlockedTitle { get; set; }
    public string? BlockedMessage { get; set; }
    public int? BlockingRequestId { get; set; }
    public bool IsBlocked => BlockedTitle is not null;

    /// <summary>Changing a pending request: its id and BR number (the laboratory can't change).</summary>
    public int? EditingId { get; set; }
    public string? EditingReference { get; set; }
    public bool IsEditing => EditingId is not null;

    /// <summary>Why the request being edited can't be changed (already handled, not found). Null = it can.</summary>
    public string? EditProblem { get; set; }

    /// <summary>A note at the top, e.g. "Copied from BR-00068 …" for Request again.</summary>
    public string? Notice { get; set; }

    public string ReturnTimeLabel { get; set; } = "9:00 PM";
    public DateTime NowLocal { get; set; }
    public int MaxUnitsPerItem => BorrowWorkflowRules.MaxUnitsPerItem;
    public int MaxItemsPerRequest => BorrowWorkflowRules.MaxItemsPerRequest;
}

/// <summary>/Student/Request/Review: the summary before sending.</summary>
public class RequestReviewViewModel
{
    public LabChoice Lab { get; set; } = null!;
    public IReadOnlyList<(RequestableItem Item, int Quantity)> Lines { get; set; } = [];
    public int TotalUnits => Lines.Sum(l => l.Quantity);
    public RequestForm Form { get; set; } = new();
    public string ReturnTimeLabel { get; set; } = "9:00 PM";
    public DateTime NowLocal { get; set; }
    public string? EditingReference { get; set; }
    public bool IsEditing => Form.EditingId is not null;
}

/// <summary>Dashboard: an approved request to collect today.</summary>
public sealed record PickUpCard(int Id, string Laboratory, string? Location, string ManagedBy, IReadOnlyList<(string Name, int Quantity)> Items,
                                DateTime ApprovedLocal, DateTime DueAtUtc, string? PickUpCode)
{
    public string ReferenceNo => BorrowRequest.FormatReference(Id);
    public string? CodeText => PickUpCode is null ? null : ReturnCheckRules.FormatCode(PickUpCode);
}

/// <summary>
/// "Record return" on a borrowed request: per BorrowRequestItem id, how many units came back fine, damaged or missing.
/// AllBack = everything still out came back fine.
/// </summary>
public class ReturnForm
{
    public bool AllBack { get; set; }
    public Dictionary<int, int> Good { get; set; } = new();
    public Dictionary<int, int> Damaged { get; set; } = new();
    public Dictionary<int, int> Missing { get; set; } = new();
    public string? Note { get; set; }

    public int GoodOf(int itemId) => Good.GetValueOrDefault(itemId);
    public int DamagedOf(int itemId) => Damaged.GetValueOrDefault(itemId);
    public int MissingOf(int itemId) => Missing.GetValueOrDefault(itemId);
}
