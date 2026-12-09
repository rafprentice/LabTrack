using System.ComponentModel.DataAnnotations;

namespace LabTrack.ViewModels.Accounts;

public enum SettingsRole
{
    Admin,
    Organization,
    Student
}

/// <summary>
/// Settings > Account details. The Admin's email can't be changed here (it comes from configuration).
/// Students can't change their name here (the Admin can); they keep their course, year level, address and contact number up to date.
/// </summary>
public class AccountDetailsForm
{
    [Required(ErrorMessage = "Enter a name.")]
    [StringLength(150, ErrorMessage = "Use at most 150 characters.")]
    [Display(Name = "Name")]
    public string Name { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256)]
    [Display(Name = "Email")]
    public string? Email { get; set; }

    [StringLength(20)]
    [Display(Name = "Contact number")]
    public string? PhoneNumber { get; set; }

    // ---- students only ----
    [StringLength(100)]
    [Display(Name = "Course / program")]
    public string? Course { get; set; }

    [Display(Name = "Year level")]
    public int? YearLevel { get; set; }

    [StringLength(200)]
    [Display(Name = "Address")]
    public string? Address { get; set; }

    /// <summary>Only needed to change the email (it is used to log in).</summary>
    [DataType(DataType.Password)]
    [Display(Name = "Current password")]
    public string? CurrentPassword { get; set; }
}

/// <summary>Settings > Change password.</summary>
public class ChangePasswordForm
{
    [Required(ErrorMessage = "Enter your current password.")]
    [DataType(DataType.Password)]
    [Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a new password.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Use at least 8 characters.")]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Type the new password again.")]
    [DataType(DataType.Password)]
    [Compare(nameof(NewPassword), ErrorMessage = "The passwords don't match.")]
    [Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

/// <summary>/Settings/FirstLogin: a temporary password must be replaced (and the privacy notice agreed to).</summary>
public class FirstLoginForm : ChangePasswordForm
{
    public bool AgreeToPrivacy { get; set; }
}

public class SettingsViewModel
{
    public SettingsRole Role { get; set; }
    public bool IsAdmin => Role == SettingsRole.Admin;
    public bool IsStudent => Role == SettingsRole.Student;
    public string RoleLabel { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? CharterCode { get; set; }
    public DateTime? RegisteredAtLocal { get; set; }

    /// <summary>Students: set by the Admin, shown read-only.</summary>
    public string? StudentId { get; set; }
    public DateOnly? BirthDate { get; set; }
    public int? Age { get; set; }

    /// <summary>Organization: the laboratories the Admin assigned to it.</summary>
    public IReadOnlyList<string> Laboratories { get; set; } = [];

    /// <summary>Admin: the borrowing rules from appsettings.json ("Borrowing"), shown read-only.</summary>
    public string ReturnTimeLabel { get; set; } = string.Empty;
    public string ReminderTimeLabel { get; set; } = string.Empty;

    /// <summary>Admin: who else has the Admin role (they get each other's alerts).</summary>
    public int OtherAdmins { get; set; }

    public AccountDetailsForm Details { get; set; } = new();
    public ChangePasswordForm Password { get; set; } = new();
}
