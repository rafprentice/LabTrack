using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace LabTrack.Models;

/// <summary>
/// LabTrack user account (Admin, Organization or Student).
/// Extends the built-in Identity user (email, password, phone number) with LabTrack details.
/// </summary>
public class ApplicationUser : IdentityUser
{
    /// <summary>
    /// Name shown in the app: a student's "First Last", or the organization's name
    /// (e.g. "Junior IT Society"). Falls back to the email when empty.
    /// </summary>
    [MaxLength(150)]
    public string DisplayName { get; set; } = string.Empty;

    // ----- Students -----
    [MaxLength(60)]
    public string? FirstName { get; set; }

    [MaxLength(60)]
    public string? LastName { get; set; }

    /// <summary>8 digits, 2-digit year + 6 digits (e.g. 26857575). See Validation/StudentIdFormat.</summary>
    [MaxLength(8)]
    public string? StudentId { get; set; }

    /// <summary>Course or program, e.g. "BS Computer Engineering".</summary>
    [MaxLength(100)]
    public string? Course { get; set; }

    /// <summary>1 to 5 (1st Year to 5th Year).</summary>
    public int? YearLevel { get; set; }

    /// <summary>The age shown in the app is worked out from this, so it stays correct every year.</summary>
    public DateOnly? BirthDate { get; set; }

    [MaxLength(200)]
    public string? Address { get; set; }

    // The contact number uses Identity's own PhoneNumber column (stored as 09171234567).

    // ----- Organizations -----
    /// <summary>Charter code, e.g. "ORG-41".</summary>
    [MaxLength(20)]
    public string? CharterCode { get; set; }

    /// <summary>Laboratories this organization manages (empty for admins and students).</summary>
    public ICollection<Laboratory> Laboratories { get; set; } = new List<Laboratory>();

    // ----- Account -----
    /// <summary>Active, Pending (organization waiting for approval), Rejected or Deactivated.</summary>
    public AccountState Status { get; set; } = AccountState.Active;

    /// <summary>Reason given when the Admin rejects or deactivates the account.</summary>
    [MaxLength(300)]
    public string? StatusNote { get; set; }

    /// <summary>When the Admin last approved, rejected, deactivated or reactivated the account (UTC).</summary>
    public DateTime? StatusChangedAt { get; set; }

    /// <summary>When the account signed up (UTC). Empty for accounts made before this was recorded.</summary>
    public DateTime? RegisteredAt { get; set; }

    /// <summary>When the person agreed to the privacy notice (Data Privacy Act of 2012). Null for accounts made before the notice.</summary>
    public DateTime? PrivacyConsentAt { get; set; }

    /// <summary>Set for accounts the Admin created with a temporary password: they must choose their own at first log-in.</summary>
    public bool MustChangePassword { get; set; }
}
