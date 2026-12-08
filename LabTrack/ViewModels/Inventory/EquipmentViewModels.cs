using System.ComponentModel.DataAnnotations;
using LabTrack.Models;
using LabTrack.Services.Inventory;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;

namespace LabTrack.ViewModels.Inventory;

public sealed record SelectOption(string Value, string Text);

public enum EquipmentSort
{
    NameAsc,
    Newest,
    MostAvailable,
    LeastAvailable
}

/// <summary>Search, filter, sort and page options from the query string.</summary>
public class EquipmentQuery
{
    public string? Search { get; set; }
    public int? CategoryId { get; set; }
    public int? LaboratoryId { get; set; }
    public EquipmentCondition? Condition { get; set; }
    public EquipmentSort Sort { get; set; } = EquipmentSort.NameAsc;
    public int Page { get; set; } = 1;

    public bool HasFilters =>
        !string.IsNullOrWhiteSpace(Search) || CategoryId.HasValue || LaboratoryId.HasValue || Condition.HasValue;

    /// <summary>Route values for links (pager, export) that keep the current filters.</summary>
    public RouteValueDictionary ToRouteValues(int? page = null)
    {
        var values = new RouteValueDictionary();
        if (!string.IsNullOrWhiteSpace(Search)) values["search"] = Search.Trim();
        if (CategoryId.HasValue) values["categoryId"] = CategoryId.Value.ToString();
        if (LaboratoryId.HasValue) values["laboratoryId"] = LaboratoryId.Value.ToString();
        if (Condition.HasValue) values["condition"] = Condition.Value.ToString();
        if (Sort != EquipmentSort.NameAsc) values["sort"] = Sort.ToString();
        var p = page ?? Page;
        if (p > 1) values["page"] = p.ToString();
        return values;
    }
}

public class EquipmentStats
{
    public int ItemTypes { get; set; }
    public int TotalUnits { get; set; }
    public int AvailableUnits { get; set; }
    public int BorrowedUnits => Math.Max(0, TotalUnits - AvailableUnits);
    public int NeedsAttention { get; set; }
}

public class EquipmentRowViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Brand { get; set; }
    public string? Model { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string LaboratoryName { get; set; } = string.Empty;
    public string? OrganizationName { get; set; }
    public int TotalQuantity { get; set; }
    public int AvailableQuantity { get; set; }
    public int InRepairQuantity { get; set; }
    public EquipmentCondition Condition { get; set; }
    public string? PhotoPath { get; set; }
    public DateTime UpdatedAt { get; set; }

    public string BrandModel => string.Join(" ", new[] { Brand, Model }.Where(s => !string.IsNullOrWhiteSpace(s)));
    public EquipmentAvailability Availability => EquipmentRules.Availability(TotalQuantity, AvailableQuantity, Condition);
}

public class EquipmentIndexViewModel
{
    public EquipmentQuery Query { get; set; } = new();
    public EquipmentStats Stats { get; set; } = new();
    public PagedResult<EquipmentRowViewModel> Items { get; set; } = PagedResult<EquipmentRowViewModel>.Empty(10);
    public IReadOnlyList<SelectOption> Categories { get; set; } = [];
    public IReadOnlyList<SelectOption> Laboratories { get; set; } = [];
    public bool IsAdmin { get; set; }

    /// <summary>False when no laboratory exists yet, so equipment can't be added.</summary>
    public bool HasLaboratories => Laboratories.Count > 0;
}

/// <summary>Add / Edit Equipment form. Validated on the server and in the browser.</summary>
public class EquipmentFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Enter the equipment name.")]
    [StringLength(100, ErrorMessage = "Name can be at most 100 characters.")]
    [Display(Name = "Equipment name")]
    public string? Name { get; set; }

    [Required(ErrorMessage = "Choose a category.")]
    [Display(Name = "Category")]
    public int? CategoryId { get; set; }

    [Required(ErrorMessage = "Choose a laboratory.")]
    [Display(Name = "Laboratory")]
    public int? LaboratoryId { get; set; }

    [StringLength(60, ErrorMessage = "Brand can be at most 60 characters.")]
    public string? Brand { get; set; }

    [StringLength(60, ErrorMessage = "Model can be at most 60 characters.")]
    public string? Model { get; set; }

    [Required(ErrorMessage = "Enter how many units the lab has.")]
    [Range(1, EquipmentRules.MaxQuantity, ErrorMessage = "Quantity must be between 1 and 10,000.")]
    [Display(Name = "Total quantity")]
    public int? TotalQuantity { get; set; }

    public EquipmentCondition Condition { get; set; } = EquipmentCondition.Good;

    [StringLength(120, ErrorMessage = "Storage location can be at most 120 characters.")]
    [Display(Name = "Storage location")]
    public string? Location { get; set; }

    [StringLength(500, ErrorMessage = "Description can be at most 500 characters.")]
    public string? Description { get; set; }

    [Display(Name = "Photo")]
    public IFormFile? Photo { get; set; }

    [Display(Name = "Remove current photo")]
    public bool RemovePhoto { get; set; }

    // ----- Display only (filled by the service, never taken from the posted form) -----
    [BindNever] public string? CurrentPhotoPath { get; set; }
    [BindNever] public int BorrowedQuantity { get; set; }
    [BindNever] public int InRepairQuantity { get; set; }
    [BindNever] public IReadOnlyList<SelectOption> Categories { get; set; } = [];
    [BindNever] public IReadOnlyList<SelectOption> Laboratories { get; set; } = [];

    public bool IsEdit => Id.HasValue;
}

public class EquipmentDetailsViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Brand { get; set; }
    public string? Model { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public int LaboratoryId { get; set; }
    public string LaboratoryName { get; set; } = string.Empty;
    public string? LaboratoryLocation { get; set; }
    public string? OrganizationName { get; set; }
    public int TotalQuantity { get; set; }
    public int AvailableQuantity { get; set; }
    public EquipmentCondition Condition { get; set; }
    public string? Location { get; set; }
    public string? Description { get; set; }
    public string? PhotoPath { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>Units that came back damaged and are set aside until fixed.</summary>
    public int InRepairQuantity { get; set; }

    public int BorrowedQuantity => Math.Max(0, TotalQuantity - AvailableQuantity - InRepairQuantity);
    public EquipmentAvailability Availability => EquipmentRules.Availability(TotalQuantity, AvailableQuantity, Condition);
}
