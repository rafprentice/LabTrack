using System.Globalization;

namespace LabTrack.Helpers;

/// <summary>
/// Small formatting helpers used by the views.
/// Kept in one static class so they are easy to unit test.
/// </summary>
public static class DisplayFormat
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    /// <summary>"Juan Dela Cruz" -> "JD", "Admin" -> "A", "" -> "?".</summary>
    public static string Initials(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "?";

        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var first = char.ToUpperInvariant(parts[0][0]);
        if (parts.Length == 1) return first.ToString();

        var last = char.ToUpperInvariant(parts[^1][0]);
        return $"{first}{last}";
    }

    /// <summary>"Juan Dela Cruz" -> "Juan". Falls back to "Admin".</summary>
    public static string FirstName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Admin";
        return name.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
    }

    /// <summary>"Good morning" / "Good afternoon" / "Good evening" based on the hour.</summary>
    public static string Greeting(DateTime localNow) => localNow.Hour switch
    {
        < 12 => "Good morning",
        < 18 => "Good afternoon",
        _ => "Good evening"
    };

    /// <summary>"Oct 24, 2026" (spec format MMM dd, yyyy).</summary>
    public static string Date(DateTime value) => value.ToString("MMM dd, yyyy", English);

    /// <summary>Short month name: 1 -> "Jan".</summary>
    public static string MonthShort(int month) =>
        English.DateTimeFormat.GetAbbreviatedMonthName(month);

    /// <summary>"just now", "5m ago", "3h ago", "2d ago", or a date after a week.</summary>
    public static string TimeAgo(DateTime value, DateTime now)
    {
        var diff = now - value;
        if (diff < TimeSpan.Zero) diff = TimeSpan.Zero;

        if (diff.TotalMinutes < 1) return "just now";
        if (diff.TotalHours < 1) return $"{(int)diff.TotalMinutes}m ago";
        if (diff.TotalDays < 1) return $"{(int)diff.TotalHours}h ago";
        if (diff.TotalDays < 7) return $"{(int)diff.TotalDays}d ago";
        return Date(value);
    }

    /// <summary>"+12%", "-3%", "+0%". Used by the Total Equipment pill.</summary>
    public static string SignedPercent(decimal value)
    {
        var rounded = Math.Round(value, 0, MidpointRounding.AwayFromZero);
        return rounded < 0 ? $"{rounded}%" : $"+{rounded}%";
    }
}
