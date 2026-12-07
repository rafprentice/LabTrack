using System.Globalization;
using System.Text;
using LabTrack.Helpers;
using LabTrack.ViewModels.Admin;

namespace LabTrack.Services.Admin;

/// <summary>
/// Turns the dashboard numbers into a CSV file for the "Export Summary" button.
/// Separate from the controller so it can be unit tested.
/// </summary>
public static class DashboardCsvExporter
{
    public static byte[] Build(AdminDashboardViewModel vm, DateTime generatedAt)
    {
        var sb = new StringBuilder();

        sb.AppendLine("LabTrack Admin Summary");
        sb.AppendLine($"Generated,{Escape(generatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))}");
        sb.AppendLine();

        sb.AppendLine("Metric,Value");
        sb.AppendLine($"Total Equipment,{vm.TotalEquipment}");
        sb.AppendLine($"Currently Borrowed,{vm.CurrentlyBorrowed}");
        sb.AppendLine($"Due Back Tonight,{vm.DueToday}");
        sb.AppendLine($"Pending Borrow Requests,{vm.PendingRequests}");
        sb.AppendLine($"Overdue Returns,{vm.OverdueReturns}");
        sb.AppendLine($"Returned Today,{vm.ReturnedToday}");
        sb.AppendLine();

        sb.AppendLine($"Borrow Requests per Month ({vm.BorrowTrend.Year}),Count");
        for (var m = 1; m <= 12; m++)
        {
            sb.AppendLine($"{DisplayFormat.MonthShort(m)},{vm.BorrowTrend.Counts[m - 1]}");
        }
        sb.AppendLine($"Total,{vm.BorrowTrend.Total}");

        // UTF-8 with BOM so Excel opens names with ñ, é, etc. correctly.
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    /// <summary>Quotes a CSV value if it contains a comma, quote or line break.</summary>
    public static string Escape(string value)
    {
        if (value.IndexOfAny([',', '"', '\n', '\r']) < 0) return value;
        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
