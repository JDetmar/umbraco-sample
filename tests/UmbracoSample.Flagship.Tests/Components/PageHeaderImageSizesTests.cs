using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Shouldly;
using UmbracoSample.Components;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>
/// The page header image's <c>sizes</c> repeats the page column's width, which the tokens set and an attribute cannot
/// read (docs/components/page-header.md, "The image"). This ties the two, so a change to the column fails here instead
/// of quietly sending phones and wide screens the wrong file.
/// </summary>
public sealed partial class PageHeaderImageSizesTests
{
    [Fact]
    public void The_image_sizes_follow_the_page_column_and_its_padding()
    {
        var root = RepositoryRoot();
        var tokens = JsonNode.Parse(File.ReadAllText(Path.Join(root, "frontend", "tokens", "base", "space.json")))!;
        var page = Rem(tokens["measure"]!["page"]!["$value"]!.GetValue<string>());
        var padding = Rem(tokens["space"]!["m"]!["$value"]!.GetValue<string>());

        // main is the column: at most measure.page wide, its padding space.m on each side (frontend/src/base.css).
        var baseCss = File.ReadAllText(Path.Join(root, "frontend", "src", "base.css"));
        MainColumn().IsMatch(baseCss).ShouldBeTrue("main is no longer measure.page wide with space.m padding; update PageHeaderModel.ImageSizes and this test");

        var inner = page - (2 * padding);
        PageHeaderModel.ImageSizes.ShouldBe(string.Create(
            CultureInfo.InvariantCulture,
            $"(min-width: {page}rem) {inner}rem, calc(100vw - {2 * padding}rem)"));
    }

    private static decimal Rem(string value)
    {
        value.ShouldEndWith("rem");
        return decimal.Parse(value[..^3], CultureInfo.InvariantCulture);
    }

    [GeneratedRegex(@"main\s*\{\s*max-width:\s*var\(--measure-page\);\s*margin-inline:\s*auto;\s*padding:\s*var\(--space-m\);\s*\}")]
    private static partial Regex MainColumn();

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Join(directory.FullName, "UmbracoSample.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
