using LabTrack.Models;
using LabTrack.Services.Accounts;
using LabTrack.Services.Borrowing;
using LabTrack.Services.Students;

namespace LabTrack.Tests;

/// <summary>Request Equipment and the laboratory's actions: limits, stock, the 9:00 PM cut-off and who may do what.</summary>
public class BorrowWorkflowRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);
    // 9:00 PM on Dec 8, 2026 in the Philippines (UTC+8) = 13:00 UTC
    private static readonly DateTime DueUtc = new(2026, 12, 8, 13, 0, 0, DateTimeKind.Utc);
    private static readonly TimeOnly NinePm = new(21, 0);

    private static CartLine Line(int id, int qty, int requestable = 10, EquipmentCondition condition = EquipmentCondition.Good) =>
        new(id, $"Item {id}", qty, requestable, condition);

    private static List<string> Fields(IEnumerable<FieldError> errors) => errors.Select(e => e.Field).ToList();

    // ------------------------------------------------------------------ stock

    [Fact]
    public void Requestable_IsWhatIsOnTheShelf_MinusTodaysApprovals()
    {
        Assert.Equal(7, BorrowWorkflowRules.Requestable(10, 3, EquipmentCondition.Good));
        Assert.Equal(0, BorrowWorkflowRules.Requestable(2, 5, EquipmentCondition.Good));   // never below zero
        Assert.Equal(4, BorrowWorkflowRules.Requestable(4, 0, EquipmentCondition.NeedsRepair)); // still lendable
    }

    [Fact]
    public void Requestable_IsZero_ForDamagedOrUnderMaintenance()
    {
        Assert.Equal(0, BorrowWorkflowRules.Requestable(10, 0, EquipmentCondition.Damaged));
        Assert.Equal(0, BorrowWorkflowRules.Requestable(10, 0, EquipmentCondition.UnderMaintenance));
        Assert.False(BorrowWorkflowRules.IsLendable(EquipmentCondition.Damaged));
        Assert.True(BorrowWorkflowRules.IsLendable(EquipmentCondition.Good));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-3, 0)]
    [InlineData(1, 1)]
    [InlineData(5, 5)]
    [InlineData(22, 5)]
    public void MaxFor_IsCappedAtFiveUnits(int requestable, int expected)
    {
        Assert.Equal(expected, BorrowWorkflowRules.MaxFor(requestable));
    }

    // ------------------------------------------------------------------ 9:00 PM cut-off

    [Theory]
    [InlineData(8, 0, true)]
    [InlineData(20, 59, true)]
    [InlineData(21, 0, false)]
    [InlineData(23, 30, false)]
    public void Requests_AreOpenUntilNinePm(int hour, int minute, bool open)
    {
        Assert.Equal(open, BorrowWorkflowRules.IsOpen(new DateTime(2026, 12, 8, hour, minute, 0), NinePm));
    }

    // ------------------------------------------------------------------ validation

    [Fact]
    public void Validate_AGoodRequest_HasNoErrors()
    {
        Assert.Empty(BorrowWorkflowRules.Validate([Line(1, 2), Line(2, 0), Line(3, 5)], "Physics 101 lab activity"));
    }

    [Fact]
    public void Validate_NothingPicked_AndNoPurpose()
    {
        var errors = BorrowWorkflowRules.Validate([Line(1, 0), Line(2, 0)], "   ");
        Assert.Equal(new List<string> { "", "Purpose" }, Fields(errors));
    }

    [Fact]
    public void Validate_PurposeLongerThan300Characters()
    {
        var errors = BorrowWorkflowRules.Validate([Line(1, 1)], new string('a', 301));
        Assert.Equal("Purpose", Assert.Single(errors).Field);
        Assert.Empty(BorrowWorkflowRules.Validate([Line(1, 1)], new string('a', 300)));
    }

    [Fact]
    public void Validate_MoreThanTenItems()
    {
        var lines = Enumerable.Range(1, 11).Select(i => Line(i, 1)).ToList();
        Assert.Equal("", Assert.Single(BorrowWorkflowRules.Validate(lines, "Org fair")).Field);
        Assert.Empty(BorrowWorkflowRules.Validate(lines.Take(10).ToList(), "Org fair"));
    }

    [Fact]
    public void Validate_EachItem_IsCheckedOnItsOwnField()
    {
        var errors = BorrowWorkflowRules.Validate(
        [
            Line(1, 6),                                          // more than 5
            Line(2, 3, requestable: 2),                          // more than is left
            Line(3, 1, requestable: 0),                          // none left
            Line(4, 1, condition: EquipmentCondition.Damaged),   // can't be borrowed
            Line(5, -1),                                         // nonsense
            Line(6, 5, requestable: 5),                          // fine
        ], "Thesis");
        Assert.Equal(new List<string> { "Qty[1]", "Qty[2]", "Qty[3]", "Qty[4]", "Qty[5]" }, Fields(errors));
        Assert.Contains("at most 5", errors[0].Message);
        Assert.Contains("only 2 left", errors[1].Message);
        Assert.Contains("none left", errors[2].Message);
        Assert.Contains("can't be borrowed", errors[3].Message);
    }

    // ------------------------------------------------------------------ who handles a laboratory

    [Fact]
    public void CanManage_TheLabsOrganization_OrTheAdminForLabsWithoutOne()
    {
        Assert.True(BorrowWorkflowRules.CanManage("org-1", "org-1", isAdmin: false));
        Assert.False(BorrowWorkflowRules.CanManage("org-1", "org-2", isAdmin: false));
        Assert.False(BorrowWorkflowRules.CanManage("org-1", "admin-1", isAdmin: true));  // the Admin doesn't act for an organization
        Assert.True(BorrowWorkflowRules.CanManage(null, "admin-1", isAdmin: true));      // e.g. Computer Laboratory 4
        Assert.False(BorrowWorkflowRules.CanManage(null, "org-1", isAdmin: false));
    }

    // ------------------------------------------------------------------ the request's steps

    [Fact]
    public void Approve_OnlyPending_ForToday_BeforeNinePm()
    {
        var before = DueUtc.AddHours(-3);
        Assert.True(BorrowWorkflowRules.CanApprove(BorrowRequestStatus.Pending, Today, Today, DueUtc, before));
        Assert.False(BorrowWorkflowRules.CanApprove(BorrowRequestStatus.Pending, Today, Today, DueUtc, DueUtc));       // 9:00 PM sharp
        Assert.False(BorrowWorkflowRules.CanApprove(BorrowRequestStatus.Pending, Today.AddDays(-1), Today, DueUtc, before)); // yesterday's
        Assert.False(BorrowWorkflowRules.CanApprove(BorrowRequestStatus.Approved, Today, Today, DueUtc, before));
        Assert.True(BorrowWorkflowRules.CanReject(BorrowRequestStatus.Pending));
        Assert.False(BorrowWorkflowRules.CanReject(BorrowRequestStatus.Approved));
    }

    [Fact]
    public void PickUp_OnlyApproved_ForToday_BeforeNinePm()
    {
        var before = DueUtc.AddMinutes(-1);
        Assert.True(BorrowWorkflowRules.CanPickUp(BorrowRequestStatus.Approved, Today, Today, DueUtc, before));
        Assert.False(BorrowWorkflowRules.CanPickUp(BorrowRequestStatus.Approved, Today, Today, DueUtc, DueUtc.AddMinutes(5)));
        Assert.False(BorrowWorkflowRules.CanPickUp(BorrowRequestStatus.Pending, Today, Today, DueUtc, before));
        Assert.False(BorrowWorkflowRules.CanPickUp(BorrowRequestStatus.Borrowed, Today, Today, DueUtc, before));
    }

    [Fact]
    public void Return_And_Cancel()
    {
        Assert.True(BorrowWorkflowRules.CanReturn(BorrowRequestStatus.Borrowed));
        Assert.False(BorrowWorkflowRules.CanReturn(BorrowRequestStatus.Approved));
        Assert.True(BorrowWorkflowRules.CanCancel(BorrowRequestStatus.Pending));
        Assert.True(BorrowWorkflowRules.CanCancel(BorrowRequestStatus.Approved));
        Assert.False(BorrowWorkflowRules.CanCancel(BorrowRequestStatus.Borrowed));
        Assert.False(BorrowWorkflowRules.CanCancel(BorrowRequestStatus.Returned));
        Assert.False(BorrowWorkflowRules.CanCancel(BorrowRequestStatus.Rejected));
    }

    // ------------------------------------------------------------------ after approval: 8:30 PM notice, 9:00 PM expiry, lab cancel

    [Fact]
    public void PickUpNotice_IsDue_FromEightThirty_UntilNine_ForApprovedOnly()
    {
        Assert.False(BorrowWorkflowRules.PickUpNoticeDue(BorrowRequestStatus.Approved, DueUtc, DueUtc.AddMinutes(-31), 30)); // 8:29 PM
        Assert.True(BorrowWorkflowRules.PickUpNoticeDue(BorrowRequestStatus.Approved, DueUtc, DueUtc.AddMinutes(-30), 30));  // 8:30 PM
        Assert.True(BorrowWorkflowRules.PickUpNoticeDue(BorrowRequestStatus.Approved, DueUtc, DueUtc.AddMinutes(-1), 30));   // 8:59 PM
        Assert.False(BorrowWorkflowRules.PickUpNoticeDue(BorrowRequestStatus.Approved, DueUtc, DueUtc, 30));                 // 9:00 PM: it expires instead
        Assert.False(BorrowWorkflowRules.PickUpNoticeDue(BorrowRequestStatus.Borrowed, DueUtc, DueUtc.AddMinutes(-10), 30));
    }

    [Fact]
    public void Expires_AtNinePm_WhenStillApproved()
    {
        Assert.False(BorrowWorkflowRules.ShouldExpire(BorrowRequestStatus.Approved, DueUtc, DueUtc.AddSeconds(-1)));
        Assert.True(BorrowWorkflowRules.ShouldExpire(BorrowRequestStatus.Approved, DueUtc, DueUtc));
        Assert.True(BorrowWorkflowRules.ShouldExpire(BorrowRequestStatus.Approved, DueUtc, DueUtc.AddDays(3)));
        Assert.False(BorrowWorkflowRules.ShouldExpire(BorrowRequestStatus.Borrowed, DueUtc, DueUtc.AddHours(1))); // picked up: overdue, not expired
        Assert.False(BorrowWorkflowRules.ShouldExpire(BorrowRequestStatus.Pending, DueUtc, DueUtc.AddHours(1)));
        Assert.Equal("Not picked up by 9:00 PM", BorrowWorkflowRules.ExpiredNote("9:00 PM"));
    }

    [Fact]
    public void WhoCancelled_IsTold_ByTheNote()
    {
        Assert.Equal(CancelledBy.Student, BorrowWorkflowRules.WhoCancelled(null));
        Assert.Equal(CancelledBy.Student, BorrowWorkflowRules.WhoCancelled("  "));
        Assert.Equal(CancelledBy.Expired, BorrowWorkflowRules.WhoCancelled(BorrowWorkflowRules.ExpiredNote("9:00 PM")));
        Assert.Equal(CancelledBy.Laboratory, BorrowWorkflowRules.WhoCancelled("The projector lamp broke."));
        Assert.True(BorrowWorkflowRules.CanLabCancel(BorrowRequestStatus.Approved));
        Assert.False(BorrowWorkflowRules.CanLabCancel(BorrowRequestStatus.Pending));  // pending: Reject instead
        Assert.False(BorrowWorkflowRules.CanLabCancel(BorrowRequestStatus.Borrowed));
    }

    [Fact]
    public void Student_SeesWhyARequestWasCancelled()
    {
        (string, string) Result(string? note) =>
            StudentRules.Result(BorrowRequestStatus.Cancelled, Today, DueUtc, null, note, Today, DueUtc.AddHours(1), "9:00 PM");
        Assert.Equal(("You cancelled it", "slate"), Result(null));
        Assert.Equal(("Not picked up by 9:00 PM", "slate"), Result("Not picked up by 9:00 PM"));
        Assert.Equal(("Cancelled by the lab: The lamp broke.", "rose"), Result("The lamp broke."));
    }

    // ------------------------------------------------------------------ student: edit, request again, low stock

    [Fact]
    public void Edit_OnlyPending_ForToday_BeforeNinePm()
    {
        var before = DueUtc.AddHours(-2);
        Assert.True(BorrowWorkflowRules.CanEdit(BorrowRequestStatus.Pending, Today, Today, DueUtc, before));
        Assert.False(BorrowWorkflowRules.CanEdit(BorrowRequestStatus.Pending, Today, Today, DueUtc, DueUtc));
        Assert.False(BorrowWorkflowRules.CanEdit(BorrowRequestStatus.Pending, Today.AddDays(-1), Today, DueUtc, before));
        Assert.False(BorrowWorkflowRules.CanEdit(BorrowRequestStatus.Approved, Today, Today, DueUtc, before)); // the lab already decided
    }

    [Fact]
    public void RequestAgain_FromFinishedRequests()
    {
        Assert.True(BorrowWorkflowRules.CanRequestAgain(BorrowRequestStatus.Returned));
        Assert.True(BorrowWorkflowRules.CanRequestAgain(BorrowRequestStatus.Rejected));
        Assert.True(BorrowWorkflowRules.CanRequestAgain(BorrowRequestStatus.Cancelled));
        Assert.False(BorrowWorkflowRules.CanRequestAgain(BorrowRequestStatus.Pending));
        Assert.False(BorrowWorkflowRules.CanRequestAgain(BorrowRequestStatus.Borrowed));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void LowStock_WarnsAtOneOrTwoLeft(int requestable, bool low)
    {
        Assert.Equal(low, BorrowWorkflowRules.IsLowStock(requestable));
    }
}
