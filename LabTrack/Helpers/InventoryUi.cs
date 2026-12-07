using LabTrack.Models;
using LabTrack.Services.Inventory;

namespace LabTrack.Helpers;

/// <summary>Badge colors for equipment condition and availability, shared by all inventory views.</summary>
public static class InventoryUi
{
    public static (string Css, string Dot) ConditionBadge(EquipmentCondition c) => c switch
    {
        EquipmentCondition.Good => ("bg-emerald-50 text-emerald-700", "bg-emerald-500"),
        EquipmentCondition.NeedsRepair => ("bg-amber-50 text-amber-700", "bg-amber-500"),
        EquipmentCondition.Damaged => ("bg-rose-50 text-rose-700", "bg-rose-500"),
        _ => ("bg-slate-100 text-slate-600", "bg-slate-400") // Under Maintenance
    };

    public static (string Css, string Dot) AvailabilityBadge(EquipmentAvailability a) => a switch
    {
        EquipmentAvailability.Available => ("bg-blue-50 text-blue-700", "bg-blue-600"),
        EquipmentAvailability.LowStock => ("bg-amber-50 text-amber-700", "bg-amber-500"),
        EquipmentAvailability.AllBorrowed => ("bg-indigo-50 text-indigo-700", "bg-indigo-500"),
        _ => ("bg-rose-50 text-rose-700", "bg-rose-500") // Out of Service
    };

    /// <summary>Width of the "available" bar, 0–100.</summary>
    public static int AvailablePercent(int total, int available) =>
        total <= 0 ? 0 : (int)Math.Round(Math.Clamp(available, 0, total) * 100.0 / total);
}
