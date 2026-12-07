using System.Text;
using LabTrack.Models;
using LabTrack.Services.Reports;
using LabTrack.ViewModels.Reports;

namespace LabTrack.Tests;

/// <summary>Reports: the academic calendar (Aug–May), file names, CSV output and the saved copy in Report History.</summary>
public class ReportRulesTests
{
    // ---------- academic year ----------

    [Theory]
    [InlineData("2026-08-01", 2026)] // first day of AY 2026–2027
    [InlineData("2026-12-08", 2026)]
    [InlineData("2027-05-31", 2026)] // end of the 2nd semester
    [InlineData("2027-07-31", 2026)] // summer still belongs to the same academic year
    [InlineData("2026-07-31", 2025)] // the day before August -> previous academic year
    public void AcademicYear_StartsInAugust(string date, int expected)
    {
        Assert.Equal(expected, AcademicCalendar.AcademicYearOf(DateOnly.Parse(date)));
    }

    [Fact]
    public void Terms_AreAugToDec_JanToMay_JunToJul()
    {
        Assert.Equal(AcademicTerm.First, AcademicCalendar.TermOf(new DateOnly(2026, 8, 1)));
        Assert.Equal(AcademicTerm.First, AcademicCalendar.TermOf(new DateOnly(2026, 12, 31)));
        Assert.Equal(AcademicTerm.Second, AcademicCalendar.TermOf(new DateOnly(2027, 1, 1)));
        Assert.Equal(AcademicTerm.Second, AcademicCalendar.TermOf(new DateOnly(2027, 5, 31)));
        Assert.Equal(AcademicTerm.Summer, AcademicCalendar.TermOf(new DateOnly(2027, 6, 1)));
        Assert.Equal(AcademicTerm.Summer, AcademicCalendar.TermOf(new DateOnly(2027, 7, 31)));
    }

    [Fact]
    public void Range_EndIsTheDayAfterTheLastDay()
    {
        Assert.Equal((new DateOnly(2026, 8, 1), new DateOnly(2027, 1, 1)), AcademicCalendar.Range(2026, AcademicTerm.First));
        Assert.Equal((new DateOnly(2027, 1, 1), new DateOnly(2027, 6, 1)), AcademicCalendar.Range(2026, AcademicTerm.Second));
        Assert.Equal((new DateOnly(2027, 6, 1), new DateOnly(2027, 8, 1)), AcademicCalendar.Range(2026, AcademicTerm.Summer));
        Assert.Equal((new DateOnly(2026, 8, 1), new DateOnly(2027, 8, 1)), AcademicCalendar.Range(2026, AcademicTerm.WholeYear));
    }

    [Fact]
    public void EveryDayOfTheYear_IsInExactlyOneTerm()
    {
        var (from, to) = AcademicCalendar.Range(2026, AcademicTerm.WholeYear);
        var terms = new[] { AcademicTerm.First, AcademicTerm.Second, AcademicTerm.Summer };
        for (var d = from; d < to; d = d.AddDays(1))
        {
            var day = d;
            var inTerms = terms.Count(t => { var (f, e) = AcademicCalendar.Range(2026, t); return day >= f && day < e; });
            Assert.Equal(1, inTerms);
            Assert.Equal(AcademicCalendar.TermOf(day), terms.Single(t => { var (f, e) = AcademicCalendar.Range(2026, t); return day >= f && day < e; }));
        }
    }

    [Fact]
    public void Months_ListEachMonthOfThePeriod()
    {
        Assert.Equal(12, AcademicCalendar.Months(2026, AcademicTerm.WholeYear).Count);
        Assert.Equal(new[] { 8, 9, 10, 11, 12 }, AcademicCalendar.Months(2026, AcademicTerm.First).Select(m => m.Month));
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, AcademicCalendar.Months(2026, AcademicTerm.Second).Select(m => m.Month));
        Assert.Equal(new[] { 6, 7 }, AcademicCalendar.Months(2026, AcademicTerm.Summer).Select(m => m.Month));
        Assert.Equal(2027, AcademicCalendar.Months(2026, AcademicTerm.Second)[0].Year);
    }

    [Fact]
    public void Labels_NameTheYearsAndMonths()
    {
        Assert.Equal("AY 2026–2027", AcademicCalendar.YearLabel(2026));
        Assert.Equal("1st Semester, AY 2026–2027 (Aug–Dec 2026)", AcademicCalendar.Label(2026, AcademicTerm.First));
        Assert.Equal("2nd Semester, AY 2026–2027 (Jan–May 2027)", AcademicCalendar.Label(2026, AcademicTerm.Second));
        Assert.Equal("Summer, AY 2026–2027 (Jun–Jul 2027)", AcademicCalendar.Label(2026, AcademicTerm.Summer));
        Assert.Equal("AY 2026–2027 (Aug 2026 – Jul 2027)", AcademicCalendar.Label(2026, AcademicTerm.WholeYear));
        Assert.Equal("November 2026", AcademicCalendar.MonthLabel(new DateOnly(2026, 11, 1)));
    }

    [Fact]
    public void Previous_IsTheSameTermLastYear()
    {
        Assert.Equal((2025, AcademicTerm.First), AcademicCalendar.Previous(2026, AcademicTerm.First));
        Assert.Equal((2025, AcademicTerm.WholeYear), AcademicCalendar.Previous(2026, AcademicTerm.WholeYear));
    }

    [Theory]
    [InlineData(40, 50, 25)]
    [InlineData(50, 40, -20)]
    [InlineData(3, 4, 33)]   // 33.3 rounds to 33
    [InlineData(8, 9, 13)]   // 12.5 rounds up to 13
    [InlineData(10, 10, 0)]
    public void ChangePercent_IsRounded(int previous, int current, int expected)
    {
        Assert.Equal(expected, AcademicCalendar.ChangePercent(previous, current));
    }

    [Fact]
    public void ChangePercent_NothingToCompareWith_IsNull()
    {
        Assert.Null(AcademicCalendar.ChangePercent(0, 12));
        Assert.Null(AcademicCalendar.ChangePercent(0, 0));
    }

    // ---------- catalog and file names ----------

    [Fact]
    public void Catalog_HasTheFiveReports_OnlyMostBorrowedNeedsAMonth()
    {
        Assert.Equal(new[] { ReportKind.BorrowingLog, ReportKind.OverdueAndLate, ReportKind.Inventory, ReportKind.LabUsage, ReportKind.MostBorrowedInMonth },
                     ReportCatalog.All.Select(r => r.Kind));
        Assert.Equal(new[] { ReportKind.MostBorrowedInMonth }, ReportCatalog.All.Where(r => r.NeedsMonth).Select(r => r.Kind));
        foreach (var kind in Enum.GetValues<ReportKind>())
            Assert.Equal(kind, ReportCatalog.For(kind).Kind);
    }

    [Theory]
    [InlineData("Borrowing Log", "borrowing-log")]
    [InlineData("Overdue & Late Returns", "overdue-late-returns")]
    [InlineData("1st Semester, AY 2026–2027 ", "1st-semester-ay-2026-2027")]
    [InlineData("  ", "")]
    public void Slug_MakesSafeFileNames(string text, string expected)
    {
        Assert.Equal(expected, ReportCatalog.Slug(text));
    }

    [Fact]
    public void FileName_UsesTheReportAndPeriod()
    {
        var doc = new ReportDocument { Title = "Borrowing Log", PeriodLabel = AcademicCalendar.Label(2026, AcademicTerm.First) };
        var result = new ReportResult(doc, 1, null);
        Assert.Equal("labtrack-borrowing-log-1st-semester-ay-2026-2027.csv", result.FileName("csv"));

        var month = new ReportDocument { Title = "Most Borrowed in a Month", PeriodLabel = AcademicCalendar.MonthLabel(new DateOnly(2026, 11, 1)) };
        Assert.Equal("labtrack-most-borrowed-in-a-month-november-2026.pdf", new ReportResult(month, 2, null).FileName("pdf"));
    }

    // ---------- CSV ----------

    private static ReportDocument Sample()
    {
        var doc = new ReportDocument
        {
            Report = ReportKind.Summary,
            Title = "Reports & Analytics Summary",
            PeriodLabel = "AY 2026–2027 (Aug 2026 – Jul 2027)",
            ScopeLabel = "All laboratories",
            GeneratedBy = "System Administrator",
            GeneratedAtLocal = new DateTime(2026, 12, 8, 14, 30, 0),
            Note = "Compared with last year."
        };
        var overview = new ReportSection { Title = "Overview", Columns = ["Measure", "Value"], NumberColumns = new HashSet<int> { 1 } };
        overview.Rows.Add(["Borrow requests in AY 2025–2026", "6"]);
        overview.Rows.Add(["Change vs last year", "+25%"]);
        overview.Rows.Add(["Borrowers", "8 (6 students, 2 organizations)"]);
        var log = new ReportSection { Title = "Log", Columns = ["Reference", "Purpose"] };
        log.Rows.Add(["BR-00001", "=HYPERLINK(\"http://x\")"]);
        log.Rows.Add(["BR-00002", "Said \"hi\", left"]);
        doc.Sections.Add(overview);
        doc.Sections.Add(log);
        return doc;
    }

    [Fact]
    public void Csv_StartsWithBom_SoExcelReadsTheDashes()
    {
        var bytes = Sample().ToCsv();
        Assert.True(bytes.Take(3).SequenceEqual(Encoding.UTF8.GetPreamble()));
        Assert.Contains("AY 2025–2026", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void Csv_SeveralTables_EachHasItsTitle_AndABlankLineBetween()
    {
        var lines = Encoding.UTF8.GetString(Sample().ToCsv()).TrimStart('﻿').Split(Environment.NewLine);
        Assert.Equal("Overview", lines[0]);
        Assert.Equal("Measure,Value", lines[1]);
        Assert.Equal("Borrow requests in AY 2025–2026,6", lines[2]);
        Assert.Equal("", lines[5]);
        Assert.Equal("Log", lines[6]);
        Assert.Equal("Reference,Purpose", lines[7]);
    }

    [Fact]
    public void Csv_OneTable_HasNoTitleLine()
    {
        var doc = new ReportDocument { Title = "Borrowing Log" };
        var section = new ReportSection { Title = "Borrowing log", Columns = ["Reference"] };
        section.Rows.Add(["BR-00001"]);
        doc.Sections.Add(section);
        var lines = Encoding.UTF8.GetString(doc.ToCsv()).TrimStart('﻿').Split(Environment.NewLine);
        Assert.Equal("Reference", lines[0]);
        Assert.Equal("BR-00001", lines[1]);
    }

    [Fact]
    public void Csv_QuotesCommasAndQuotes()
    {
        var text = Encoding.UTF8.GetString(Sample().ToCsv());
        Assert.Contains("Borrowers,\"8 (6 students, 2 organizations)\"", text);
        Assert.Contains("BR-00002,\"Said \"\"hi\"\", left\"", text);
    }

    [Fact]
    public void Csv_TypedTextThatLooksLikeAFormula_IsNotRunByExcel()
    {
        var text = Encoding.UTF8.GetString(Sample().ToCsv());
        Assert.Contains("BR-00001,\"'=HYPERLINK(\"\"http://x\"\")\"", text);
        Assert.Contains("Change vs last year,+25%", text); // number columns are left as they are
    }

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+63 917", "'+63 917")]
    [InlineData("-for class", "'-for class")]
    [InlineData("@home", "'@home")]
    [InlineData("Electronics workshop", "Electronics workshop")]
    [InlineData("", "")]
    public void CsvText_Safe(string value, string expected)
    {
        Assert.Equal(expected, CsvText.Safe(value));
    }

    // ---------- saved copy (Report History) ----------

    [Fact]
    public void SavedCopy_ComesBackExactlyTheSame()
    {
        var original = Sample();
        var copy = ReportDocument.FromJson(original.ToJson());

        Assert.NotNull(copy);
        Assert.Equal(original.Title, copy!.Title);
        Assert.Equal(original.PeriodLabel, copy.PeriodLabel);
        Assert.Equal(original.ScopeLabel, copy.ScopeLabel);
        Assert.Equal(original.GeneratedBy, copy.GeneratedBy);
        Assert.Equal(original.GeneratedAtLocal, copy.GeneratedAtLocal);
        Assert.Equal(original.Note, copy.Note);
        Assert.Equal(original.Sections.Count, copy.Sections.Count);
        var valueIsANumberColumn = copy.Sections[0].NumberColumns.Contains(1);
        Assert.True(valueIsANumberColumn);
        Assert.True(original.ToCsv().SequenceEqual(copy.ToCsv()));
        Assert.Equal(3, copy.MainRowCount);
    }

    [Fact]
    public void SavedCopy_MissingOrDamaged_IsNull()
    {
        Assert.Null(ReportDocument.FromJson(null));
        Assert.Null(ReportDocument.FromJson(""));
        Assert.Null(ReportDocument.FromJson("{not json"));
    }

    // ---------- activity log ----------

    [Fact]
    public void ActivityEntry_ReadsAsOneSentence()
    {
        var at = new DateTime(2026, 12, 8, 21, 40, 0);
        var returned = new ActivityEntry(at, at.AddHours(-8), ActivityKind.Returns, "amber", "Ana Ramos", "returned", "2 units",
            "to Physics Laboratory, late by 40 min", "BR-00012", 12, null, null);
        Assert.Equal("Ana Ramos returned 2 units to Physics Laboratory, late by 40 min", returned.Sentence);

        var signUp = new ActivityEntry(at, at, ActivityKind.Accounts, "blue", "Bea Villanueva", "signed up as", "a student", null, null, null, "u1", null);
        Assert.Equal("Bea Villanueva signed up as a student", signUp.Sentence);
    }
}
