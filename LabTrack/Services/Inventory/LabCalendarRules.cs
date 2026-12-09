using System.Globalization;
using LabTrack.Services.Accounts;

namespace LabTrack.Services.Inventory;

/// <summary>A closed date as the rules see it (LaboratoryId null = school holiday).</summary>
public sealed record ClosedDate(int? LaboratoryId, DateOnly Date, string Reason);

/// <summary>
/// When a laboratory is closed for borrowing (no database code, unit tested):
/// its weekly closed days (e.g. every Sunday), school holidays (all labs), and its own closed dates.
/// </summary>
public static class LabCalendarRules
{
    public const int ReasonMaxLength = 100;

    /// <summary>How far ahead a closed date can be set.</summary>
    public const int MaxDaysAhead = 400;

    // Monday first, the way people read a week
    public static readonly DayOfWeek[] WeekOrder =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    public static int Mask(IEnumerable<DayOfWeek>? days) =>
        (days ?? []).Where(d => d >= DayOfWeek.Sunday && d <= DayOfWeek.Saturday).Aggregate(0, (m, d) => m | (1 << (int)d));

    public static IReadOnlyList<DayOfWeek> Days(int mask) =>
        WeekOrder.Where(d => (mask & (1 << (int)d)) != 0).ToList();

    public static bool IsClosedWeekday(int mask, DayOfWeek day) => (mask & (1 << (int)day)) != 0;

    /// <summary>"Closed on Sundays", "Closed on Saturdays and Sundays", or null when open every day.</summary>
    public static string? DescribeWeekdays(int mask)
    {
        var days = Days(mask).Select(d => d + "s").ToList();
        return days.Count switch
        {
            0 => null,
            1 => $"Closed on {days[0]}",
            _ => $"Closed on {string.Join(", ", days.Take(days.Count - 1))} and {days[^1]}"
        };
    }

    /// <summary>
    /// Why the laboratory is closed on that date, or null when it's open.
    /// A school holiday wins over the lab's own date, which wins over the weekly closed day.
    /// </summary>
    public static string? ClosedReason(DateOnly date, int laboratoryId, int weekdayMask, IEnumerable<ClosedDate> closedDates)
    {
        var onDate = closedDates.Where(c => c.Date == date).ToList();
        var school = onDate.FirstOrDefault(c => c.LaboratoryId is null);
        if (school is not null) return $"{school.Reason} (school holiday)";
        var own = onDate.FirstOrDefault(c => c.LaboratoryId == laboratoryId);
        if (own is not null) return own.Reason;
        return IsClosedWeekday(weekdayMask, date.DayOfWeek) ? $"closed every {date.DayOfWeek}" : null;
    }

    /// <summary>Checks a new closed date. Today is allowed (a lab can close suddenly); past dates aren't.</summary>
    public static List<FieldError> Validate(DateOnly? date, string? reason, DateOnly today, bool alreadyClosed)
    {
        var errors = new List<FieldError>();
        if (date is null) errors.Add(new("Date", "Choose a date."));
        else if (date < today) errors.Add(new("Date", "Choose today or a later date."));
        else if (date > today.AddDays(MaxDaysAhead)) errors.Add(new("Date", "Choose a date within the next year."));
        else if (alreadyClosed) errors.Add(new("Date", $"{date.Value.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)} is already closed."));

        var text = AccountRules.Tidy(reason);
        if (string.IsNullOrEmpty(text)) errors.Add(new("Reason", "Say why, e.g. \"Rizal Day\"."));
        else if (text.Length > ReasonMaxLength) errors.Add(new("Reason", $"Use {ReasonMaxLength} characters or fewer."));
        return errors;
    }
}
