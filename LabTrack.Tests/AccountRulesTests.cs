using LabTrack.Models;
using LabTrack.Services.Accounts;
using LabTrack.Validation;
using LabTrack.ViewModels.Accounts;
using LabTrack.ViewModels.Users;

namespace LabTrack.Tests;

/// <summary>Accounts: sign-up details, age, contact numbers, approval and log-in rules.</summary>
public class AccountRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);

    private static ProfileInput ValidStudent() => new()
    {
        Kind = AccountKind.Student,
        FirstName = "Juan",
        LastName = "Dela Cruz",
        StudentId = "26857575",
        Course = "BS Information Technology",
        YearLevel = 1,
        BirthDate = new DateOnly(2008, 3, 14),
        Address = "123 Rizal St., Quezon City",
        PhoneNumber = "0917 123 4567"
    };

    private static ProfileInput ValidOrganization() => new()
    {
        Kind = AccountKind.Organization,
        OrganizationName = "Physics Society",
        CharterCode = "ORG-11"
    };

    [Theory]
    [InlineData("2008-03-14", "2026-12-08", 18)]
    [InlineData("2008-12-08", "2026-12-08", 18)] // birthday today
    [InlineData("2008-12-09", "2026-12-08", 17)] // birthday tomorrow
    [InlineData("2008-02-29", "2026-02-28", 18)] // leap-day birthday in a normal year
    [InlineData("2008-02-29", "2026-02-27", 17)]
    public void Age_CountsWholeYears(string birth, string today, int expected)
    {
        Assert.Equal(expected, AccountRules.Age(DateOnly.Parse(birth), DateOnly.Parse(today)));
    }

    [Theory]
    [InlineData(1, "1st Year")]
    [InlineData(2, "2nd Year")]
    [InlineData(3, "3rd Year")]
    [InlineData(4, "4th Year")]
    [InlineData(5, "5th Year")]
    public void YearLevel_HasReadableLabels(int year, string expected)
    {
        Assert.Equal(expected, AccountRules.YearLevelLabel(year));
    }

    [Fact]
    public void YearLevel_OutsideOneToFiveHasNoLabel()
    {
        Assert.Null(AccountRules.YearLevelLabel(0));
        Assert.Null(AccountRules.YearLevelLabel(6));
        Assert.Null(AccountRules.YearLevelLabel(null));
    }

    [Theory]
    [InlineData("09171234567", "09171234567")]
    [InlineData("0917 123 4567", "09171234567")]
    [InlineData("0917-123-4567", "09171234567")]
    [InlineData("+63 917 123 4567", "09171234567")]
    [InlineData("639171234567", "09171234567")]
    [InlineData("9171234567", "09171234567")]
    public void PhoneNumber_IsStoredAsElevenDigits(string typed, string stored)
    {
        Assert.True(PhoneNumberFormat.IsValid(typed));
        Assert.Equal(stored, PhoneNumberFormat.Normalize(typed));
        Assert.Equal("0917 123 4567", PhoneNumberFormat.Display(typed));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("08171234567")]   // not a mobile number
    [InlineData("091712345678")]  // one digit too many
    [InlineData("(02) 8123 4567")]
    public void PhoneNumber_RejectsOtherNumbers(string typed)
    {
        Assert.False(PhoneNumberFormat.IsValid(typed));
    }

    [Fact]
    public void CharterCode_IsUpperCasedAndChecked()
    {
        Assert.Equal("ORG-41", AccountRules.NormalizeCharterCode("  org-41 "));
        Assert.True(AccountRules.IsValidCharterCode("org-41"));
        Assert.False(AccountRules.IsValidCharterCode("-ORG"));
        Assert.False(AccountRules.IsValidCharterCode("ORG 41"));
        Assert.False(AccountRules.IsValidCharterCode("O"));
    }

    [Fact]
    public void Student_WithAllDetails_IsValid()
    {
        Assert.Empty(AccountRules.ValidateProfile(ValidStudent(), Today));
    }

    [Fact]
    public void Student_MustFillEveryDetail()
    {
        var errors = AccountRules.ValidateProfile(new ProfileInput { Kind = AccountKind.Student }, Today);

        Assert.Equal(new[] { "FirstName", "LastName", "StudentId", "Course", "YearLevel", "BirthDate", "Address", "PhoneNumber" },
                     errors.Select(e => e.Field).ToArray());
    }

    [Fact]
    public void Student_ChecksIdYearBirthdayAndPhone()
    {
        var p = ValidStudent();
        p.StudentId = "2685757";
        p.YearLevel = 6;
        p.BirthDate = Today.AddDays(1);
        p.PhoneNumber = "12345";

        var fields = AccountRules.ValidateProfile(p, Today).Select(e => e.Field).ToArray();
        Assert.Equal(new[] { "StudentId", "YearLevel", "BirthDate", "PhoneNumber" }, fields);
    }

    [Fact]
    public void Student_MustBeAtLeastFifteen()
    {
        var p = ValidStudent();
        p.BirthDate = new DateOnly(2012, 1, 1); // 14 on Dec 8, 2026

        var error = Assert.Single(AccountRules.ValidateProfile(p, Today), e => e.Field == "BirthDate");
        Assert.Contains("15", error.Message);
    }

    [Fact]
    public void Organization_NeedsNameAndCharterCode_PhoneIsOptional()
    {
        Assert.Empty(AccountRules.ValidateProfile(ValidOrganization(), Today));

        var missing = AccountRules.ValidateProfile(new ProfileInput { Kind = AccountKind.Organization }, Today);
        Assert.Equal(new[] { "OrganizationName", "CharterCode" }, missing.Select(e => e.Field).ToArray());

        var badPhone = ValidOrganization();
        badPhone.PhoneNumber = "12345";
        Assert.Single(AccountRules.ValidateProfile(badPhone, Today), e => e.Field == "PhoneNumber");
    }

    [Fact]
    public void AccountType_MustBeStudentOrOrganization()
    {
        var p = ValidStudent();
        p.Kind = (AccountKind)2; // e.g. a hand-made POST with Kind=2

        var error = Assert.Single(AccountRules.ValidateProfile(p, Today), e => true);
        Assert.Equal("Kind", error.Field);
    }

    [Fact]
    public void ApplyProfile_CleansUpAStudent()
    {
        var p = ValidStudent();
        p.FirstName = "  juan  ";
        p.LastName = " Dela   Cruz ";
        p.PhoneNumber = "+63 917 123 4567";
        var user = new ApplicationUser { CharterCode = "OLD" };

        AccountRules.ApplyProfile(p, user);

        Assert.Equal("juan Dela Cruz", user.DisplayName);
        Assert.Equal("Dela Cruz", user.LastName);
        Assert.Equal("09171234567", user.PhoneNumber);
        Assert.Null(user.CharterCode);
    }

    [Fact]
    public void ApplyProfile_OrganizationClearsStudentFields()
    {
        var user = new ApplicationUser { StudentId = "26857575", Course = "BS IT", YearLevel = 2 };

        AccountRules.ApplyProfile(new ProfileInput { Kind = AccountKind.Organization, OrganizationName = " Robotics  Club ", CharterCode = "org-23" }, user);

        Assert.Equal("Robotics Club", user.DisplayName);
        Assert.Equal("ORG-23", user.CharterCode);
        Assert.Null(user.StudentId);
        Assert.Null(user.Course);
        Assert.Null(user.YearLevel);
    }

    [Fact]
    public void SignUp_StudentsAreActive_OrganizationsWait()
    {
        Assert.Equal(AccountState.Active, AccountRules.StateAfterSignUp(AccountKind.Student));
        Assert.Equal(AccountState.Pending, AccountRules.StateAfterSignUp(AccountKind.Organization));
    }

    [Fact]
    public void ExistingAccounts_StayActiveAfterTheUpdate()
    {
        // The new Status column is a number; existing rows get 0, which must mean Active.
        Assert.Equal(0, (int)AccountState.Active);
        Assert.Equal(AccountState.Active, new ApplicationUser().Status);
    }

    [Theory]
    [InlineData(AccountState.Pending, true, true, false, false)]
    [InlineData(AccountState.Rejected, true, false, false, false)]
    [InlineData(AccountState.Active, false, false, true, false)]
    [InlineData(AccountState.Deactivated, false, false, false, true)]
    public void StatusChanges_OnlyFromTheRightState(AccountState s, bool approve, bool reject, bool deactivate, bool reactivate)
    {
        Assert.Equal(approve, AccountRules.CanApprove(s));
        Assert.Equal(reject, AccountRules.CanReject(s));
        Assert.Equal(deactivate, AccountRules.CanDeactivate(s));
        Assert.Equal(reactivate, AccountRules.CanReactivate(s));
    }

    [Fact]
    public void LogIn_ExplainsWhyAnAccountIsBlocked()
    {
        Assert.Null(AccountRules.SignInBlockedMessage(AccountState.Active, null));
        Assert.Contains("waiting for the Admin's approval", AccountRules.SignInBlockedMessage(AccountState.Pending, null));
        Assert.Contains("Reason: Not a campus organization", AccountRules.SignInBlockedMessage(AccountState.Rejected, "Not a campus organization"));
        Assert.Contains("deactivated", AccountRules.SignInBlockedMessage(AccountState.Deactivated, null));
    }

    [Fact]
    public void UsersQuery_ChangingTabKeepsFiltersAndStartsAtPageOne()
    {
        var q = new UsersQuery { Role = UserRoleTab.Students, Status = AccountState.Pending, Search = " santos ", Sort = UserSort.Name, Page = 3 };

        var same = q.ToRouteValues();
        Assert.Equal("Students", same["role"]);
        Assert.Equal("3", same["page"]);

        var orgs = q.ToRouteValues(role: UserRoleTab.Organizations);
        Assert.Equal("Organizations", orgs["role"]);
        Assert.Equal("Pending", orgs["status"]);
        Assert.Equal("santos", orgs["search"]);
        Assert.Equal("Name", orgs["sort"]);
        Assert.False(orgs.ContainsKey("page"));
    }

    [Fact]
    public void UserRow_SubtitleDependsOnTheRole()
    {
        Assert.Equal("BS Physics · 1st Year", new UserRow { Role = UserRole.Student, Course = "BS Physics", YearLevel = 1 }.Subtitle);
        Assert.Equal("Student", new UserRow { Role = UserRole.Student }.Subtitle);
        Assert.Equal("Manages 2 laboratories", new UserRow { Role = UserRole.Organization, LabCount = 2 }.Subtitle);
        Assert.Equal("No laboratory yet", new UserRow { Role = UserRole.Organization }.Subtitle);
    }
}
