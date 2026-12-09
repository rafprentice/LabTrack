using LabTrack.Models;
using LabTrack.Services.Accounts;
using LabTrack.Services.Borrowing;
using LabTrack.Services.Email;
using LabTrack.Services.Inventory;

namespace LabTrack.Tests;

/// <summary>
/// Lab closed days, the temporary password, "Something wrong?", the borrow slip and email copies.
/// </summary>
public class ShouldFeatureRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 8); // a Tuesday

    // ------------------------------------------------------------------ closed days: weekly

    [Fact]
    public void Mask_RoundTripsTheWeekdays_MondayFirst()
    {
        var mask = LabCalendarRules.Mask([DayOfWeek.Sunday, DayOfWeek.Saturday]);
        Assert.Equal(1 | (1 << 6), mask);
        Assert.Equal(new[] { DayOfWeek.Saturday, DayOfWeek.Sunday }, LabCalendarRules.Days(mask));
        Assert.True(LabCalendarRules.IsClosedWeekday(mask, DayOfWeek.Sunday));
        Assert.False(LabCalendarRules.IsClosedWeekday(mask, DayOfWeek.Monday));
        Assert.Equal(0, LabCalendarRules.Mask(null));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "Closed on Sundays")]
    [InlineData(65, "Closed on Saturdays and Sundays")]
    [InlineData(67, "Closed on Mondays, Saturdays and Sundays")]
    public void DescribeWeekdays_ReadsLikeASentence(int mask, string? expected)
    {
        Assert.Equal(expected, LabCalendarRules.DescribeWeekdays(mask));
    }

    // ------------------------------------------------------------------ closed days: which reason wins

    [Fact]
    public void ClosedReason_SchoolHoliday_ClosesEveryLab()
    {
        var dates = new[] { new ClosedDate(null, Today, "Feast of the Immaculate Conception") };
        Assert.Equal("Feast of the Immaculate Conception (school holiday)", LabCalendarRules.ClosedReason(Today, 1, 0, dates));
        Assert.Equal("Feast of the Immaculate Conception (school holiday)", LabCalendarRules.ClosedReason(Today, 2, 0, dates));
    }

    [Fact]
    public void ClosedReason_LabDate_OnlyClosesThatLab()
    {
        var dates = new[] { new ClosedDate(1, Today, "Inventory count") };
        Assert.Equal("Inventory count", LabCalendarRules.ClosedReason(Today, 1, 0, dates));
        Assert.Null(LabCalendarRules.ClosedReason(Today, 2, 0, dates));
        Assert.Null(LabCalendarRules.ClosedReason(Today.AddDays(1), 1, 0, dates)); // other days stay open
    }

    [Fact]
    public void ClosedReason_WeeklyDay_AndWhichReasonWins()
    {
        var tuesdays = LabCalendarRules.Mask([DayOfWeek.Tuesday]);
        Assert.Equal("closed every Tuesday", LabCalendarRules.ClosedReason(Today, 1, tuesdays, []));
        Assert.Null(LabCalendarRules.ClosedReason(Today.AddDays(1), 1, tuesdays, []));

        var both = new[] { new ClosedDate(1, Today, "Inventory count"), new ClosedDate(null, Today, "Holiday") };
        Assert.Equal("Holiday (school holiday)", LabCalendarRules.ClosedReason(Today, 1, tuesdays, both));
        Assert.Equal("Inventory count", LabCalendarRules.ClosedReason(Today, 1, tuesdays, [both[0]]));
    }

    // ------------------------------------------------------------------ closed days: adding one

    [Fact]
    public void Validate_TodayAndLater_WithAReason_IsFine()
    {
        Assert.Empty(LabCalendarRules.Validate(Today, "Inventory count", Today, alreadyClosed: false));
        Assert.Empty(LabCalendarRules.Validate(Today.AddDays(30), "Rizal Day", Today, alreadyClosed: false));
    }

    [Fact]
    public void Validate_Rejects_PastFarAheadDuplicateAndMissingReason()
    {
        Assert.Equal("Date", Assert.Single(LabCalendarRules.Validate(null, "x", Today, false)).Field);
        Assert.Equal("Date", Assert.Single(LabCalendarRules.Validate(Today.AddDays(-1), "x", Today, false)).Field);
        Assert.Equal("Date", Assert.Single(LabCalendarRules.Validate(Today.AddDays(LabCalendarRules.MaxDaysAhead + 1), "x", Today, false)).Field);
        Assert.Contains("already closed", Assert.Single(LabCalendarRules.Validate(Today, "x", Today, true)).Message);
        Assert.Equal("Reason", Assert.Single(LabCalendarRules.Validate(Today, "   ", Today, false)).Field);
        Assert.Equal("Reason", Assert.Single(LabCalendarRules.Validate(Today, new string('a', LabCalendarRules.ReasonMaxLength + 1), Today, false)).Field);
    }

    // ------------------------------------------------------------------ temporary password

    [Fact]
    public void TemporaryPassword_MeetsThePasswordRules_AndIsEasyToRead()
    {
        var seen = new HashSet<string>();
        for (var i = 0; i < 200; i++)
        {
            var p = TemporaryPassword.New();
            Assert.Equal(15, p.Length);
            Assert.True(p.Any(char.IsUpper) && p.Any(char.IsLower) && p.Any(char.IsDigit) && p.Any(c => !char.IsLetterOrDigit(c)));
            Assert.False(p.IndexOfAny(['0', 'O', 'o', '1', 'l', 'I']) >= 0);
            seen.Add(p);
        }
        Assert.True(seen.Count > 195); // random, not a pattern
    }

    // ------------------------------------------------------------------ report a problem

    [Fact]
    public void Problem_OnlyWhileTheItemsAreOut()
    {
        Assert.True(ProblemRules.CanReport(BorrowRequestStatus.Borrowed));
        foreach (var s in new[] { BorrowRequestStatus.Pending, BorrowRequestStatus.Approved, BorrowRequestStatus.Returned, BorrowRequestStatus.Cancelled, BorrowRequestStatus.Rejected })
        {
            Assert.False(ProblemRules.CanReport(s));
            Assert.Equal("", Assert.Single(ProblemRules.Validate(s, 0, null, [1], "The probe is loose")).Field);
        }
    }

    [Fact]
    public void Problem_Validate_ItemMessageAndLimit()
    {
        var borrowed = BorrowRequestStatus.Borrowed;
        Assert.Empty(ProblemRules.Validate(borrowed, 0, null, [1, 2], "The probe is loose"));
        Assert.Empty(ProblemRules.Validate(borrowed, 4, 2, [1, 2], "The probe is loose"));
        Assert.Equal("EquipmentId", Assert.Single(ProblemRules.Validate(borrowed, 0, 9, [1, 2], "The probe is loose")).Field);
        Assert.Equal("Message", Assert.Single(ProblemRules.Validate(borrowed, 0, 1, [1, 2], "bad")).Field);
        Assert.Equal("Message", Assert.Single(ProblemRules.Validate(borrowed, 0, 1, [1, 2], new string('a', ProblemRules.MessageMaxLength + 1))).Field);
        Assert.Contains("already has 5 reports", Assert.Single(ProblemRules.Validate(borrowed, ProblemRules.MaxPerRequest, 1, [1], "The probe is loose")).Message);
    }

    // ------------------------------------------------------------------ borrow slip

    [Fact]
    public void Slip_OnceApproved_AndTheCodeOnlyOnTheBorrowersCopy()
    {
        Assert.False(BorrowSlipRules.CanPrint(BorrowRequestStatus.Pending));
        Assert.False(BorrowSlipRules.CanPrint(BorrowRequestStatus.Rejected));
        Assert.False(BorrowSlipRules.CanPrint(BorrowRequestStatus.Cancelled));
        Assert.True(BorrowSlipRules.CanPrint(BorrowRequestStatus.Approved));
        Assert.True(BorrowSlipRules.CanPrint(BorrowRequestStatus.Borrowed));
        Assert.True(BorrowSlipRules.CanPrint(BorrowRequestStatus.Returned));

        Assert.True(BorrowSlipRules.ShowCode(forBorrower: true, "K7P2QX", canPickUp: true));
        Assert.False(BorrowSlipRules.ShowCode(forBorrower: false, "K7P2QX", canPickUp: true)); // the lab's copy
        Assert.False(BorrowSlipRules.ShowCode(forBorrower: true, "K7P2QX", canPickUp: false)); // picked up or expired
        Assert.False(BorrowSlipRules.ShowCode(forBorrower: true, null, canPickUp: true));      // approved before codes existed
        Assert.Equal("LabTrack-BR-00012", BorrowSlipRules.Title("BR-00012"));
    }

    // ------------------------------------------------------------------ email

    [Theory]
    [InlineData("ana.ramos@gmail.com", true)]
    [InlineData("ucmaincampus@uc.edu", true)]
    [InlineData("ana.ramos@labtrack.local", false)] // demo accounts
    [InlineData("someone@example.com", false)]
    [InlineData("x@school.test", false)]
    [InlineData("not an email", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void CanDeliver_SkipsTestAddresses(string? address, bool expected)
    {
        Assert.Equal(expected, EmailRules.CanDeliver(address));
    }

    [Fact]
    public void ConfigProblem_NeedsTheGmailAccountOnlyWhenOn()
    {
        Assert.Null(EmailRules.ConfigProblem(new EmailOptions { Enabled = false }));
        Assert.Contains("UserName or Email:Password", EmailRules.ConfigProblem(new EmailOptions { Enabled = true, UserName = "lab@gmail.com" }));
        Assert.Null(EmailRules.ConfigProblem(new EmailOptions { Enabled = true, UserName = "lab@gmail.com", Password = "abcd efgh ijkl mnop" }));
        Assert.Contains("FromAddress", EmailRules.ConfigProblem(new EmailOptions { Enabled = true, UserName = "lab", Password = "x" }));
        Assert.Equal("lab@gmail.com", EmailRules.From(new EmailOptions { UserName = " lab@gmail.com " }));
        Assert.Equal("noreply@uc.edu", EmailRules.From(new EmailOptions { UserName = "lab@gmail.com", FromAddress = "noreply@uc.edu" }));
    }

    [Theory]
    [InlineData("http://localhost:5236", "/Student/Requests/12", "http://localhost:5236/Student/Requests/12")]
    [InlineData("https://labtrack.uc.edu/", "/Settings", "https://labtrack.uc.edu/Settings")]
    [InlineData("https://uc.edu/labtrack/", "/Settings", "https://uc.edu/labtrack/Settings")]
    [InlineData("", "/Settings", null)]
    [InlineData("http://localhost:5236", "//evil.example", null)]
    [InlineData("http://localhost:5236", "https://evil.example", null)]
    [InlineData("javascript:alert(1)", "/Settings", null)]
    public void Link_OnlyToPagesOfThisSite(string siteUrl, string path, string? expected)
    {
        Assert.Equal(expected, EmailRules.Link(siteUrl, path));
    }

    [Fact]
    public void Explain_GmailPasswordProblem()
    {
        var error = new System.Net.Mail.SmtpException("The SMTP server requires a secure connection or the client was not authenticated. The server response was: 5.7.0 Authentication Required.");
        Assert.Contains("App Password", EmailRules.Explain(error));
        Assert.Contains("did not answer in time", EmailRules.Explain(new TimeoutException("timed out")));
    }

    [Fact]
    public void Template_HasSubjectGreetingCodeAndLink_AndEncodesHtml()
    {
        var (subject, html, text) = EmailTemplate.Build(new EmailContent(
            "Ana", "Request approved", "BR-00012: pick up <Multimeter> ×2 today.", "http://localhost:5236/Student/Requests/12",
            "Open in LabTrack", "UC Main Campus", "K7P-2QX", "Pick-up code", "BR-00012"));

        Assert.Equal("Request approved · BR-00012 | LabTrack", subject);
        Assert.Contains("Hi Ana,", text);
        Assert.Contains("Pick-up code: K7P-2QX", text);
        Assert.Contains("http://localhost:5236/Student/Requests/12", text);
        Assert.Contains("&lt;Multimeter&gt;", html);
        Assert.DoesNotContain("<Multimeter>", html);
        Assert.Contains("K7P-2QX", html);
        Assert.Contains("UC Main Campus", html);
    }

    [Fact]
    public void Template_SubjectIsOneLine_AndFirstNames()
    {
        var (subject, _, _) = EmailTemplate.Build(new EmailContent("Physics Society", "Line one\r\nBcc: someone@x.com", "m", null, "Open", "UC"));
        Assert.False(subject.Contains('\n') || subject.Contains('\r'));
        Assert.Equal("Ana", EmailTemplate.FirstName("Ana Marie Ramos"));
        Assert.Equal("ana.ramos", EmailTemplate.FirstName("ana.ramos@gmail.com"));
    }
}
