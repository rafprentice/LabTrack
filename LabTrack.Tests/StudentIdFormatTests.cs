using LabTrack.Validation;

namespace LabTrack.Tests;

/// <summary>Student ID = 2-digit year + 6 digits (8 digits total), e.g. 26857575.</summary>
public class StudentIdFormatTests
{
    [Theory]
    [InlineData("26857575")]
    [InlineData("25000001")]
    [InlineData("00123456")]
    public void IsValid_AcceptsEightDigits(string id)
    {
        Assert.True(StudentIdFormat.IsValid(id));
    }

    [Theory]
    [InlineData("2685757")]       // 7 digits
    [InlineData("268575751")]     // 9 digits
    [InlineData("202624857575")]  // old 12-digit format
    [InlineData("26-857575")]     // dash not allowed
    [InlineData("2026-857575")]   // 4-digit year not allowed
    [InlineData(" 26857575")]     // spaces not allowed
    [InlineData("26857a75")]      // letters not allowed
    [InlineData("")]
    public void IsValid_RejectsAnythingElse(string id)
    {
        Assert.False(StudentIdFormat.IsValid(id));
    }

    [Fact]
    public void IsValid_RejectsNull()
    {
        Assert.False(StudentIdFormat.IsValid(null));
    }

    [Fact]
    public void YearAndNumber_AreSplitCorrectly()
    {
        Assert.Equal(2026, StudentIdFormat.Year("26857575"));
        Assert.Equal("857575", StudentIdFormat.Number("26857575"));
    }

    [Fact]
    public void YearAndNumber_AreNullForInvalidIds()
    {
        Assert.Null(StudentIdFormat.Year("2026-857575"));
        Assert.Null(StudentIdFormat.Number("abc"));
    }

    [Fact]
    public void Example_MatchesTheFormat()
    {
        Assert.True(StudentIdFormat.IsValid(StudentIdFormat.Example));
        Assert.Equal(StudentIdFormat.Length, StudentIdFormat.Example.Length);
    }
}
