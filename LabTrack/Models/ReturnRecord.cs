using System.ComponentModel.DataAnnotations;

namespace LabTrack.Models;

/// <summary>
/// One "items came back" entry recorded by the laboratory: how many units were fine, damaged or missing.
/// A request returned in parts has several. Shown in the request's history.
/// </summary>
public class ReturnRecord
{
    public int Id { get; set; }

    public int BorrowRequestId { get; set; }
    public BorrowRequest? BorrowRequest { get; set; }

    public DateTime RecordedAt { get; set; }

    /// <summary>Who recorded it (null if that account was deleted).</summary>
    public string? RecordedById { get; set; }
    public ApplicationUser? RecordedBy { get; set; }

    public int GoodUnits { get; set; }
    public int DamagedUnits { get; set; }
    public int MissingUnits { get; set; }

    /// <summary>e.g. "Digital Multimeter ×2 back, Digital Oscilloscope ×1 damaged".</summary>
    [MaxLength(500)]
    public string Summary { get; set; } = string.Empty;

    /// <summary>What's wrong, written by the lab (needed for damaged or missing units).</summary>
    [MaxLength(300)]
    public string? Note { get; set; }
}
