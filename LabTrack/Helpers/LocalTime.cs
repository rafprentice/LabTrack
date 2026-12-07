namespace LabTrack.Helpers;

/// <summary>
/// Philippine time (UTC+8) regardless of where the server runs.
/// Hosting sites like Azure or Render run in UTC, which would make the
/// greeting say "Good morning" at 8 PM and dates show the wrong day.
/// </summary>
public static class LocalTime
{
    private static readonly TimeZoneInfo Manila = FindManila();

    public static DateTime Now(TimeProvider clock) =>
        TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Manila).DateTime;

    /// <summary>Converts a Philippine date/time to UTC (for database queries).</summary>
    public static DateTime ToUtc(DateTime local) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Manila);

    /// <summary>Converts a UTC timestamp from the database to Philippine time.</summary>
    public static DateTime FromUtc(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Manila);

    private static TimeZoneInfo FindManila()
    {
        // "Asia/Manila" works on Linux/macOS and on Windows 10+ (.NET 6+).
        // "Singapore Standard Time" is the Windows id for UTC+8 without daylight saving.
        foreach (var id in new[] { "Asia/Manila", "Singapore Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("PHT", TimeSpan.FromHours(8), "Philippine Time", "Philippine Time");
    }
}
