namespace LabTrack.ViewModels;

/// <summary>Data for the shared _Pager partial ("Showing 11–20 of 48 items  ‹ 1 2 3 … 5 ›").</summary>
public class PagerViewModel
{
    public int Page { get; init; }
    public int TotalPages { get; init; }
    public int TotalCount { get; init; }
    public int FirstItem { get; init; }
    public int LastItem { get; init; }
    public IReadOnlyList<int?> Window { get; init; } = [];

    /// <summary>Plural noun for the summary text, e.g. "items".</summary>
    public string Noun { get; init; } = "items";

    /// <summary>Builds the link for a page number.</summary>
    public Func<int, string> UrlFor { get; init; } = _ => "#";

    public static PagerViewModel From<T>(PagedResult<T> result, Func<int, string> urlFor, string noun) => new()
    {
        Page = result.Page,
        TotalPages = result.TotalPages,
        TotalCount = result.TotalCount,
        FirstItem = result.FirstItemNumber,
        LastItem = result.LastItemNumber,
        Window = result.PageWindow(),
        UrlFor = urlFor,
        Noun = noun
    };
}
