using System.ComponentModel.DataAnnotations;

namespace LabTrack.Models;

/// <summary>
/// A laboratory that lends out equipment, e.g. "Physics Laboratory".
/// One organization can manage many laboratories (one-to-many).
/// A lab with no organization is managed directly by the Admin.
/// </summary>
public class Laboratory
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Short unique code, e.g. "PHY-LAB1". Stored in upper case.</summary>
    [Required, MaxLength(20)]
    public string Code { get; set; } = string.Empty;

    /// <summary>Building and room, e.g. "Science Building, Room 204".</summary>
    [MaxLength(120)]
    public string? Location { get; set; }

    [MaxLength(500)]
    public string? Description { get; set; }

    /// <summary>The Organization account that manages this lab (null = Admin-managed).</summary>
    public string? OrganizationId { get; set; }
    public ApplicationUser? Organization { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Days of the week the lab is always closed, one bit per day: 1 &lt;&lt; (int)DayOfWeek
    /// (1 = Sunday, 64 = Saturday). 0 = open every day. See LabCalendarRules.
    /// </summary>
    public int ClosedWeekdays { get; set; }

    public ICollection<Equipment> Equipment { get; set; } = new List<Equipment>();
}
