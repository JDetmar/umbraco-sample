namespace UmbracoSample.Components;

/// <summary>
/// Previous and next links and page numbers, shared by the article listing and the search results: the current page,
/// the last page, the page numbers to show (null where pages are left out) and the address of each page.
/// </summary>
public sealed record PaginationView(int Page, int LastPage, IReadOnlyList<int?> Numbers, Func<int, string> Href);
