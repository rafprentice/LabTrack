using LabTrack.Models;
using LabTrack.Services.Accounts;
using LabTrack.Services.Notifications;
using LabTrack.ViewModels.Accounts;

namespace LabTrack.Tests;

/// <summary>The bell: alert text, where a notification leads, and the Settings checks.</summary>
public class NotificationRulesTests
{
    // ---------- alert text ----------

    [Fact]
    public void Changes_ListsOnlyWhatChanged()
    {
        var text = AlertText.Changes(
            ("name", "Multimeter", "Multimeter"),
            ("quantity", "3", "5"),
            ("condition", "Good", "Needs Repair"));
        Assert.Equal("quantity 3 → 5, condition Good → Needs Repair", text);
    }

    [Fact]
    public void Changes_EmptyValuesShowAsNone_AndNothingChangedIsEmpty()
    {
        Assert.Equal("location (none) → Room 204", AlertText.Changes(("location", null, "Room 204")));
        Assert.Equal("managed by Physics Society → (none)", AlertText.Changes(("managed by", "Physics Society", null)));
        Assert.Equal("", AlertText.Changes(("name", "A", "A"), ("location", null, "")));
    }

    [Fact]
    public void Changes_CaseMatters()
    {
        Assert.Equal("name robotics club → Robotics Club", AlertText.Changes(("name", "robotics club", "Robotics Club")));
    }

    [Theory]
    [InlineData(1, "1 unit")]
    [InlineData(0, "0 units")]
    [InlineData(12, "12 units")]
    public void Units(int n, string expected)
    {
        Assert.Equal(expected, AlertText.Units(n));
    }

    [Fact]
    public void Fit_CutsLongTextToTheColumnLength()
    {
        Assert.Equal("short", AlertText.Fit("short", 120));
        var cut = AlertText.Fit(new string('a', 600), 500);
        Assert.Equal(500, cut.Length);
        Assert.True(cut.EndsWith('…'));
    }

    // ---------- links ----------

    [Theory]
    [InlineData("/Users/Details/abc", null, "/Users/Details/abc")]
    [InlineData("/Equipment?laboratoryId=4", 12, "/Equipment?laboratoryId=4")] // the saved link wins
    [InlineData(null, 12, "/BorrowRequests/Details/12")]                    // older notifications: the request
    [InlineData(null, null, null)]
    [InlineData("https://evil.example", null, null)]                        // never another site
    [InlineData("//evil.example", 7, "/BorrowRequests/Details/7")]
    [InlineData("/\\evil.example", null, null)]
    [InlineData("Users/Details/abc", null, null)]                           // must start with "/"
    public void Resolve_OnlyPagesOfThisApp(string? link, int? requestId, string? expected)
    {
        Assert.Equal(expected, NotificationLinks.Resolve(link, requestId));
    }

    [Fact]
    public void Resolve_ForAStudent_OpensTheRequestInTheStudentPortal()
    {
        Assert.Equal("/Student/Requests/12", NotificationLinks.Resolve(null, 12, forStudent: true));
        Assert.Equal("/BorrowRequests/Details/12", NotificationLinks.Resolve(null, 12, forStudent: false));
        Assert.Equal("/Users/Details/abc", NotificationLinks.Resolve("/Users/Details/abc", 12, forStudent: true)); // a saved link still wins
    }

    [Fact]
    public void EveryKindOfNotification_HasItsOwnIcon()
    {
        foreach (var type in Enum.GetValues<NotificationType>())
        {
            var (icon, tone) = NotificationLinks.Look(type);
            Assert.False(icon == "bell" && tone == "slate"); // the fallback is never used by a real type
        }
    }

    // ---------- Settings > Account details ----------

    private static List<FieldError> Check(string? name = "Physics Society", string? email = "physics@labtrack.local", string? phone = null,
                                          bool isAdmin = false, bool emailChanged = false, string? password = null) =>
        SettingsRules.ValidateDetails(isAdmin ? SettingsRole.Admin : SettingsRole.Organization, name, email, phone, emailChanged, password).ToList();

    private static List<FieldError> CheckStudent(string? course = "BS Information Technology", int? year = 3, string? address = "12 Rizal St., Manila",
                                                 string? phone = "0917 123 4567", string? email = "ralph@labtrack.local") =>
        SettingsRules.ValidateDetails(SettingsRole.Student, name: null, email, phone, emailChanged: false, currentPassword: null, course, year, address).ToList();

    [Fact]
    public void Details_Valid()
    {
        Assert.Empty(Check());
        Assert.Empty(Check(phone: "0917 123 4567"));
        Assert.Empty(Check(phone: "+63 917 123 4567"));
        Assert.Empty(Check(email: "new@labtrack.local", emailChanged: true, password: "Demo@12345"));
    }

    [Fact]
    public void Details_NameIsRequired_AndAtMost150()
    {
        Assert.Equal("Name", Assert.Single(Check(name: " ")).Field);
        Assert.Equal("Name", Assert.Single(Check(name: new string('a', 151))).Field);
    }

    [Fact]
    public void Details_OrganizationNeedsAValidEmail()
    {
        Assert.Equal("Email", Assert.Single(Check(email: "")).Field);
        Assert.Equal("Email", Assert.Single(Check(email: "not-an-email")).Field);
    }

    [Fact]
    public void Details_ChangingTheEmail_NeedsTheCurrentPassword()
    {
        Assert.Equal("CurrentPassword", Assert.Single(Check(email: "new@labtrack.local", emailChanged: true)).Field);
    }

    [Fact]
    public void Details_AdminEmailIsNotChecked_ItCannotBeChanged()
    {
        Assert.Empty(Check(name: "Lab Admin", email: null, isAdmin: true));
    }

    [Fact]
    public void Details_ContactNumberIsOptional_ButMustBeAMobileNumber()
    {
        Assert.Empty(Check(phone: ""));
        Assert.Equal("PhoneNumber", Assert.Single(Check(phone: "12345")).Field);
    }

    [Fact]
    public void Details_Student_NameIsNotEdited_ButCourseYearAddressAndPhoneAreRequired()
    {
        Assert.Empty(CheckStudent());
        Assert.Equal("Course", Assert.Single(CheckStudent(course: " ")).Field);
        Assert.Equal("YearLevel", Assert.Single(CheckStudent(year: null)).Field);
        Assert.Equal("YearLevel", Assert.Single(CheckStudent(year: 6)).Field);
        Assert.Equal("Address", Assert.Single(CheckStudent(address: "")).Field);
        Assert.Equal("PhoneNumber", Assert.Single(CheckStudent(phone: "")).Field);
        Assert.Equal("PhoneNumber", Assert.Single(CheckStudent(phone: "12345")).Field);
    }
}
