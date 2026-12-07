using System.Text;
using System.Text.Json;
using LabTrack.Models;
using LabTrack.Services.Admin;

namespace LabTrack.Services.Reports;

/// <summary>Name, description and category of each report.</summary>
public sealed record ReportInfo(ReportKind Kind, string Title, string Description, string Category, string Icon, bool NeedsMonth);

public static class ReportCatalog
{
    public static readonly ReportInfo[] All =
    [
        new(ReportKind.BorrowingLog, "Borrowing Log",
            "Every request in the period: borrower, laboratory, items, status, pick-up and return.", "Borrowing", "clipboard", false),
        new(ReportKind.OverdueAndLate, "Overdue & Late Returns",
            "Requests returned after the deadline or still overdue, how late, and reminders sent.", "Returns", "alarm", false),
        new(ReportKind.Inventory, "Equipment Inventory & Condition",
            "Every item with its stock, condition and laboratory, and how often it was borrowed.", "Inventory", "package", false),
        new(ReportKind.LabUsage, "Laboratory Usage Summary",
            "Per laboratory: requests, units lent, on-time returns, overdue now and most borrowed item.", "Laboratories", "building", false),
        new(ReportKind.MostBorrowedInMonth, "Most Borrowed in a Month",
            "Equipment ranked by units lent in one month, with how many times and by how many borrowers.", "Equipment", "trending-up", true)
    ];

    public static readonly ReportInfo Summary = new(ReportKind.Summary, "Reports & Analytics Summary",
        "The cards, monthly counts, statuses, most borrowed equipment and laboratories on this page.", "Analytics", "chart", false);

    public static ReportInfo For(ReportKind kind) => kind == ReportKind.Summary ? Summary : All.First(r => r.Kind == kind);

    /// <summary>"Borrowing Log" -> "borrowing-log".</summary>
    public static string Slug(string text)
    {
        var sb = new StringBuilder();
        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        return sb.ToString().Trim('-');
    }
}

/// <summary>One table of a report.</summary>
public sealed class ReportSection
{
    public string? Title { get; init; }
    public IReadOnlyList<string> Columns { get; init; } = [];
    public List<string[]> Rows { get; } = new();

    /// <summary>Columns shown right-aligned (numbers).</summary>
    public IReadOnlySet<int> NumberColumns { get; init; } = new HashSet<int>();
}

/// <summary>A finished report: shown as a print page or saved as CSV.</summary>
public sealed class ReportDocument
{
    public ReportKind Report { get; init; }
    public string Title { get; init; } = string.Empty;
    public string PeriodLabel { get; init; } = string.Empty;
    public string ScopeLabel { get; init; } = string.Empty;
    public string GeneratedBy { get; init; } = string.Empty;
    public DateTime GeneratedAtLocal { get; init; }
    public string? Note { get; init; }
    public List<ReportSection> Sections { get; } = new();

    public int MainRowCount => Sections.Count == 0 ? 0 : Sections[0].Rows.Count;

    // ---------- saved copy (ReportRun.Content) ----------

    private sealed record SavedSection(string? Title, List<string> Columns, List<string[]> Rows, List<int> NumberColumns);
    private sealed record SavedReport(ReportKind Report, string Title, string PeriodLabel, string ScopeLabel, string GeneratedBy,
                                      DateTime GeneratedAtLocal, string? Note, List<SavedSection> Sections);

    public string ToJson() => JsonSerializer.Serialize(new SavedReport(Report, Title, PeriodLabel, ScopeLabel, GeneratedBy, GeneratedAtLocal, Note,
        Sections.Select(s => new SavedSection(s.Title, s.Columns.ToList(), s.Rows, s.NumberColumns.OrderBy(i => i).ToList())).ToList()));

    /// <summary>The saved copy, or null when it is missing or unreadable.</summary>
    public static ReportDocument? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var saved = JsonSerializer.Deserialize<SavedReport>(json);
            if (saved is null) return null;
            var doc = new ReportDocument
            {
                Report = saved.Report,
                Title = saved.Title,
                PeriodLabel = saved.PeriodLabel,
                ScopeLabel = saved.ScopeLabel,
                GeneratedBy = saved.GeneratedBy,
                GeneratedAtLocal = saved.GeneratedAtLocal,
                Note = saved.Note
            };
            foreach (var s in saved.Sections ?? [])
            {
                var section = new ReportSection { Title = s.Title, Columns = s.Columns ?? [], NumberColumns = (s.NumberColumns ?? []).ToHashSet() };
                section.Rows.AddRange(s.Rows ?? []);
                doc.Sections.Add(section);
            }
            return doc;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// CSV for Excel: one table with its header (UTF-8 with BOM so ñ and – show correctly).
    /// Reports with several tables put each table's title on its own line, with a blank line between tables.
    /// </summary>
    public byte[] ToCsv()
    {
        var sb = new StringBuilder();
        var titled = Sections.Count > 1;
        foreach (var section in Sections)
        {
            if (titled)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine(DashboardCsvExporter.Escape(section.Title ?? ""));
            }
            sb.AppendLine(string.Join(",", section.Columns.Select(DashboardCsvExporter.Escape)));
            foreach (var row in section.Rows)
                sb.AppendLine(string.Join(",", row.Select((cell, i) =>
                    DashboardCsvExporter.Escape(section.NumberColumns.Contains(i) ? cell : CsvText.Safe(cell)))));
        }
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }
}

/// <summary>
/// Text typed by users (a purpose, a name) that starts with = + - or @ would run as a formula when the CSV
/// is opened in Excel. A leading apostrophe makes Excel show it as plain text instead.
/// </summary>
public static class CsvText
{
    public static string Safe(string value) =>
        value.Length > 0 && "=+-@\t\r".Contains(value[0]) ? "'" + value : value;
}
