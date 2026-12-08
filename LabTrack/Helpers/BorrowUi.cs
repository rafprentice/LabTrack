using LabTrack.ViewModels.Admin;

namespace LabTrack.Helpers;

/// <summary>Badge colors for borrow request statuses, shared by all borrowing views.</summary>
public static class BorrowUi
{
    public static (string Css, string Dot) StatusBadge(BorrowStatus s) => s switch
    {
        BorrowStatus.Pending => ("bg-blue-50 text-blue-700", "bg-blue-600"),
        BorrowStatus.Approved => ("bg-indigo-50 text-indigo-700", "bg-indigo-500"),
        BorrowStatus.Borrowed => ("bg-amber-50 text-amber-700", "bg-amber-500"),
        BorrowStatus.Returned => ("bg-emerald-50 text-emerald-700", "bg-emerald-500"),
        BorrowStatus.Overdue => ("bg-rose-50 text-rose-700", "bg-rose-500"),
        BorrowStatus.Expired => ("bg-slate-100 text-slate-500", "bg-slate-300"),
        _ => ("bg-slate-100 text-slate-600", "bg-slate-400") // Rejected, Cancelled
    };

    /// <summary>Timeline dot colors by tone name.</summary>
    public static string ToneCss(string tone) => tone switch
    {
        "emerald" => "bg-emerald-50 text-emerald-600 ring-emerald-100",
        "amber" => "bg-amber-50 text-amber-600 ring-amber-100",
        "rose" => "bg-rose-50 text-rose-600 ring-rose-100",
        "slate" => "bg-slate-100 text-slate-500 ring-slate-200",
        _ => "bg-blue-50 text-royal ring-blue-100"
    };
}
