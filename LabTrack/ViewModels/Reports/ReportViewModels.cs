using LabTrack.Models;
using LabTrack.Services.Reports;
using LabTrack.ViewModels.Admin;

namespace LabTrack.ViewModels.Reports;

/// <summary>Period and history page from the query string: /Reports?ay=2026&amp;term=First&amp;page=2</summary>
public class ReportsQuery
{
    /// <summary>Academic year by its first year (2026 = AY 2026–2027). Empty = the current one.</summary>
    public int? Ay { get; set; }
    public AcademicTerm Term { get; set; } = AcademicTerm.WholeYear;
    public int Page { get; set; } = 1;
}

/// <summary>The "Download" buttons (CSV or PDF) on the Reports page.</summary>
public class GenerateReportForm
{
    public ReportKind Report { get; set; }
    public ReportFormat Format { get; set; }
    public int Ay { get; set; }
    public AcademicTerm Term { get; set; }

    /// <summary>Most Borrowed in a Month: "2026-11".</summary>
    public string? Month { get; set; }
}

public class ReportKpis
{
    public int Requests { get; set; }
    public int? RequestsChangePercent { get; set; }
    public int PreviousRequests { get; set; }
    public int PickedUp { get; set; }
    public int UnitsLent { get; set; }
    public int Returned { get; set; }
    public int ReturnedOnTime { get; set; }
    public int? OnTimePercent { get; set; }
    public int Borrowers { get; set; }
    public int StudentBorrowers { get; set; }
    public int OrganizationBorrowers { get; set; }
    public int OverdueNow { get; set; }
}

public sealed record MonthBar(DateOnly Month, int Current, int Past)
{
    public string Label => Month.ToString("MMM", System.Globalization.CultureInfo.InvariantCulture);
}

public sealed record StatusCount(BorrowStatus Status, int Count);

public sealed record TopItem(int Rank, string Name, string Laboratory, int Units, int Times, int Percent);

public sealed record LabActivity(int Id, string Name, string Code, string? ManagedBy, int Requests, int UnitsLent, int? OnTimePercent, int OverdueNow, int Percent);

public class ReportRunRow
{
    public int Id { get; set; }
    public ReportKind Report { get; set; }
    public string Title { get; set; } = string.Empty;
    public ReportFormat Format { get; set; }
    public string PeriodLabel { get; set; } = string.Empty;
    public string GeneratedBy { get; set; } = string.Empty;
    public DateTime GeneratedAtLocal { get; set; }
    public int RowCount { get; set; }
    public bool AllLaboratories { get; set; }
}

public sealed record MonthOption(string Value, string Label);

public class ReportsPageViewModel
{
    public ReportsQuery Query { get; set; } = new();
    public int AcademicYear { get; set; }
    public AcademicTerm Term { get; set; }
    public string PeriodLabel { get; set; } = string.Empty;
    public string PastPeriodLabel { get; set; } = string.Empty;
    public IReadOnlyList<int> AvailableYears { get; set; } = [];
    public bool IsAdmin { get; set; }
    public string ScopeLabel { get; set; } = string.Empty;
    public DateTime NowLocal { get; set; }

    public ReportKpis Kpis { get; set; } = new();
    public IReadOnlyList<MonthBar> Months { get; set; } = [];
    public IReadOnlyList<StatusCount> Statuses { get; set; } = [];
    public IReadOnlyList<TopItem> TopItems { get; set; } = [];
    public IReadOnlyList<LabActivity> Labs { get; set; } = [];

    public IReadOnlyList<MonthOption> MonthOptions { get; set; } = [];
    public string? DefaultMonth { get; set; }

    public PagedResult<ReportRunRow> History { get; set; } = PagedResult<ReportRunRow>.Empty(8);
}

// ---------------------------------------------------------------- Activity Log (/Reports/AuditLogs)

public enum ActivityKind
{
    All,
    Borrowing,
    Returns,
    Accounts,
    Reports
}

/// <summary>/Reports/AuditLogs?ay=2026&amp;term=First&amp;kind=Returns&amp;q=BR-00012&amp;page=2</summary>
public class ActivityLogQuery
{
    public int? Ay { get; set; }
    public AcademicTerm Term { get; set; } = AcademicTerm.WholeYear;
    public ActivityKind Kind { get; set; } = ActivityKind.All;
    public string? Q { get; set; }
    public int Page { get; set; } = 1;
}

/// <summary>One line: "<b>Actor</b> action <blue>Target</blue> trailing", e.g. "Ana Cruz returned 2 units to Physics Laboratory, on time".</summary>
public sealed record ActivityEntry(
    DateTime AtLocal, DateTime AtUtc, ActivityKind Kind, string Tone,
    string Actor, string Action, string Target, string? Trailing,
    string? Reference, int? RequestId, string? UserId, int? RunId)
{
    public string Sentence => Trailing is null ? $"{Actor} {Action} {Target}" : $"{Actor} {Action} {Target} {Trailing}";
}

public class ActivityLogViewModel
{
    public ActivityLogQuery Query { get; set; } = new();
    public string PeriodLabel { get; set; } = string.Empty;
    public IReadOnlyList<int> AvailableYears { get; set; } = [];
    public bool IsAdmin { get; set; }
    public DateTime NowLocal { get; set; }

    /// <summary>How many entries of each kind are in the period (after the search box, before the tab).</summary>
    public IReadOnlyDictionary<ActivityKind, int> Counts { get; set; } = new Dictionary<ActivityKind, int>();
    public PagedResult<ActivityEntry> Entries { get; set; } = PagedResult<ActivityEntry>.Empty(15);
}
