using LabTrack.Models;
using LabTrack.Services.Borrowing;
using LabTrack.ViewModels.Borrowing;
using LabTrack.ViewModels.Returns;

namespace LabTrack.Tests;

/// <summary>Returns &amp; Overdue rules: late returns, the hourly reminder limit, on-time rate, repeat late borrowers.</summary>
public class ReturnRulesTests
{
    // 9:00 PM on Dec 8, 2026 in the Philippines (UTC+8) = 13:00 UTC
    private static readonly DateTime DueUtc = new(2026, 12, 8, 13, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime NoticeUtc = DueUtc.AddMinutes(1); // automatic overdue notice, 9:01 PM

    [Fact]
    public void LateReturn_IsAfterTheDeadline_NotAtIt()
    {
        Assert.False(ReturnRules.IsLateReturn(DueUtc, DueUtc));              // exactly 9:00 PM is on time
        Assert.True(ReturnRules.IsLateReturn(DueUtc.AddSeconds(1), DueUtc)); // 9:00:01 PM is late
        Assert.False(ReturnRules.IsLateReturn(DueUtc.AddHours(-3), DueUtc));
        Assert.False(ReturnRules.IsLateReturn(null, DueUtc));                // not returned yet
    }

    [Fact]
    public void Reminder_NotPossibleUntilOverdue()
    {
        var before = ReturnRules.FollowUp(BorrowRequestStatus.Borrowed, DueUtc, null, null, DueUtc.AddMinutes(-5));
        Assert.Equal(FollowUpState.NotOverdue, before.State);

        var returned = ReturnRules.FollowUp(BorrowRequestStatus.Returned, DueUtc, NoticeUtc, null, DueUtc.AddHours(5));
        Assert.Equal(FollowUpState.NotOverdue, returned.State);
    }

    [Fact]
    public void Reminder_WaitsForTheAutomaticOverdueNotice()
    {
        var (state, availableAt) = ReturnRules.FollowUp(BorrowRequestStatus.Borrowed, DueUtc, null, null, DueUtc.AddSeconds(30));
        Assert.Equal(FollowUpState.WaitingForAutomaticNotice, state);
        Assert.Null(availableAt);
    }

    [Fact]
    public void Reminder_AllowedOneHourAfterTheNotice()
    {
        var early = ReturnRules.FollowUp(BorrowRequestStatus.Borrowed, DueUtc, NoticeUtc, null, NoticeUtc.AddMinutes(59));
        Assert.Equal(FollowUpState.CoolingDown, early.State);
        Assert.Equal(NoticeUtc.AddHours(1), early.AvailableAtUtc); // 10:01 PM

        var onTheHour = ReturnRules.FollowUp(BorrowRequestStatus.Borrowed, DueUtc, NoticeUtc, null, NoticeUtc.AddHours(1));
        Assert.Equal(FollowUpState.Available, onTheHour.State);
    }

    [Fact]
    public void Reminder_HourIsCountedFromTheLastReminder()
    {
        var lastReminder = NoticeUtc.AddHours(3); // sent at 12:01 AM
        var (state, availableAt) = ReturnRules.FollowUp(BorrowRequestStatus.Borrowed, DueUtc, NoticeUtc, lastReminder, lastReminder.AddMinutes(20));

        Assert.Equal(FollowUpState.CoolingDown, state);
        Assert.Equal(lastReminder.AddHours(1), availableAt);
    }

    [Theory]
    [InlineData(14, 16, 88)]  // 87.5 rounds up
    [InlineData(11, 12, 92)]
    [InlineData(1, 3, 33)]
    [InlineData(5, 5, 100)]
    public void OnTimePercent_IsRounded(int onTime, int total, int expected)
    {
        Assert.Equal(expected, ReturnRules.OnTimePercent(onTime, total));
    }

    [Fact]
    public void OnTimePercent_IsEmptyWithoutReturns()
    {
        Assert.Null(ReturnRules.OnTimePercent(0, 0));
    }

    [Fact]
    public void TimeLeft_CountsDownToTheDeadline()
    {
        Assert.Equal("45 min left", ReturnRules.TimeLeft(DueUtc, DueUtc.AddMinutes(-45)));
        Assert.Equal("6 h 30 min left", ReturnRules.TimeLeft(DueUtc, DueUtc.AddMinutes(-390)));
        Assert.Equal("Due now", ReturnRules.TimeLeft(DueUtc, DueUtc));
    }

    [Fact]
    public void DescribeItems_NamesTheFirstItemAndCountsTheRest()
    {
        Assert.Equal("your items", ReturnRules.DescribeItems([]));
        Assert.Equal("Digital Multimeter ×3", ReturnRules.DescribeItems([("Digital Multimeter", 3)]));
        Assert.Equal("Digital Multimeter ×3 and 1 more item", ReturnRules.DescribeItems([("Digital Multimeter", 3), ("Vernier Caliper", 1)]));
        Assert.Equal("Projector ×1 and 2 more items", ReturnRules.DescribeItems([("Projector", 1), ("HDMI Cable", 2), ("Laptop", 1)]));
    }

    [Fact]
    public void RepeatLateBorrowers_NeedTwoLatesAndAreSortedByCount()
    {
        static LateEvent Late(int id, string who, int daysAgo, bool stillOut = false) =>
            new(id, who, who.ToUpperInvariant(), null, BorrowerType.Student, DueUtc.AddDays(-daysAgo), stillOut);

        var list = ReturnRules.RepeatLateBorrowers(
        [
            Late(1, "ana", 40), Late(2, "ana", 10),                       // 2 times
            Late(3, "mark", 60), Late(4, "mark", 30), Late(5, "mark", 5), // 3 times
            Late(6, "luis", 0, stillOut: true),                           // once: not listed
            Late(7, "juan", 20), Late(8, "juan", 1, stillOut: true)       // 2 times, overdue now
        ]);

        Assert.Equal(new[] { "mark", "juan", "ana" }, list.Select(b => b.BorrowerId).ToArray()); // most lates, then most recent
        Assert.Equal(3, list[0].LateCount);
        Assert.Equal(5, list[0].LatestRequestId);
        Assert.True(list[1].CurrentlyOverdue);
        Assert.False(list[2].CurrentlyOverdue);
    }

    [Fact]
    public void ReturnsQuery_SwitchingTabsDropsReturnedOnlyFilters()
    {
        var query = new ReturnsQuery
        {
            Tab = ReturnsTab.Returned, Search = "maria", ReturnedOn = new DateOnly(2026, 12, 8), Timing = ReturnTiming.Late, Page = 3
        };

        var same = query.ToRouteValues();
        Assert.Equal("Returned", same["tab"]);
        Assert.Equal("2026-12-08", same["returnedOn"]);
        Assert.Equal("Late", same["timing"]);
        Assert.Equal("3", same["page"]);

        var overdue = query.ToRouteValues(tab: ReturnsTab.Overdue);
        Assert.False(overdue.ContainsKey("tab"));        // Overdue is the default tab
        Assert.False(overdue.ContainsKey("returnedOn"));
        Assert.False(overdue.ContainsKey("timing"));
        Assert.False(overdue.ContainsKey("page"));       // back to page 1
        Assert.Equal("maria", overdue["search"]);         // the search stays
    }

    [Fact]
    public void Timeline_ShowsRemindersSentByHand()
    {
        var details = new BorrowRequestDetailsViewModel
        {
            BorrowerName = "Luis Reyes",
            SavedStatus = BorrowRequestStatus.Borrowed,
            DueAtUtc = DueUtc,
            RequestedAt = DueUtc.AddHours(-9),
            ReleasedAt = DueUtc.AddHours(-7),
            OverdueNoticeSentAt = NoticeUtc,
            FollowUps = [new FollowUpEntry(NoticeUtc.AddHours(2), "System Administrator"), new FollowUpEntry(NoticeUtc.AddHours(4), null)]
        };

        var steps = BorrowTimeline.Build(details, "9:00 PM", NoticeUtc.AddHours(5));

        Assert.Equal(new[] { "Requested", "Picked up", "Became overdue", "Overdue notice sent", "Reminder sent again", "Reminder sent again" },
                     steps.Select(s => s.Title).ToArray());
        Assert.Equal("by System Administrator", steps[4].Detail);
        Assert.Equal("Sent by hand", steps[5].Detail);
    }
}
