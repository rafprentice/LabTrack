using System.Text;
using LabTrack.Helpers;
using LabTrack.Services.Admin;
using LabTrack.ViewModels;
using LabTrack.ViewModels.Admin;

namespace LabTrack.Tests;

/// <summary>
/// Unit tests for the Admin Dashboard's business logic.
/// Run with:  dotnet test
/// </summary>
public class DashboardLogicTests
{
    // ---------- DisplayFormat ----------

    [Theory]
    [InlineData("Juan Dela Cruz", "JC")]
    [InlineData("Maria Santos", "MS")]
    [InlineData("Admin", "A")]
    [InlineData("  luis   reyes  ", "LR")]
    [InlineData("", "?")]
    [InlineData(null, "?")]
    public void Initials_UsesFirstAndLastWord(string? name, string expected)
    {
        Assert.Equal(expected, DisplayFormat.Initials(name));
    }

    [Theory]
    [InlineData(8, "Good morning")]
    [InlineData(12, "Good afternoon")]
    [InlineData(17, "Good afternoon")]
    [InlineData(18, "Good evening")]
    [InlineData(23, "Good evening")]
    public void Greeting_DependsOnHour(int hour, string expected)
    {
        Assert.Equal(expected, DisplayFormat.Greeting(new DateTime(2026, 12, 7, hour, 0, 0)));
    }

    [Fact]
    public void TimeAgo_FormatsMinutesHoursDaysAndDates()
    {
        var now = new DateTime(2026, 12, 7, 20, 0, 0);

        Assert.Equal("just now", DisplayFormat.TimeAgo(now.AddSeconds(-30), now));
        Assert.Equal("5m ago", DisplayFormat.TimeAgo(now.AddMinutes(-5), now));
        Assert.Equal("3h ago", DisplayFormat.TimeAgo(now.AddHours(-3), now));
        Assert.Equal("2d ago", DisplayFormat.TimeAgo(now.AddDays(-2), now));
        Assert.Equal("Nov 20, 2026", DisplayFormat.TimeAgo(new DateTime(2026, 11, 20, 9, 0, 0), now));
    }

    [Theory]
    [InlineData(12.4, "+12%")]
    [InlineData(0, "+0%")]
    [InlineData(-3.6, "-4%")]
    public void SignedPercent_AlwaysShowsSign(double value, string expected)
    {
        Assert.Equal(expected, DisplayFormat.SignedPercent((decimal)value));
    }

    // ---------- MonthlyTrend (chart data) ----------

    [Fact]
    public void MonthlyTrend_Empty_HasTwelveZeroMonthsAndNoPeak()
    {
        var trend = MonthlyTrend.Empty(2026);

        Assert.Equal(12, trend.Counts.Length);
        Assert.Equal(0, trend.Total);
        Assert.False(trend.HasData);
        Assert.Null(trend.PeakMonth);
        Assert.Equal(0, trend.PeakCount);
    }

    [Fact]
    public void MonthlyTrend_FromMonthCounts_FindsPeakAndIgnoresInvalidMonths()
    {
        var trend = MonthlyTrend.FromMonthCounts(2026, [(1, 3), (10, 45), (10, 5), (13, 99), (0, 7)]);

        Assert.Equal(3, trend.Counts[0]);
        Assert.Equal(50, trend.Counts[9]);  // October: 45 + 5
        Assert.Equal(53, trend.Total);      // month 13 and month 0 are ignored
        Assert.Equal(10, trend.PeakMonth);
        Assert.Equal(50, trend.PeakCount);
    }

    // ---------- PagedResult (pagination footer) ----------

    [Theory]
    [InlineData(0, 5, 1)]   // empty table still shows "Page 1 of 1"
    [InlineData(5, 5, 1)]
    [InlineData(6, 5, 2)]
    [InlineData(48, 5, 10)]
    public void PagedResult_TotalPages_IsNeverZero(int totalCount, int pageSize, int expectedPages)
    {
        var page = new PagedResult<int> { TotalCount = totalCount, PageSize = pageSize };
        Assert.Equal(expectedPages, page.TotalPages);
    }

    [Fact]
    public void PagedResult_PreviousAndNext_FollowCurrentPage()
    {
        var first = new PagedResult<int> { Page = 1, PageSize = 5, TotalCount = 12 };
        var last = new PagedResult<int> { Page = 3, PageSize = 5, TotalCount = 12 };

        Assert.False(first.HasPrevious);
        Assert.True(first.HasNext);
        Assert.True(last.HasPrevious);
        Assert.False(last.HasNext);
    }

    // ---------- CSV export ----------

    [Fact]
    public void CsvExport_ContainsMetricsAndMonthlyRows()
    {
        var vm = new AdminDashboardViewModel
        {
            TotalEquipment = 120,
            PendingRequests = 4,
            BorrowTrend = MonthlyTrend.FromMonthCounts(2026, [(10, 45)])
        };

        var bytes = DashboardCsvExporter.Build(vm, new DateTime(2026, 12, 7, 20, 30, 0));
        var csv = Encoding.UTF8.GetString(bytes);

        Assert.Contains("Total Equipment,120", csv);
        Assert.Contains("Pending Borrow Requests,4", csv);
        Assert.Contains("Oct,45", csv);
        Assert.Contains("Total,45", csv);
        Assert.Contains("Generated,2026-12-07 20:30", csv);
    }

    [Theory]
    [InlineData("Physics Lab", "Physics Lab")]
    [InlineData("Lab 1, Room 2", "\"Lab 1, Room 2\"")]
    [InlineData("The \"Main\" Lab", "\"The \"\"Main\"\" Lab\"")]
    public void CsvEscape_QuotesOnlyWhenNeeded(string input, string expected)
    {
        Assert.Equal(expected, DashboardCsvExporter.Escape(input));
    }
}
