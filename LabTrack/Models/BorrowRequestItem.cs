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
}
