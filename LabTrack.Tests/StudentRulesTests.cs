using LabTrack.Models;
using LabTrack.Services.Students;
using LabTrack.ViewModels.Students;

namespace LabTrack.Tests;

/// <summary>Student portal: what each request means for the student, the tabs and the search.</summary>
public class StudentRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);
    // 9:00 PM on Dec 8, 2026 in the Philippines (UTC+8) = 13:00 UTC
    private static readonly DateTime DueUtc = new(2026, 12, 8, 13, 0, 0, DateTimeKind.Utc);

    private static (string Text, string Tone) Result(BorrowRequestStatus status, DateTime nowUtc, DateOnly? borrowDate = null,
                                                     DateTime? returnedAt = null, string? note = null) =>
        StudentRules.Result(status, borrowDate ?? Today, DueUtc, returnedAt, note, Today, nowUtc, "9:00 PM");

    [Fact]
    public void Pending_And_Approved()
    {
        Assert.Equal(("Waiting for the lab to approve", "blue"), Result(BorrowRequestStatus.Pending, DueUtc.AddHours(-5)));
        Assert.Equal(("Pick it up today", "blue"), Result(BorrowRequestStatus.Approved, DueUtc.AddHours(-5)));
        Assert.Equal(("Not picked up", "slate"), Result(BorrowRequestStatus.Approved, DueUtc.AddHours(-5), Today.AddDays(-2)));
    }

    [Fact]
    public void Borrowed_BeforeTheDeadline_SaysWhenToReturn()
    {
        Assert.Equal(("Return by 9:00 PM today", "amber"), Result(BorrowRequestStatus.Borrowed, DueUtc.AddHours(-2)));
        Assert.Equal(("Return by 9:00 PM today", "amber"), Result(BorrowRequestStatus.Borrowed, DueUtc)); // exactly 9:00 PM is not late
    }

    [Fact]
    public void Borrowed_AfterTheDeadline_IsOverdue()
    {
        Assert.Equal(("1 min late: return it now", "rose"), Result(BorrowRequestStatus.Borrowed, DueUtc.AddSeconds(61)));
        Assert.Equal(("2 h 30 min late: return it now", "rose"), Result(BorrowRequestStatus.Borrowed, DueUtc.AddMinutes(150)));
    }

    [Fact]
    public void Returned_OnTimeOrLate()
    {
        Assert.Equal(("On time", "emerald"), Result(BorrowRequestStatus.Returned, DueUtc.AddDays(1), returnedAt: DueUtc));
        Assert.Equal(("Late by 15 min", "amber"), Result(BorrowRequestStatus.Returned, DueUtc.AddDays(1), returnedAt: DueUtc.AddMinutes(15)));
    }

    [Fact]
    public void Rejected_ShowsTheLabsNote()
    {
        Assert.Equal(("All units are in use", "slate"), Result(BorrowRequestStatus.Rejected, DueUtc, note: " All units are in use "));
        Assert.Equal(("No reason given", "slate"), Result(BorrowRequestStatus.Rejected, DueUtc));
        Assert.Equal(("You cancelled it", "slate"), Result(BorrowRequestStatus.Cancelled, DueUtc));
    }

    [Fact]
    public void Tabs()
    {
        var active = Enum.GetValues<BorrowRequestStatus>().Where(s => StudentRules.InTab(StudentRequestTab.Active, s));
        Assert.Equal(new[] { BorrowRequestStatus.Pending, BorrowRequestStatus.Approved, BorrowRequestStatus.Borrowed }.OrderBy(s => s), active.OrderBy(s => s));
        Assert.True(StudentRules.InTab(StudentRequestTab.Returned, BorrowRequestStatus.Returned));
        Assert.True(StudentRules.InTab(StudentRequestTab.Closed, BorrowRequestStatus.Rejected));
        Assert.True(StudentRules.InTab(StudentRequestTab.Closed, BorrowRequestStatus.Cancelled));
        Assert.All(Enum.GetValues<BorrowRequestStatus>(), s => Assert.True(StudentRules.InTab(StudentRequestTab.All, s)));

        // every request is in exactly one of Active / Returned / Closed
        foreach (var s in Enum.GetValues<BorrowRequestStatus>())
        {
            var tabs = new[] { StudentRequestTab.Active, StudentRequestTab.Returned, StudentRequestTab.Closed }.Count(t => StudentRules.InTab(t, s));
            Assert.Equal(1, tabs);
        }
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("BR-00012", true)]
    [InlineData("br-00012", true)]
    [InlineData("12", true)]
    [InlineData("0012", true)]
    [InlineData("13", false)]
    [InlineData("physics", true)]
    [InlineData("multimeter", true)]
    [InlineData("workshop", true)]
    [InlineData("robotics", false)]
    public void Search(string? text, bool expected)
    {
        Assert.Equal(expected, StudentRules.Matches(text, 12, "Physics Laboratory", "Electronics workshop", ["Digital Multimeter", "Vernier Caliper"]));
    }
}
