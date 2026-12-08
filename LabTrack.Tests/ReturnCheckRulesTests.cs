using LabTrack.Models;
using LabTrack.Services.Borrowing;
using LabTrack.Services.Inventory;

namespace LabTrack.Tests;

/// <summary>Recording returns (in parts, damaged, missing), the pick-up code, and units set aside for repair.</summary>
public class ReturnCheckRulesTests
{
    private static ReturnLine Line(int id, int outstanding, int good = 0, int damaged = 0, int missing = 0) =>
        new(id, $"Item {id}", outstanding, good, damaged, missing);

    private static List<string> Fields(IEnumerable<LabTrack.Services.Accounts.FieldError> errors) => errors.Select(e => e.Field).ToList();

    // ------------------------------------------------------------------ what is still out

    [Theory]
    [InlineData(3, 0, 0, 0, 3)]
    [InlineData(3, 2, 0, 0, 1)]
    [InlineData(3, 1, 1, 1, 0)]
    [InlineData(2, 2, 1, 0, 0)] // never below zero
    public void Outstanding_IsWhatHasntComeBack(int quantity, int returned, int damaged, int missing, int expected)
    {
        Assert.Equal(expected, ReturnCheckRules.Outstanding(quantity, returned, damaged, missing));
    }

    [Fact]
    public void Outcome_OldReturnedRequests_CountAsCompleteAndFine()
    {
        Assert.Equal((3, 0, 0), ReturnCheckRules.Outcome(BorrowRequestStatus.Returned, 3, 0, 0, 0));   // returned before return checks
        Assert.Equal((2, 1, 0), ReturnCheckRules.Outcome(BorrowRequestStatus.Returned, 3, 2, 1, 0));
        Assert.Equal((0, 0, 0), ReturnCheckRules.Outcome(BorrowRequestStatus.Borrowed, 3, 0, 0, 0));   // still out: nothing back yet
    }

    // ------------------------------------------------------------------ validation

    [Fact]
    public void Validate_AllFine_NoNoteNeeded()
    {
        Assert.Empty(ReturnCheckRules.Validate([Line(1, 3, good: 3), Line(2, 2, good: 2)], null));
    }

    [Fact]
    public void Validate_PartialReturn_IsAllowed()
    {
        var lines = new List<ReturnLine> { Line(1, 3, good: 2), Line(2, 2) };
        Assert.Empty(ReturnCheckRules.Validate(lines, null));
        Assert.False(ReturnCheckRules.Completes(lines));
        Assert.Equal("Item 1 ×1, Item 2 ×2", ReturnCheckRules.StillOut(lines));
    }

    [Fact]
    public void Validate_NothingEntered()
    {
        Assert.Equal(new List<string> { "" }, Fields(ReturnCheckRules.Validate([Line(1, 3), Line(2, 2)], null)));
    }

    [Fact]
    public void Validate_MoreThanIsOut_OrNegative_IsAnErrorOnThatLine()
    {
        var errors = ReturnCheckRules.Validate([Line(1, 3, good: 2, damaged: 2), Line(2, 2, good: -1), Line(3, 1, good: 1)], "Cracked screen.");
        Assert.Equal(new List<string> { "line[1]", "line[2]" }, Fields(errors));
        Assert.Contains("only 3 still out", errors[0].Message);
    }

    [Fact]
    public void Validate_DamagedOrMissing_NeedsANote()
    {
        Assert.Equal(new List<string> { "Note" }, Fields(ReturnCheckRules.Validate([Line(1, 3, good: 2, damaged: 1)], "  ")));
        Assert.Equal(new List<string> { "Note" }, Fields(ReturnCheckRules.Validate([Line(1, 3, missing: 1)], null)));
        Assert.Empty(ReturnCheckRules.Validate([Line(1, 3, good: 2, damaged: 1)], "Bent connector."));
        Assert.Equal(new List<string> { "Note" }, Fields(ReturnCheckRules.Validate([Line(1, 3, damaged: 1)], new string('x', 301))));
    }

    [Fact]
    public void Describe_SaysWhatCameBack()
    {
        var lines = new List<ReturnLine> { Line(1, 3, good: 2, damaged: 1), Line(2, 2, good: 1, missing: 1) };
        Assert.True(ReturnCheckRules.Completes(lines));
        Assert.Equal("Item 1 ×2 back, Item 1 ×1 damaged, Item 2 ×1 back, Item 2 ×1 missing", ReturnCheckRules.Describe(lines));
        Assert.Equal("", ReturnCheckRules.StillOut(lines));
    }

    // ------------------------------------------------------------------ pick-up code

    [Fact]
    public void PickUpCode_SixReadableCharacters()
    {
        for (var i = 0; i < 200; i++)
        {
            var code = ReturnCheckRules.NewPickUpCode();
            Assert.Equal(6, code.Length);
            Assert.True(code.All(ch => ReturnCheckRules.CodeAlphabet.Contains(ch)));
            Assert.False(code.Any(ch => "01ILO".Contains(ch)));
        }
        Assert.Equal("K7P-2QX", ReturnCheckRules.FormatCode("K7P2QX"));
    }

    [Theory]
    [InlineData("K7P2QX", "K7P2QX", true)]
    [InlineData("K7P2QX", "k7p-2qx", true)]
    [InlineData("K7P2QX", " k7p 2qx ", true)]
    [InlineData("K7P2QX", "K7P2QY", false)]
    [InlineData("K7P2QX", "", false)]
    [InlineData("K7P2QX", null, false)]
    [InlineData(null, "", true)]    // approved before pick-up codes existed
    public void PickUpCode_Matches_IgnoringCaseSpacesAndDashes(string? expected, string? entered, bool match)
    {
        Assert.Equal(match, ReturnCheckRules.CodeMatches(expected, entered));
    }

    // ------------------------------------------------------------------ units set aside for repair

    [Fact]
    public void ChangeTotal_KeepsRepairUnits()
    {
        // 10 owned: 6 on the shelf, 2 borrowed, 2 in repair
        var ok = EquipmentRules.ChangeTotal(10, 6, 12, inRepair: 2);
        Assert.True(ok.Ok);
        Assert.Equal(8, ok.NewAvailable);

        var tooLow = EquipmentRules.ChangeTotal(10, 6, 3, inRepair: 2);
        Assert.False(tooLow.Ok);
        Assert.Contains("can't be lower than 4", tooLow.Error!);

        Assert.Equal((true, 2, (string?)null), EquipmentRules.ChangeTotal(10, 6, 6, inRepair: 2)); // exactly borrowed + repair
    }

    [Fact]
    public void RepairCount_MustBeBetweenOneAndWhatIsInRepair()
    {
        Assert.Null(EquipmentRules.CheckRepairCount(2, 1));
        Assert.Null(EquipmentRules.CheckRepairCount(2, 2));
        Assert.NotNull(EquipmentRules.CheckRepairCount(2, 3));
        Assert.NotNull(EquipmentRules.CheckRepairCount(2, 0));
        Assert.NotNull(EquipmentRules.CheckRepairCount(0, 1));
    }
}
