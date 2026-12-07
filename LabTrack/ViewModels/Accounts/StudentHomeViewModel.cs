namespace LabTrack.ViewModels.Accounts;

/// <summary>The home page for a logged-in student (until the Student portal is built).</summary>
public class StudentHomeViewModel
{
    public string Name { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public bool IsStudent { get; set; }
    public string? Email { get; set; }
    public string? StudentId { get; set; }
    public string? Course { get; set; }
    public string? YearLevel { get; set; }
    public int? Age { get; set; }
    public string? Phone { get; set; }
}
