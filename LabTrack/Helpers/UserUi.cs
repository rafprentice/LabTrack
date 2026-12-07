using LabTrack.Models;
using LabTrack.ViewModels.Users;

namespace LabTrack.Helpers;

/// <summary>Badge colors for account statuses and roles (Users pages).</summary>
public static class UserUi
{
    public static (string Css, string Dot) StatusBadge(AccountState s) => s switch
    {
        AccountState.Active => ("bg-emerald-50 text-emerald-700", "bg-emerald-500"),
        AccountState.Pending => ("bg-amber-50 text-amber-700", "bg-amber-500"),
        AccountState.Rejected => ("bg-rose-50 text-rose-700", "bg-rose-500"),
        _ => ("bg-slate-100 text-slate-600", "bg-slate-400") // Deactivated
    };

    public static string RoleBadge(UserRole r) => r switch
    {
        UserRole.Student => "bg-blue-50 text-blue-700",
        UserRole.Organization => "bg-blue-100 text-blue-800",
        UserRole.Admin => "bg-indigo-50 text-indigo-700",
        _ => "bg-slate-100 text-slate-500"
    };

    public static string RoleLabel(UserRole r) => r == UserRole.None ? "No role" : r.ToString();
}
