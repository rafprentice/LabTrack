using System.Text.RegularExpressions;
using LabTrack.Models;
using Microsoft.EntityFrameworkCore;

namespace LabTrack.Services.Borrowing;

/// <summary>The search box on the borrowing pages (Borrow Requests, Returns &amp; Overdue).</summary>
public static class BorrowSearch
{
    // "BR-00012", "br12", "00012" or "12" all find request 12
    private static readonly Regex ReferencePattern = new(@"^(?:BR-?)?0*(\d{1,9})$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Matches the BR number, borrower name, email or Student ID, the purpose, or an item name.</summary>
    public static IQueryable<BorrowRequest> Apply(IQueryable<BorrowRequest> q, string? search)
    {
        if (string.IsNullOrWhiteSpace(search)) return q;

        var term = search.Trim();
        var pattern = $"%{term}%";
        var match = ReferencePattern.Match(term);
        var referenceId = match.Success && int.TryParse(match.Groups[1].Value, out var id) ? id : -1;

        return q.Where(r => r.Id == referenceId
                         || EF.Functions.Like(r.Borrower!.DisplayName, pattern)
                         || EF.Functions.Like(r.Borrower.Email, pattern)
                         || EF.Functions.Like(r.Borrower.StudentId, pattern)
                         || EF.Functions.Like(r.Purpose, pattern)
                         || r.Items.Any(i => EF.Functions.Like(i.Equipment!.Name, pattern)));
    }
}
