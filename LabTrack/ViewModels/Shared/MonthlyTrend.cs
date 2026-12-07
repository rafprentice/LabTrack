namespace LabTrack.ViewModels;

/// <summary>
/// Twelve monthly counts (Jan..Dec) for one year, used by the bar chart.
/// Also returned as JSON by the dashboard API when the year changes.
/// </summary>
public class MonthlyTrend
{
    public int Year { get; set; }

    /// <summary>Exactly 12 values: index 0 = January, index 11 = December.</summary>
    public int[] Counts { get; set; } = new int[12];

    public int Total => Counts.Sum();

    public bool HasData => Total > 0;

    /// <summary>1–12 for the busiest month, or null when every month is 0.</summary>
    public int? PeakMonth
    {
        get
        {
            if (!HasData) return null;
            var max = Counts.Max();
            return Array.IndexOf(Counts, max) + 1; // first month with the highest count
        }
    }

    public int PeakCount => HasData ? Counts.Max() : 0;

    public static MonthlyTrend Empty(int year) => new() { Year = year, Counts = new int[12] };

    /// <summary>Builds a trend from (month, count) pairs; missing months stay 0.</summary>
    public static MonthlyTrend FromMonthCounts(int year, IEnumerable<(int Month, int Count)> monthCounts)
    {
        var trend = Empty(year);
        foreach (var (month, count) in monthCounts)
        {
            if (month is >= 1 and <= 12)
            {
                trend.Counts[month - 1] += count;
            }
        }
        return trend;
    }
}
