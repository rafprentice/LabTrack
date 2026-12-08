using System.ComponentModel.DataAnnotations;

namespace LabTrack.Models;

/// <summary>
/// One type of equipment in a laboratory, tracked by quantity,
/// e.g. "Digital Multimeter" with 10 units, 7 available.
/// </summary>
public class Equipment
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(60)]
    public string? Brand { get; set; }

    [MaxLength(60)]
    public string? Model { get; set; }

    public int CategoryId { get; set; }
    public EquipmentCategory? Category { get; set; }

    public int LaboratoryId { get; set; }
    public Laboratory? Laboratory { get; set; }

    /// <summary>How many units the lab owns.</summary>
    public int TotalQuantity { get; set; }

    /// <summary>
    /// Units on the shelf right now. Starts equal to TotalQuantity;
    /// the borrowing module lowers it when items go out and raises it on return.
    /// </summary>
    public int AvailableQuantity { get; set; }

    /// <summary>
    /// Units that came back damaged and are set aside until the lab fixes them (not lent, still owned).
    /// TotalQuantity = AvailableQuantity + InRepairQuantity + units out with borrowers.
    /// </summary>
    public int InRepairQuantity { get; set; }

    public EquipmentCondition Condition { get; set; } = EquipmentCondition.Good;

    /// <summary>Where it is kept, e.g. "Cabinet B, Shelf 2".</summary>
    [MaxLength(120)]
    public string? Location { get; set; }

    [MaxLength(500)]
    public string? Description { get; set; }

    /// <summary>Web path of the uploaded photo, e.g. "/uploads/equipment/3f2a….jpg".</summary>
    [MaxLength(260)]
    public string? PhotoPath { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Units currently out with borrowers.</summary>
    public int BorrowedQuantity => TotalQuantity - AvailableQuantity - InRepairQuantity;
}

public enum EquipmentCondition
{
    Good,
    NeedsRepair,
    Damaged,
    UnderMaintenance
}
