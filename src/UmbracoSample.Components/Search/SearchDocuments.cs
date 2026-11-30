using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Extensions;
using UmbracoSample.Components.Offices;
using UmbracoSample.Components.People;

namespace UmbracoSample.Components.Search;

/// <summary>What site search indexes for one page: its title, its summary and its body text.</summary>
public sealed record SearchDocument(string Title, string? Summary, string Body);

/// <summary>
/// Decides which pages site search may return and reads their text (docs/components/search.md, "What is searched").
/// A page is searchable when it has a template, is not a search page or the not-found page, is not hidden from search
/// by its editor, and, for a bio or office page, is complete: an incomplete one is <c>noindex</c>, so search leaves it
/// out too.
/// </summary>
public sealed class SearchDocuments(IOptionsMonitor<ContentSettings> contentSettings, ILogger<SearchDocuments> logger)
{
    public SearchDocument? For(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        if (!IsSearchable(page))
        {
            return null;
        }

        var source = new PublishedBlockSource(page, logger);
        var title = page.Value<string>("title") is { Length: > 0 } own ? own.Trim() : page.Name;
        return new SearchDocument(title, PageText.Summary(source), PageText.Body(source, SearchFields.MaxBodyLength));
    }

    public bool IsSearchable(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        return page.TemplateId is > 0
            && page.ContentType.Alias != SearchFields.SearchResultsAlias
            && page.Value<bool>(SearchFields.HideFromSearchAlias) is false
            && !contentSettings.CurrentValue.Error404Collection.Any(notFound => notFound.ContentKey == page.Key)
            && page.ContentType.Alias switch
            {
                // The same rules the catalogs apply, without their warnings: indexing runs often, and the catalogs
                // already log an incomplete page when it is shown.
                PeopleFields.PersonAlias => PeopleCatalog.IsComplete(page),
                OfficeFields.OfficeAlias => OfficeCatalog.IsComplete(page),
                _ => true,
            };
    }
}
