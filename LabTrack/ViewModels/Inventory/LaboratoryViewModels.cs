using System.ComponentModel.DataAnnotations;
using LabTrack.Services;
using LabTrack.Services.Inventory;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace LabTrack.ViewModels.Inventory;

public class LaboratoryRowViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string? Location { get; set; }
    public string? OrganizationName { get; set; }
    public int EquipmentTypes { get; set; }
    public int TotalUnits { get; set; }
    public int AvailableUnits { get; set; }
    public int ClosedWeekdays { get; set; }
}

public class LaboratoryIndexViewModel
{
    public string? Search { get; set; }
    public IReadOnlyList<LaboratoryRowViewModel> Items { get; set; } = [];
    public int TotalLaboratories { get; set; }
    public bool IsAdmin { get; set; }
}

/// <summary>Add / Edit Laboratory form.</summary>
public class LaboratoryFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Enter the laboratory name.")]
    [StringLength(100, ErrorMessage = "Name can be at most 100 characters.")]
    [Display(Name = "Laboratory name")]
    public string? Name { get; set; }

    [Required(ErrorMessage = "Enter a short code.")]
    [RegularExpression(LabCode.Pattern, ErrorMessage = LabCode.ErrorMessage)]
    [Display(Name = "Code")]
    public string? Code { get; set; }

    [StringLength(120, ErrorMessage = "Location can be at most 120 characters.")]
    [Display(Name = "Building and room")]
    public string? Location { get; set; }

    [StringLength(500, ErrorMessage = "Description can be at most 500 characters.")]
    public string? Description { get; set; }

    /// <summary>Days the lab is always closed for borrowing, e.g. Sunday.</summary>
    [Display(Name = "Closed every")]
    public List<DayOfWeek> ClosedOn { get; set; } = [];

    /// <summary>Admin only: which Organization manages the lab (empty = Admin-managed).</summary>
    [Display(Name = "Managed by")]
    public string? OrganizationId { get; set; }

    // ----- Display only (never taken from the posted form) -----
    [BindNever] public IReadOnlyList<OrganizationOption> Organizations { get; set; } = [];
    [BindNever] public bool IsAdmin { get; set; }
    [BindNever] public int EquipmentCount { get; set; }

    public bool IsEdit => Id.HasValue;
}

// ---------------------------------------------------------------- closed days

/// <summary>A closed date shown on the Closed days page.</summary>
public sealed record ClosedDayRow(int Id, DateOnly Date, string Reason, bool CanRemove);

/// <summary>A laboratory on the Closed days page: its weekly closed days and its own upcoming closed dates.</summary>
public sealed record ClosedDaysLab(int Id, string Name, string? WeeklyText, IReadOnlyList<ClosedDayRow> Dates);

/// <summary>Add a closed date: a school holiday (LaboratoryId empty, Admin only) or one lab's date.</summary>
public class ClosedDayForm
{
    public int? LaboratoryId { get; set; }

    [Display(Name = "Date")]
    public DateOnly? Date { get; set; }

    [Display(Name = "Reason")]
    public string? Reason { get; set; }
}

/// <summary>/Laboratories/ClosedDays</summary>
public class ClosedDaysViewModel
{
    public bool IsAdmin { get; set; }
    public DateOnly Today { get; set; }
    public IReadOnlyList<ClosedDayRow> SchoolHolidays { get; set; } = [];
    public IReadOnlyList<ClosedDaysLab> Labs { get; set; } = [];
    public ClosedDayForm Form { get; set; } = new();
}
