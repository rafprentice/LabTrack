using System.ComponentModel.DataAnnotations;

namespace LabTrack.Models;

/// <summary>
/// A date when borrowing is closed: a school holiday for every laboratory (LaboratoryId = null, set by the Admin),
/// or one laboratory's own closed date (set by whoever manages that lab). Students can't request equipment
/// from a closed laboratory on that day.
/// </summary>
public class ClosedDay
{
    public int Id { get; set; }

    /// <summary>The laboratory, or null for a school holiday (all laboratories).</summary>
    public int? LaboratoryId { get; set; }
    public Laboratory? Laboratory { get; set; }

    public DateOnly Date { get; set; }

    /// <summary>e.g. "Rizal Day" or "Inventory count".</summary>
    [Required, MaxLength(100)]
    public string Reason { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}
