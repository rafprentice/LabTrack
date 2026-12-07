using System.Text.RegularExpressions;

namespace LabTrack.Validation;

/// <summary>
/// LabTrack Student ID format: 8 digits = 2-digit year + 6-digit number.
///   Example: 26857575  ->  year 26 (2026), number 857575
///
/// Use it on any model or form field with the built-in attribute, which also
/// gives client-side (jQuery) validation automatically:
///
///   [Required]
///   [RegularExpression(StudentIdFormat.Pattern, ErrorMessage = StudentIdFormat.ErrorMessage)]
///   [StringLength(StudentIdFormat.Length, MinimumLength = StudentIdFormat.Length)]
///   [Display(Name = "Student ID")]
///   public string StudentId { get; set; } = string.Empty;
/// </summary>
public static class StudentIdFormat
{
    /// <summary>Total number of digits.</summary>
    public const int Length = 8;

    /// <summary>Exactly 8 digits 0-9 (no dash, no spaces).</summary>
    public const string Pattern = "^[0-9]{8}$";

    public const string Example = "26857575";

    public const string ErrorMessage =
        "Student ID must be 8 digits: the 2-digit year, then 6 digits (example: 26857575).";

    private static readonly Regex Regex = new(Pattern, RegexOptions.Compiled);

    /// <summary>True for "26857575"; false for "2026-857575", "2685757", null, etc.</summary>
    public static bool IsValid(string? value) => value is not null && Regex.IsMatch(value);

    /// <summary>"26857575" -> 2026. Returns null when the ID is not valid.</summary>
    public static int? Year(string? value) =>
        IsValid(value) ? 2000 + int.Parse(value![..2]) : null;

    /// <summary>"26857575" -> "857575". Returns null when the ID is not valid.</summary>
    public static string? Number(string? value) =>
        IsValid(value) ? value![2..] : null;
}
