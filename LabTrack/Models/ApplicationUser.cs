using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace LabTrack.Models;

/// <summary>
/// LabTrack user account (Admin, Organization or Student).
/// Extends the built-in Identity user with the name shown in the app.
/// </summary>
public class ApplicationUser : IdentityUser
{
    /// <summary>
    /// Name shown in the app: a person's full name, or the organization's name
    /// (e.g. "Junior IT Society"). Falls back to the email when empty.
    /// </summary>
    [MaxLength(150)]
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Students only: 8 digits, 2-digit year + 6 digits (e.g. 26857575). See Validation/StudentIdFormat.</summary>
    [MaxLength(8)]
    public string? StudentId { get; set; }

    /// <summary>Organizations only: charter code, e.g. "ORG-41".</summary>
    [MaxLength(20)]
    public string? CharterCode { get; set; }

    /// <summary>Laboratories this organization manages (empty for admins and students).</summary>
    public ICollection<Laboratory> Laboratories { get; set; } = new List<Laboratory>();
}
