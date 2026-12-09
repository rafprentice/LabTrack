namespace LabTrack.Services.Accounts;

/// <summary>
/// Who is responsible for the personal data in LabTrack, shown on the privacy notice (/Home/Privacy) and at Register.
/// appsettings.json: "Privacy": { "SchoolName": "...", "ContactEmail": "..." }.
/// </summary>
public class PrivacyOptions
{
    public const string Section = "Privacy";

    public string SchoolName { get; set; } = "UC Main Campus";

    /// <summary>Where people send privacy questions and requests (the school's data protection officer).</summary>
    public string ContactEmail { get; set; } = "ucmaincampus@uc.edu";
}
