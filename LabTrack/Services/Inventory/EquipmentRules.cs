using System.Text.RegularExpressions;
using LabTrack.Models;

namespace LabTrack.Services.Inventory;

/// <summary>How an equipment item looks to a borrower right now.</summary>
public enum EquipmentAvailability
{
    Available,
    LowStock,      // 20% or less of the units are on the shelf
    AllBorrowed,   // every unit is out
    OutOfService   // Damaged or Under Maintenance
}

/// <summary>Stock and status rules. No database code, so they are easy to unit test.</summary>
public static class EquipmentRules
{
    public const int MaxQuantity = 10_000;

    /// <summary>
    /// When the total quantity is edited, the units already borrowed stay borrowed.
    /// Example: 10 total, 7 available (3 out). New total 12 -> 9 available.
    /// The new total can't be lower than the units currently out.
    /// </summary>
    public static (bool Ok, int NewAvailable, string? Error) ChangeTotal(int oldTotal, int oldAvailable, int newTotal)
    {
        var borrowed = Math.Max(0, oldTotal - oldAvailable);

        if (newTotal < 1)
            return (false, oldAvailable, "Quantity must be at least 1.");

        if (newTotal < borrowed)
            return (false, oldAvailable,
                $"{borrowed} {(borrowed == 1 ? "unit is" : "units are")} currently borrowed, so the quantity can't be lower than {borrowed}.");

        return (true, newTotal - borrowed, null);
    }

    public static EquipmentAvailability Availability(int total, int available, EquipmentCondition condition)
    {
        if (condition is EquipmentCondition.Damaged or EquipmentCondition.UnderMaintenance)
            return EquipmentAvailability.OutOfService;
        if (available <= 0)
            return EquipmentAvailability.AllBorrowed;
        if (total > 0 && available * 5 <= total)
            return EquipmentAvailability.LowStock;
        return EquipmentAvailability.Available;
    }

    /// <summary>Condition as shown in the UI: NeedsRepair -> "Needs Repair".</summary>
    public static string Label(EquipmentCondition condition) => condition switch
    {
        EquipmentCondition.NeedsRepair => "Needs Repair",
        EquipmentCondition.UnderMaintenance => "Under Maintenance",
        _ => condition.ToString()
    };

    public static string Label(EquipmentAvailability availability) => availability switch
    {
        EquipmentAvailability.LowStock => "Low Stock",
        EquipmentAvailability.AllBorrowed => "All Borrowed",
        EquipmentAvailability.OutOfService => "Out of Service",
        _ => "Available"
    };
}

/// <summary>Laboratory code rules: 2–20 letters, digits or dashes, saved in upper case.</summary>
public static class LabCode
{
    public const string Pattern = "^[A-Za-z0-9-]{2,20}$";
    public const string ErrorMessage = "Use 2–20 letters, numbers or dashes (example: PHY-LAB1).";

    public static string Normalize(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();

    public static bool IsValid(string? code) => code is not null && Regex.IsMatch(code.Trim(), Pattern);
}
