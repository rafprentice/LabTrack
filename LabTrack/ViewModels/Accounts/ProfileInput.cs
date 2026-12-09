using System.ComponentModel.DataAnnotations;

namespace LabTrack.ViewModels.Accounts;

public enum AccountKind
{
    Student,
    Organization
}

/// <summary>
/// Profile details shared by the Register page and the Admin's Edit page.
/// Which fields are required depends on <see cref="Kind"/>; see AccountRules.ValidateProfile.
/// (No [Required] here on the role-specific fields, so the browser doesn't block the hidden ones.)
/// </summary>
public class ProfileInput
{
    public AccountKind Kind { get; set; } = AccountKind.Student;

    // ----- Students -----
    [Display(Name = "First name")]
    public string? FirstName { get; set; }

    [Display(Name = "Last name")]
    public string? LastName { get; set; }

    [Display(Name = "Student ID")]
    public string? StudentId { get; set; }

    [Display(Name = "Course / program")]
    public string? Course { get; set; }

    [Display(Name = "Year level")]
    public int? YearLevel { get; set; }

    [Display(Name = "Birthday")]
    [DataType(DataType.Date)]
    public DateOnly? BirthDate { get; set; }

    [Display(Name = "Address")]
    public string? Address { get; set; }

    // ----- Both (required for students, optional for organizations) -----
    [Display(Name = "Contact number")]
    public string? PhoneNumber { get; set; }

    // ----- Organizations -----
    [Display(Name = "Organization name")]
    public string? OrganizationName { get; set; }

    [Display(Name = "Charter code")]
    public string? CharterCode { get; set; }
}

/// <summary>Everything the Register page asks for.</summary>
public class RegisterInput : ProfileInput
{
    [Required(ErrorMessage = "Enter your email address.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256)]
    [Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a password.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Use at least 8 characters.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Type the password again.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "The passwords don't match.")]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    /// <summary>"I agree to return borrowed items by 9:00 PM on the borrow date."</summary>
    public bool AgreeToRules { get; set; }

    /// <summary>"I have read the privacy notice and agree ..." (Data Privacy Act of 2012).</summary>
    public bool AgreeToPrivacy { get; set; }
}
