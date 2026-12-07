using System.ComponentModel.DataAnnotations;

namespace LabTrack.ViewModels.Accounts;

/// <summary>Settings > Account details. The Admin's email can't be changed here (it comes from configuration).</summary>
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

public class SettingsViewModel
{
    public bool IsAdmin { get; set; }
    public string RoleLabel { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? CharterCode { get; set; }
    public DateTime? RegisteredAtLocal { get; set; }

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
