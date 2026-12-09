using LabTrack.Data;
using LabTrack.Models;
using LabTrack.Services.Borrowing;
using LabTrack.ViewModels.Admin;
using LabTrack.ViewModels.Borrowing;

namespace LabTrack.Tests;

/// <summary>Same-day borrowing rules: 9:00 PM deadline, overdue, reminders, history.</summary>
public class BorrowRulesTests
{
    private static readonly TimeOnly NinePm = new(21, 0);
    private static readonly DateOnly Dec8 = new(2026, 12, 8);

    // Philippine time is UTC+8, so 9:00 PM on Dec 8 = 13:00 UTC on Dec 8.
    private static readonly DateTime DueUtc = new(2026, 12, 8, 13, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void DueAt_IsNinePmPhilippineTimeOnTheBorrowDate()
    {
        Assert.Equal(DueUtc, BorrowRules.DueAtUtc(Dec8, NinePm));
    }

    [Fact]
    public void BorrowingOptions_DefaultToNinePmAndOneHourReminder()
    {
        var options = new BorrowingOptions();
        Assert.Equal(NinePm, options.ReturnTimeOfDay);
        Assert.Equal(60, options.ReminderMinutesBefore);
        Assert.Equal("9:00 PM", BorrowRules.FormatTime(options.ReturnTimeOfDay));
    }

    [Theory]
    [InlineData(BorrowRequestStatus.Borrowed, -1, BorrowStatus.Borrowed)]   // 1 minute before 9 PM
    [InlineData(BorrowRequestStatus.Borrowed, 1, BorrowStatus.Overdue)]     // 1 minute after 9 PM
    [InlineData(BorrowRequestStatus.Returned, 120, BorrowStatus.Returned)]  // returned requests are never overdue
    [InlineData(BorrowRequestStatus.Pending, 120, BorrowStatus.Pending)]
    [InlineData(BorrowRequestStatus.Cancelled, 0, BorrowStatus.Cancelled)]
    public void DisplayStatus_TurnsBorrowedIntoOverdueAfterNinePm(BorrowRequestStatus saved, int minutesAfterDue, BorrowStatus expected)
    {
        Assert.Equal(expected, BorrowRules.DisplayStatus(saved, DueUtc, DueUtc.AddMinutes(minutesAfterDue)));
    }

    [Theory]
    [InlineData(-61, false)] // 7:59 PM: too early
    [InlineData(-60, true)]  // 8:00 PM: reminder time
    [InlineData(-15, true)]  // 8:45 PM
    [InlineData(0, true)]    // 9:00 PM exactly
    [InlineData(1, false)]   // after 9 PM: overdue notice instead
    public void Reminder_GoesOutInTheHourBeforeTheDeadline(int minutesFromDue, bool expected)
    {
        Assert.Equal(expected, BorrowRules.ReminderDue(BorrowRequestStatus.Borrowed, DueUtc, null, DueUtc.AddMinutes(minutesFromDue), 60));
    }

    [Fact]
    public void Reminder_IsSentOnlyOnceAndOnlyForItemsStillOut()
    {
        var at = DueUtc.AddMinutes(-30);
        Assert.False(BorrowRules.ReminderDue(BorrowRequestStatus.Borrowed, DueUtc, at.AddMinutes(-5), at, 60)); // already sent
        Assert.False(BorrowRules.ReminderDue(BorrowRequestStatus.Returned, DueUtc, null, at, 60));
        Assert.False(BorrowRules.ReminderDue(BorrowRequestStatus.Approved, DueUtc, null, at, 60));
    }

    [Fact]
    public void OverdueNotice_GoesOutOnceAfterTheDeadline()
    {
        Assert.False(BorrowRules.OverdueNoticeDue(BorrowRequestStatus.Borrowed, DueUtc, null, DueUtc));
        Assert.True(BorrowRules.OverdueNoticeDue(BorrowRequestStatus.Borrowed, DueUtc, null, DueUtc.AddMinutes(1)));
        Assert.False(BorrowRules.OverdueNoticeDue(BorrowRequestStatus.Borrowed, DueUtc, DueUtc.AddMinutes(1), DueUtc.AddMinutes(30)));
        Assert.False(BorrowRules.OverdueNoticeDue(BorrowRequestStatus.Returned, DueUtc, null, DueUtc.AddMinutes(30)));
    }

    [Theory]
    [InlineData(BorrowRequestStatus.Pending, BorrowRequestStatus.Approved, true)]
    [InlineData(BorrowRequestStatus.Pending, BorrowRequestStatus.Rejected, true)]
    [InlineData(BorrowRequestStatus.Approved, BorrowRequestStatus.Borrowed, true)]
    [InlineData(BorrowRequestStatus.Borrowed, BorrowRequestStatus.Returned, true)]
    [InlineData(BorrowRequestStatus.Pending, BorrowRequestStatus.Borrowed, false)]  // must be approved first
    [InlineData(BorrowRequestStatus.Returned, BorrowRequestStatus.Borrowed, false)]
    [InlineData(BorrowRequestStatus.Borrowed, BorrowRequestStatus.Cancelled, false)] // can't cancel once picked up
    public void StatusChanges_FollowTheWorkflow(BorrowRequestStatus from, BorrowRequestStatus to, bool allowed)
    {
        Assert.Equal(allowed, BorrowRules.CanChange(from, to));
    }

    [Fact]
    public void Reference_IsPaddedToFiveDigits()
    {
        Assert.Equal("BR-00012", BorrowRequest.FormatReference(12));
    }

    [Theory]
    [InlineData(45, "45 min")]
    [InlineData(60, "1 h")]
    [InlineData(125, "2 h 5 min")]
    [InlineData(1620, "1 day 3 h")]
    public void LateBy_IsReadable(int minutes, string expected)
    {
        Assert.Equal(expected, BorrowTimeline.LateBy(TimeSpan.FromMinutes(minutes)));
    }

    [Fact]
    public void Timeline_ShowsLateReturnInOrder()
    {
        var details = new BorrowRequestDetailsViewModel
        {
            BorrowerName = "Juan Dela Cruz",
            SavedStatus = BorrowRequestStatus.Returned,
            DueAtUtc = DueUtc,
            RequestedAt = DueUtc.AddHours(-10),
            DecidedAt = DueUtc.AddHours(-9),
            DecidedByName = "Physics Society",
            ReleasedAt = DueUtc.AddHours(-8),
            ReminderSentAt = DueUtc.AddHours(-1),
            OverdueNoticeSentAt = DueUtc.AddMinutes(1),
            ReturnedAt = DueUtc.AddMinutes(45)
        };

        var steps = BorrowTimeline.Build(details, "9:00 PM", DueUtc.AddHours(2));

        Assert.Equal(new[] { "Requested", "Approved", "Picked up", "Reminder sent", "Became overdue", "Overdue notice sent", "Returned" },
                     steps.Select(s => s.Title).ToArray());
        Assert.Equal("45 min late", steps[^1].Detail);
    }

    [Theory]
    [InlineData("2026-12-08T06:30:00Z")] // Tuesday 2:30 PM in the Philippines
    [InlineData("2026-12-09T21:10:00Z")] // Thursday 5:10 AM (before the lab opens)
    [InlineData("2026-12-10T13:30:00Z")] // Thursday 9:30 PM (after the return time)
    [InlineData("2026-12-13T02:00:00Z")] // Sunday 10:00 AM (Physics Laboratory is closed)
    public void DemoData_IsConsistent(string nowText)
    {
        var people = new DemoDataPlan.People("admin", "org-physics", "org-robotics", ["s1", "s2", "s3", "s4", "s5", "s6"]);
        var now = DateTime.Parse(nowText, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
        var bundle = DemoDataPlan.Build(now, NinePm, people, code => code);

        // Stock: Total = Available + In repair + units still out on borrowed requests, never negative
        foreach (var item in bundle.Equipment)
        {
            var out_ = bundle.Requests.Where(r => r.Status == BorrowRequestStatus.Borrowed)
                .SelectMany(r => r.Items).Where(i => i.Equipment == item)
                .Sum(i => ReturnCheckRules.Outstanding(i.Quantity, i.ReturnedQuantity, i.DamagedQuantity, i.MissingQuantity));
            Assert.True(item.AvailableQuantity >= 0);
            Assert.Equal(item.TotalQuantity, item.AvailableQuantity + item.InRepairQuantity + out_);
        }

        foreach (var r in bundle.Requests)
        {
            Assert.NotEmpty(r.Items);
            Assert.All(r.Items, i => Assert.Same(r.Laboratory, i.Equipment!.Laboratory)); // one lab per request
            Assert.All(r.Items, i => Assert.True(i.Quantity >= 1));                        // database check constraint
            Assert.All(r.Items, i => Assert.True(i.ReturnedQuantity + i.DamagedQuantity + i.MissingQuantity <= i.Quantity));
            Assert.Equal(r.Items.Count, r.Items.Select(i => i.Equipment).Distinct().Count()); // unique (request, equipment) index
            Assert.Equal(BorrowRules.DueAtUtc(r.BorrowDate, NinePm), r.DueAtUtc);
            Assert.True(r.RequestedAt <= now);
            // nobody borrows from a lab on its weekly closed day or a closed date
            Assert.False(LabTrack.Services.Inventory.LabCalendarRules.IsClosedWeekday(r.Laboratory!.ClosedWeekdays, r.BorrowDate.DayOfWeek));
            Assert.DoesNotContain(bundle.ClosedDays, c => c.Date == r.BorrowDate && (c.LaboratoryId == null && c.Laboratory == null || c.Laboratory == r.Laboratory));
        }

        // Every status is represented; approvals waiting for pick-up have a code
        foreach (var status in Enum.GetValues<BorrowRequestStatus>())
            Assert.Contains(bundle.Requests, r => r.Status == status);
        Assert.All(bundle.Requests.Where(r => r.Status == BorrowRequestStatus.Approved), r => Assert.NotNull(r.PickUpCode));
        Assert.InRange(bundle.Requests.Count, 25, 40); // small, but enough for every page
    }

    [Fact]
    public void DemoData_ShowsEveryFeature()
    {
        var people = new DemoDataPlan.People("admin", "org-physics", "org-robotics", ["s1", "s2", "s3", "s4", "s5", "s6"]);
        var now = new DateTime(2026, 12, 8, 6, 30, 0, DateTimeKind.Utc); // 2:30 PM in the Philippines
        var bundle = DemoDataPlan.Build(now, NinePm, people, code => code);
        var borrowed = bundle.Requests.Where(r => r.Status == BorrowRequestStatus.Borrowed).ToList();

        Assert.Single(bundle.Requests, r => BorrowRules.IsOverdue(r.Status, r.DueAtUtc, now));                 // Overdue
        Assert.Contains(borrowed, r => r.Items.Any(i => i.ReturnedQuantity > 0));                              // partly returned
        Assert.Contains(bundle.ReturnRecords, x => x.DamagedUnits > 0 && !string.IsNullOrEmpty(x.Note));         // damaged, with a note
        Assert.Contains(bundle.Equipment, e => e.InRepairQuantity > 0);                                         // In repair
        Assert.Contains(bundle.Requests, r => BorrowWorkflowRules.WhoCancelled(r.DecisionNote) == CancelledBy.Expired && r.Status == BorrowRequestStatus.Cancelled);
        var problem = Assert.Single(bundle.ProblemReports);
        Assert.Equal(BorrowRequestStatus.Borrowed, problem.BorrowRequest!.Status);                              // "Something wrong?" while out
        Assert.Contains(problem.BorrowRequest.Items, i => i.Equipment == problem.Equipment);
        Assert.Contains(bundle.Labs, l => l.ClosedWeekdays != 0);                                               // closed on Sundays
        Assert.Contains(bundle.ClosedDays, c => c.LaboratoryId == null && c.Laboratory == null);                // school holiday
        Assert.Contains(bundle.ClosedDays, c => c.Laboratory != null);                                          // a lab's own date
        Assert.All(bundle.ClosedDays, c => Assert.True(c.Date > DateOnly.FromDateTime(now.AddHours(8))));      // nothing closed today

        // Notification texts get the request numbers once the requests are saved
        for (var i = 0; i < bundle.Requests.Count; i++) bundle.Requests[i].Id = i + 1;
        Assert.Contains(bundle.Notifications, n => n.Title.Contains(DemoDataPlan.RefToken) || n.Message.Contains(DemoDataPlan.RefToken));
        DemoDataPlan.FillReferences(bundle.Notifications);
        Assert.DoesNotContain(bundle.Notifications, n => n.Title.Contains(DemoDataPlan.RefToken) || n.Message.Contains(DemoDataPlan.RefToken));
        Assert.Contains(bundle.Notifications, n => n.Title.StartsWith("Problem reported on BR-0"));
    }
}
