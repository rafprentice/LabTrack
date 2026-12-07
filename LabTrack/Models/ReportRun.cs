using System.ComponentModel.DataAnnotations;

namespace LabTrack.Models;

/// <summary>
/// One generated report (the "Report History" on the Reports page): which report, for which period,
/// in which format, who made it and when, plus a saved copy of the report itself so that
/// "Download again" gives exactly the same figures as the first time.
/// </summary>
public class ReportRun
{
    public int Id { get; set; }

    public ReportKind Report { get; set; }
    public ReportFormat Format { get; set; }

    /// <summary>Academic year it covers, by its first year: 2026 = AY 2026–2027 (Aug 2026 – Jul 2027).</summary>
    public int AcademicYear { get; set; }
    public AcademicTerm Term { get; set; }

    /// <summary>Most Borrowed in a Month only: the first day of that month.</summary>
    public DateOnly? Month { get; set; }

    /// <summary>Who generated it (null if that account was removed).</summary>
    public string? GeneratedById { get; set; }
    public ApplicationUser? GeneratedBy { get; set; }

    /// <summary>True when an Admin made it (all laboratories); false = an Organization's own laboratories.</summary>
    public bool AllLaboratories { get; set; }

    public DateTime GeneratedAt { get; set; }

    /// <summary>Number of rows in the main table when it was generated.</summary>
    public int RowCount { get; set; }

    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    /// <summary>The report's tables as JSON (see ReportDocument.ToJson), saved when it was generated.</summary>
    public string Content { get; set; } = string.Empty;
}

public enum ReportKind
{
    Summary,            // Reports & Analytics page: cards, monthly counts, statuses, top items, labs
    BorrowingLog,
    OverdueAndLate,
    Inventory,
    LabUsage,
    MostBorrowedInMonth
}

public enum ReportFormat
{
    Csv,
    Pdf    // the print page; the browser's "Save as PDF" makes the file
}

/// <summary>Part of the academic year (Aug–May, plus summer).</summary>
public enum AcademicTerm
{
    WholeYear,  // Aug 1 – Jul 31
    First,      // 1st semester: Aug – Dec
    Second,     // 2nd semester: Jan – May
    Summer      // Jun – Jul
}
