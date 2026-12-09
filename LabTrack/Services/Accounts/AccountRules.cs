using System.Text.RegularExpressions;
using LabTrack.Models;
using LabTrack.Validation;
using LabTrack.ViewModels.Accounts;

namespace LabTrack.Services.Accounts;

/// <summary>One validation problem: the form field it belongs to ("" = whole form) and the message.</summary>
public sealed record FieldError(string Field, string Message);

/// <summary>Account rules: what each account type must fill in, ages, year levels, approval. No database code.</summary>
public static class AccountRules
{
    /// <summary>Register and first log-in: the person must agree to the privacy notice.</summary>
    public const string PrivacyConsentRequired = "Please read the privacy notice and agree to it.";

    public const int MinAge = 15;
    public const int MaxAge = 100;
    public const int MinYearLevel = 1;
    public const int MaxYearLevel = 5;

    public const string CharterCodeExample = "ORG-41";
    private static readonly Regex CharterCodePattern = new(@"^[A-Z0-9][A-Z0-9-]{1,19}$", RegexOptions.Compiled);

    // ---------------------------------------------------------------- display helpers

    /// <summary>Age in whole years on <paramref name="today"/>.</summary>
    public static int Age(DateOnly birthDate, DateOnly today)
    {
        var age = today.Year - birthDate.Year;
        if (today < birthDate.AddYears(age)) age--; // birthday not reached yet this year
        return age;
    }

    /// <summary>1 -> "1st Year", 2 -> "2nd Year", 3 -> "3rd Year", 4 -> "4th Year", 5 -> "5th Year".</summary>
    public static string? YearLevelLabel(int? year) => year switch
    {
        1 => "1st Year",
        2 => "2nd Year",
        3 => "3rd Year",
        4 => "4th Year",
        5 => "5th Year",
        _ => null
    };

    /// <summary>"  juan   dela  cruz " style input -> "juan dela cruz" (single spaces, trimmed).</summary>
    public static string? Tidy(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return Regex.Replace(value.Trim(), @"\s+", " ");
    }

    public static string StudentDisplayName(string? first, string? last) =>
        string.Join(" ", new[] { Tidy(first), Tidy(last) }.Where(s => s is not null));

    /// <summary>" org-41 " -> "ORG-41".</summary>
    public static string? NormalizeCharterCode(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();

    public static bool IsValidCharterCode(string? value) =>
        NormalizeCharterCode(value) is string code && CharterCodePattern.IsMatch(code);

    // ---------------------------------------------------------------- validation

    /// <summary>Checks the profile for its account type. Field names match ProfileInput's properties.</summary>
    public static IReadOnlyList<FieldError> ValidateProfile(ProfileInput p, DateOnly today)
    {
        var errors = new List<FieldError>();
        void Required(string field, string? value, string message, int max)
        {
            var v = Tidy(value);
            if (v is null) errors.Add(new(field, message));
            else if (v.Length > max) errors.Add(new(field, $"Use {max} characters or fewer."));
        }

        if (!Enum.IsDefined(p.Kind))
        {
            errors.Add(new(nameof(p.Kind), "Choose Student or Organization."));
            return errors;
        }

        if (p.Kind == AccountKind.Student)
        {
            Required(nameof(p.FirstName), p.FirstName, "Enter your first name.", 60);
            Required(nameof(p.LastName), p.LastName, "Enter your last name.", 60);

            if (string.IsNullOrWhiteSpace(p.StudentId))
                errors.Add(new(nameof(p.StudentId), "Enter your Student ID."));
            else if (!StudentIdFormat.IsValid(p.StudentId.Trim()))
                errors.Add(new(nameof(p.StudentId), StudentIdFormat.ErrorMessage));

            Required(nameof(p.Course), p.Course, "Enter your course or program.", 100);

            if (p.YearLevel is not int year)
                errors.Add(new(nameof(p.YearLevel), "Choose your year level."));
            else if (year is < MinYearLevel or > MaxYearLevel)
                errors.Add(new(nameof(p.YearLevel), "Choose 1st to 5th year."));

            if (p.BirthDate is not DateOnly birth)
                errors.Add(new(nameof(p.BirthDate), "Enter your birthday."));
            else if (birth > today)
                errors.Add(new(nameof(p.BirthDate), "The birthday can't be in the future."));
            else if (Age(birth, today) is var age && (age < MinAge || age > MaxAge))
                errors.Add(new(nameof(p.BirthDate), $"Age must be {MinAge} to {MaxAge} (this birthday gives {age})."));

            Required(nameof(p.Address), p.Address, "Enter your address.", 200);

            if (string.IsNullOrWhiteSpace(p.PhoneNumber))
                errors.Add(new(nameof(p.PhoneNumber), "Enter your contact number."));
            else if (!PhoneNumberFormat.IsValid(p.PhoneNumber))
                errors.Add(new(nameof(p.PhoneNumber), PhoneNumberFormat.ErrorMessage));
        }
        else
        {
            Required(nameof(p.OrganizationName), p.OrganizationName, "Enter the organization's name.", 150);

            if (string.IsNullOrWhiteSpace(p.CharterCode))
                errors.Add(new(nameof(p.CharterCode), "Enter the charter code."));
            else if (!IsValidCharterCode(p.CharterCode))
                errors.Add(new(nameof(p.CharterCode), $"Use letters, numbers and dashes, e.g. {CharterCodeExample}."));

            if (!string.IsNullOrWhiteSpace(p.PhoneNumber) && !PhoneNumberFormat.IsValid(p.PhoneNumber))
                errors.Add(new(nameof(p.PhoneNumber), PhoneNumberFormat.ErrorMessage));
        }

        return errors;
    }

    /// <summary>Copies a validated profile onto the account, cleaned up. Clears the other account type's fields.</summary>
    public static void ApplyProfile(ProfileInput p, ApplicationUser user)
    {
        if (p.Kind == AccountKind.Student)
        {
            user.FirstName = Tidy(p.FirstName);
            user.LastName = Tidy(p.LastName);
            user.DisplayName = StudentDisplayName(p.FirstName, p.LastName);
            user.StudentId = p.StudentId?.Trim();
            user.Course = Tidy(p.Course);
            user.YearLevel = p.YearLevel;
            user.BirthDate = p.BirthDate;
            user.Address = Tidy(p.Address);
            user.PhoneNumber = PhoneNumberFormat.Normalize(p.PhoneNumber);
            user.CharterCode = null;
        }
        else
        {
            user.DisplayName = Tidy(p.OrganizationName) ?? string.Empty;
            user.CharterCode = NormalizeCharterCode(p.CharterCode);
            user.PhoneNumber = PhoneNumberFormat.Normalize(p.PhoneNumber);
            user.FirstName = user.LastName = user.StudentId = user.Course = user.Address = null;
            user.YearLevel = null;
            user.BirthDate = null;
        }
    }

    /// <summary>The account's saved details as a form (for the Admin's Edit page).</summary>
    public static ProfileInput ToProfile(ApplicationUser user, AccountKind kind) => new()
    {
        Kind = kind,
        FirstName = user.FirstName,
        LastName = user.LastName,
        StudentId = user.StudentId,
        Course = user.Course,
        YearLevel = user.YearLevel,
        BirthDate = user.BirthDate,
        Address = user.Address,
        PhoneNumber = PhoneNumberFormat.Display(user.PhoneNumber),
        OrganizationName = kind == AccountKind.Organization ? user.DisplayName : null,
        CharterCode = user.CharterCode
    };

    // ---------------------------------------------------------------- approval and sign-in

    /// <summary>Students can log in right away; organizations wait for the Admin.</summary>
    public static AccountState StateAfterSignUp(AccountKind kind) =>
        kind == AccountKind.Organization ? AccountState.Pending : AccountState.Active;

    public static bool CanApprove(AccountState s) => s is AccountState.Pending or AccountState.Rejected;
    public static bool CanReject(AccountState s) => s == AccountState.Pending;
    public static bool CanDeactivate(AccountState s) => s == AccountState.Active;
    public static bool CanReactivate(AccountState s) => s == AccountState.Deactivated;

    /// <summary>What the Login page says to an account that can't log in (null = it can).</summary>
    public static string? SignInBlockedMessage(AccountState state, string? note) => state switch
    {
        AccountState.Pending => "Your organization account is waiting for the Admin's approval. You can log in once it is approved.",
        AccountState.Rejected => "Your registration was not approved." + (string.IsNullOrWhiteSpace(note) ? "" : $" Reason: {note.Trim()}"),
        AccountState.Deactivated => "This account has been deactivated. Please contact the LabTrack Admin." + (string.IsNullOrWhiteSpace(note) ? "" : $" Reason: {note.Trim()}"),
        _ => null
    };
}
