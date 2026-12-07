using System.Text.RegularExpressions;

namespace LabTrack.Validation;

/// <summary>
/// Philippine mobile numbers. People type them many ways; LabTrack stores one:
///   "0917 123 4567", "0917-123-4567", "+63 917 123 4567", "639171234567"  ->  "09171234567"
/// and shows them as "0917 123 4567".
/// </summary>
public static class PhoneNumberFormat
{
    public const string Example = "0917 123 4567";
    public const string ErrorMessage = "Enter a Philippine mobile number, e.g. 0917 123 4567.";

    private static readonly Regex Stored = new(@"^09\d{9}$", RegexOptions.Compiled);

    /// <summary>Digits only, in the 09XXXXXXXXX form. Returns the input digits unchanged if it can't be converted.</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var digits = new string(value.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("63") && digits.Length == 12) digits = "0" + digits[2..]; // +63 917... -> 0917...
        if (digits.StartsWith('9') && digits.Length == 10) digits = "0" + digits;      // 917...     -> 0917...
        return digits;
    }

    /// <summary>True when the number is (or can be turned into) 09XXXXXXXXX.</summary>
    public static bool IsValid(string? value) => Normalize(value) is string n && Stored.IsMatch(n);

    /// <summary>"09171234567" -> "0917 123 4567". Anything else is returned as it is.</summary>
    public static string? Display(string? value)
    {
        var n = Normalize(value);
        return n is not null && Stored.IsMatch(n) ? $"{n[..4]} {n[4..7]} {n[7..]}" : value;
    }
}
