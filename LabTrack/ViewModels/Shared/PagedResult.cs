namespace LabTrack.ViewModels;

/// <summary>
/// A single page of items plus the numbers the pagination footer needs.
/// Reusable for any list page (Equipment, Users, etc.).
/// </summary>
public class PagedResult<T>
{
    public IReadOnlyList<T> Items { get; set; } = [];

    /// <summary>Current page, starting at 1.</summary>
    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 5;

    /// <summary>Total matching records in the database (all pages).</summary>
    public int TotalCount { get; set; }

    /// <summary>Always at least 1, so an empty table shows "Page 1 of 1".</summary>
    public int TotalPages => TotalCount <= 0 || PageSize <= 0
        ? 1
        : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < TotalPages;

    /// <summary>Number of the first item on this page (0 when empty), e.g. "Showing 11–20".</summary>
    public int FirstItemNumber => Items.Count == 0 ? 0 : (Page - 1) * PageSize + 1;

    /// <summary>Number of the last item on this page.</summary>
    public int LastItemNumber => Items.Count == 0 ? 0 : FirstItemNumber + Items.Count - 1;

    /// <summary>
    /// Page numbers for the pager, with null where "…" goes.
    /// Page 5 of 19 -> 1, null, 4, 5, 6, null, 19
    /// </summary>
    public IReadOnlyList<int?> PageWindow(int around = 1)
    {
        var pages = new List<int?>();
        var last = TotalPages;
        for (var p = 1; p <= last; p++)
        {
            var show = p == 1 || p == last || Math.Abs(p - Page) <= around;
            if (show) pages.Add(p);
            else if (pages.Count > 0 && pages[^1] is not null) pages.Add(null);
        }
        return pages;
    }

    public static PagedResult<T> Empty(int pageSize = 5) => new() { PageSize = pageSize };
}
