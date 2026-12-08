namespace LabTrack.Models;

/// <summary>
/// One line of a borrow request: which equipment and how many units.
/// This join table makes BorrowRequest &lt;-&gt; Equipment a many-to-many relationship:
/// a request has many equipment items, and an equipment item appears in many requests.
/// </summary>
public class BorrowRequestItem
{
    public int Id { get; set; }

    public int BorrowRequestId { get; set; }
    public BorrowRequest? BorrowRequest { get; set; }

    public int EquipmentId { get; set; }
    public Equipment? Equipment { get; set; }

    /// <summary>Number of units requested (at least 1).</summary>
    public int Quantity { get; set; }

    // ----- What came back (recorded by the lab; a return can be done in parts) -----

    /// <summary>Units returned in good order (back on the shelf).</summary>
    public int ReturnedQuantity { get; set; }

    /// <summary>Units returned damaged (set aside for repair).</summary>
    public int DamagedQuantity { get; set; }

    /// <summary>Units that didn't come back (taken off the equipment's total).</summary>
    public int MissingQuantity { get; set; }

    /// <summary>Units still with the borrower.</summary>
    public int OutstandingQuantity => Math.Max(0, Quantity - ReturnedQuantity - DamagedQuantity - MissingQuantity);
}
