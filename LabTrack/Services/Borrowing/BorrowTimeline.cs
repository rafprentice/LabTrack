using LabTrack.Helpers;
using LabTrack.Models;
using LabTrack.ViewModels.Borrowing;

namespace LabTrack.Services.Borrowing;

/// <summary>Turns a request's saved timestamps into the history shown on the details page.</summary>
public static class BorrowTimeline
{
    public static IReadOnlyList<TimelineStep> Build(BorrowRequestDetailsViewModel r, string returnTimeLabel, DateTime nowUtc)
    {
        var steps = new List<TimelineStep>
        {
            new("Requested", $"by {r.BorrowerName}", LocalTime.FromUtc(r.RequestedAt), "clipboard", "blue")
        };

        if (r.DecidedAt is DateTime decided)
        {
            var who = r.DecidedByName is null ? "" : $"by {r.DecidedByName}";
            if (r.SavedStatus == BorrowRequestStatus.Rejected)
            {
                var reason = string.IsNullOrWhiteSpace(r.DecisionNote) ? who : $"{who} · “{r.DecisionNote}”";
                steps.Add(new("Rejected", reason.Trim(' ', '·'), LocalTime.FromUtc(decided), "x", "rose"));
            }
            else
            {
                steps.Add(new("Approved", who, LocalTime.FromUtc(decided), "check-circle", "emerald"));
            }
        }

        if (r.ReleasedAt is DateTime released)
            steps.Add(new("Picked up", $"Borrower told to return by {returnTimeLabel}", LocalTime.FromUtc(released), "arrows", "amber"));

        if (r.ReminderSentAt is DateTime reminded)
            steps.Add(new("Reminder sent", $"Asked to return before {returnTimeLabel}", LocalTime.FromUtc(reminded), "bell", "blue"));

        var stillOut = r.SavedStatus == BorrowRequestStatus.Borrowed;
        var returnedLate = r.ReturnedAt is DateTime ret && ret > r.DueAtUtc;
        if ((stillOut && nowUtc > r.DueAtUtc) || returnedLate)
            steps.Add(new("Became overdue", $"Not returned by {returnTimeLabel}", LocalTime.FromUtc(r.DueAtUtc), "alarm", "rose"));

        if (r.OverdueNoticeSentAt is DateTime notice)
            steps.Add(new("Overdue notice sent", "Borrower and laboratory notified", LocalTime.FromUtc(notice), "bell", "rose"));

        foreach (var f in r.FollowUps)
            steps.Add(new("Reminder sent again", f.SenderName is null ? "Sent by hand" : $"by {f.SenderName}", LocalTime.FromUtc(f.SentAtUtc), "send", "rose"));

        foreach (var problem in r.Problems)
            steps.Add(new("Problem reported", problem.ItemName is null ? $"“{problem.Message}”" : $"{problem.ItemName}: “{problem.Message}”",
                LocalTime.FromUtc(problem.AtUtc), "alert-triangle", "amber"));

        // Returns recorded in parts: each earlier entry is "Partly returned"; the last one closes the request.
        var finalRecord = r.ReturnedAt is not null && r.Returns.Count > 0 ? r.Returns[^1] : null;
        foreach (var record in r.Returns.Where(x => !ReferenceEquals(x, finalRecord)))
        {
            var problem = record.Damaged + record.Missing > 0;
            steps.Add(new("Partly returned", WithNote(Who(record.Summary, record.ByName), record.Note),
                LocalTime.FromUtc(record.AtUtc), "undo", problem ? "rose" : "blue"));
        }

        if (r.ReturnedAt is DateTime returned)
        {
            var late = returned > r.DueAtUtc ? $"{LateBy(returned - r.DueAtUtc)} late" : "On time";
            var problem = finalRecord is not null && finalRecord.Damaged + finalRecord.Missing > 0;
            var detail = problem ? WithNote($"{late} · {finalRecord!.Summary}", finalRecord.Note) : late;
            steps.Add(new("Returned", detail, LocalTime.FromUtc(returned), "undo",
                problem ? "rose" : returned > r.DueAtUtc ? "amber" : "emerald"));
        }

        if (r.CancelledAt is DateTime cancelled)
        {
            var at = LocalTime.FromUtc(cancelled);
            steps.Add(BorrowWorkflowRules.WhoCancelled(r.DecisionNote) switch
            {
                CancelledBy.Expired => new("Expired", $"{r.DecisionNote}, so the approval ended", at, "hourglass", "slate"),
                CancelledBy.Laboratory => new("Approval cancelled", $"by {r.OrganizationName ?? "the Admin"} · “{r.DecisionNote}”", at, "x", "rose"),
                _ => new("Cancelled", "by the borrower", at, "x", "slate")
            });
        }

        return steps.OrderBy(s => s.AtLocal).ToList();
    }

    private static string Who(string text, string? by) => by is null ? text : $"{text} · recorded by {by}";
    private static string WithNote(string text, string? note) => string.IsNullOrWhiteSpace(note) ? text : $"{text} · “{note}”";

    /// <summary>"45 min", "2 h 5 min", "1 day 3 h".</summary>
    public static string LateBy(TimeSpan span)
    {
        if (span.TotalMinutes < 60) return $"{Math.Max(1, (int)span.TotalMinutes)} min";
        if (span.TotalHours < 24)
        {
            var m = span.Minutes;
            return m == 0 ? $"{(int)span.TotalHours} h" : $"{(int)span.TotalHours} h {m} min";
        }
        var days = (int)span.TotalDays;
        var hours = span.Hours;
        return $"{days} {(days == 1 ? "day" : "days")}{(hours > 0 ? $" {hours} h" : "")}";
    }
}
