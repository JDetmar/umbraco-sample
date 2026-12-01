using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Reads a rendered page as a document, so a test asserts inside the component it is about rather than matching markup
/// strings anywhere on the page (ES-001: a check that survives attribute order, white space and the neighbouring blocks,
/// and fails on the component it names).
/// </summary>
internal static class RenderedPage
{
    /// <summary>The whole page as a document.</summary>
    public static async Task<IDocument> DocumentAsync(this HttpClient web, string path) =>
        new HtmlParser().ParseDocument(await web.GetStringAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken));

    /// <summary>The page's main element.</summary>
    public static async Task<IElement> MainAsync(this HttpClient web, string path) =>
        MainOf(await web.GetStringAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken));

    /// <summary>The main element of the given markup.</summary>
    public static IElement MainOf(string html) => new HtmlParser().ParseDocument(html).QuerySelector("main").ShouldNotBeNull("the page has a main element");

    /// <summary>
    /// Every component of one kind, in page order: the elements whose first class is the component's root class, such as
    /// <c>c-hero</c>. An element that carries the root class after another class is not a root.
    /// </summary>
    public static IReadOnlyList<IElement> Components(this IElement scope, string root) =>
        [.. scope.QuerySelectorAll($".{root}").Where(element => element.ClassList.Length > 0 && element.ClassList[0] == root)];

    /// <summary>The one component of this kind with a heading inside it (h1 to h4) that reads <paramref name="heading"/>.</summary>
    public static IElement Component(this IElement scope, string root, string heading) =>
        scope.Components(root).Where(component => component.QuerySelectorAll("h1, h2, h3, h4").Any(element => element.Text() == heading))
            .ShouldHaveSingleItem($"one {root} headed \"{heading}\"");

    /// <summary>The only component of this kind in <paramref name="scope"/>.</summary>
    public static IElement Only(this IElement scope, string root) => scope.Components(root).ShouldHaveSingleItem($"one {root}");

    /// <summary>The only element in <paramref name="scope"/> that matches <paramref name="selector"/>.</summary>
    public static IElement One(this IElement scope, string selector) =>
        scope.QuerySelectorAll(selector).ShouldHaveSingleItem($"one {selector}");

    /// <summary>Every element in <paramref name="scope"/> that matches <paramref name="selector"/>, in page order.</summary>
    public static IReadOnlyList<IElement> All(this IElement scope, string selector) => [.. scope.QuerySelectorAll(selector)];

    /// <summary>Text as a reader sees it: white space collapsed and trimmed.</summary>
    public static string Text(this INode node) =>
        string.Join(' ', node.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The element's tag name in lower case, such as <c>h2</c>.</summary>
    public static string Tag(this IElement element) => element.LocalName;
}
