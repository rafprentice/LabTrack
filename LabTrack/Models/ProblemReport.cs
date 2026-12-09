using System.ComponentModel.DataAnnotations;

namespace LabTrack.Models;

/// <summary>
/// A borrower telling the lab something is wrong with borrowed equipment ("the probe is loose"),
/// before returning it. The lab sees it on the request and when recording the return.
/// </summary>
public class ProblemReport
{
    public int Id { get; set; }

    public int BorrowRequestId { get; set; }
    public BorrowRequest? BorrowRequest { get; set; }

    /// <summary>Which item of the request (null = the request in general).</summary>
    public int? EquipmentId { get; set; }
    public Equipment? Equipment { get; set; }

    public string ReportedById { get; set; } = string.Empty;
    public ApplicationUser? ReportedBy { get; set; }

    [Required, MaxLength(300)]
    public string Message { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}
