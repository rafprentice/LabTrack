using System.Globalization;
using LabTrack.Models;

namespace LabTrack.Services.Reports;

/// <summary>
/// LabTrack's academic calendar: the academic year runs August to May.
///   AY 2026–2027 = Aug 1, 2026 to Jul 31, 2027
///     1st semester  Aug–Dec 2026
///     2nd semester  Jan–May 2027
///     Summer        Jun–Jul 2027
/// An academic year is named by its first year (2026 = AY 2026–2027). No database code.
/// </summary>
public static class AcademicCalendar
{
    public const int FirstMonth = 8; // August

    /// <summary>A Philippine date's academic year: Aug 2026 – Jul 2027 -> 2026.</summary>
    public static int AcademicYearOf(DateOnly date) => date.Month >= FirstMonth ? date.Year : date.Year - 1;

    /// <summary>Which semester a date is in.</summary>
    public static AcademicTerm TermOf(DateOnly date) => date.Month switch
    {
        >= 8 => AcademicTerm.First,
        <= 5 => AcademicTerm.Second,
        _ => AcademicTerm.Summer
    };

    /// <summary>First day (inclusive) and the day after the last day (exclusive).</summary>
    public static (DateOnly From, DateOnly To) Range(int academicYear, AcademicTerm term) => term switch
    {
        AcademicTerm.First => (new(academicYear, 8, 1), new(academicYear + 1, 1, 1)),
        AcademicTerm.Second => (new(academicYear + 1, 1, 1), new(academicYear + 1, 6, 1)),
        AcademicTerm.Summer => (new(academicYear + 1, 6, 1), new(academicYear + 1, 8, 1)),
        _ => (new(academicYear, 8, 1), new(academicYear + 1, 8, 1))
    };

    /// <summary>The months in the period, in order (first day of each).</summary>
    public static IReadOnlyList<DateOnly> Months(int academicYear, AcademicTerm term)
    {
        var (from, to) = Range(academicYear, term);
        var months = new List<DateOnly>();
        for (var m = from; m < to; m = m.AddMonths(1)) months.Add(m);
        return months;
    }

    /// <summary>"AY 2026–2027".</summary>
    public static string YearLabel(int academicYear) => $"AY {academicYear}–{academicYear + 1}";

    /// <summary>"Whole year", "1st Semester", "2nd Semester", "Summer".</summary>
    public static string TermLabel(AcademicTerm term) => term switch
    {
        AcademicTerm.First => "1st Semester",
        AcademicTerm.Second => "2nd Semester",
        AcademicTerm.Summer => "Summer",
        _ => "Whole year"
    };

    /// <summary>"1st Semester, AY 2026–2027 (Aug–Dec 2026)" or "AY 2026–2027 (Aug 2026 – Jul 2027)".</summary>
    public static string Label(int academicYear, AcademicTerm term)
    {
        var (from, to) = Range(academicYear, term);
        var last = to.AddDays(-1);
        var inv = CultureInfo.InvariantCulture;
        var span = from.Year == last.Year
            ? $"{from.ToString("MMM", inv)}–{last.ToString("MMM yyyy", inv)}"
            : $"{from.ToString("MMM yyyy", inv)} – {last.ToString("MMM yyyy", inv)}";
        return term == AcademicTerm.WholeYear
            ? $"{YearLabel(academicYear)} ({span})"
            : $"{TermLabel(term)}, {YearLabel(academicYear)} ({span})";
    }

    /// <summary>The same part of the year before, for "vs last year".</summary>
    public static (int AcademicYear, AcademicTerm Term) Previous(int academicYear, AcademicTerm term) => (academicYear - 1, term);

    /// <summary>"November 2026".</summary>
    public static string MonthLabel(DateOnly month) => month.ToString("MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>Percent change, rounded (40 -> 50 = +25). Null when there is nothing to compare with.</summary>
    public static int? ChangePercent(int previous, int current) =>
        previous <= 0 ? null : (int)Math.Round((current - previous) * 100.0 / previous, MidpointRounding.AwayFromZero);
}
