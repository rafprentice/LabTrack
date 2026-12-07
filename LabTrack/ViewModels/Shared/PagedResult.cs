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

    public static PagedResult<T> Empty(int pageSize = 5) => new() { PageSize = pageSize };
}
