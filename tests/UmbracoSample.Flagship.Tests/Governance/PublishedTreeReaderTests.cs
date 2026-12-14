using Shouldly;
using UmbracoSample.Domain.Governance;
using UmbracoSample.Governance;

namespace UmbracoSample.Flagship.Tests.Governance;

/// <summary>
/// The walk over the published tree (research R4, R5, R7): every published item once, parents before children, each
/// classified by its type's composition, with the stored owner id, cycle item and last-reviewed date as the published
/// cache returns them in 17.9.0. The value shapes are pinned here: the user picker stores an integer user id, which
/// Umbraco's integer converter returns as an int (and as 0 when empty, so the tree asks whether the property has a value
/// first and gives null), the single-choice dropdown converts to a string (empty when unset), and the date-only editor
/// converts to a <see cref="DateOnly"/>.
/// </summary>
public sealed class PublishedTreeReaderTests
{
    private static readonly Guid Home = Key(1);
    private static readonly Guid About = Key(2);
    private static readonly Guid Team = Key(3);
    private static readonly Guid People = Key(4);
    private static readonly Guid Person = Key(5);
    private static readonly Guid Settings = Key(6);

    [Fact]
    public void Every_published_item_is_read_once_with_parents_before_children()
    {
        var tree = new FakeTree()
            .Root(Page(Home, "Home"))
            .Child(Home, Page(About, "About"))
            .Child(About, Page(Team, "Team"))
            .Child(Home, Folder(People, "People"))
            .Child(People, Page(Person, "Ada"))
            .Child(Home, Other(Settings, "Settings"));

        var nodes = Walk(tree);

        nodes.Select(node => node.Name).ShouldBe(["Home", "About", "Team", "People", "Ada", "Settings"]);
        nodes.Select(node => node.ParentKey).ShouldBe([null, Home, About, Home, People, Home]);
        nodes.Select(node => node.Kind).ShouldBe([NodeKind.Page, NodeKind.Page, NodeKind.Page, NodeKind.Folder, NodeKind.Page, NodeKind.Other]);
        Inheritance.Resolve(nodes).Count.ShouldBe(nodes.Count, "the walk's order is the tree order inheritance needs");
    }

    [Fact]
    public void A_cancelled_walk_stops_before_reading_another_item()
    {
        // The list stops when its caller goes away or after its deadline (contracts/governance-export.md, "Limits").
        var tree = new FakeTree().Root(Page(Home, "Home")).Child(Home, Page(About, "About"));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Should.Throw<OperationCanceledException>(() => PublishedTreeReader.Walk(tree, cancelled.Token));
    }

    [Fact]
    public void Each_root_is_walked_in_turn()
    {
        var tree = new FakeTree().Root(Page(Home, "Site A")).Root(Page(About, "Site B")).Child(About, Page(Team, "B child"));

        Guid? about = About;
        Walk(tree).Select(node => (node.Name, node.ParentKey)).ShouldBe([("Site A", null), ("Site B", null), ("B child", about)]);
    }

    [Fact]
    public void A_deep_tree_is_walked_without_recursion()
    {
        var tree = new FakeTree().Root(Page(Key(1), "Level 1"));
        for (var level = 2; level <= 5_000; level++)
        {
            tree.Child(Key(level - 1), Page(Key(level), $"Level {level}"));
        }

        Walk(tree).Count.ShouldBe(5_000);
    }

    [Fact]
    public void The_stored_owner_id_is_read_whatever_number_type_the_cache_returns()
    {
        var nodes = Walk(new FakeTree()
            .Root(Page(Home, "Home", (GovernanceAliases.Owner, -1)))
            .Child(Home, Page(About, "About", (GovernanceAliases.Owner, 42L)))
            .Child(Home, Folder(People, "People", (GovernanceAliases.Owner, "7"))));

        nodes.Select(node => node.Owner.ShouldNotBeNull().Value).ShouldBe(["-1", "42", "7"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void No_stored_owner_is_no_owner(string? stored) =>
        Walk(new FakeTree().Root(Page(Home, "Home", (GovernanceAliases.Owner, stored)))).Single().Owner.ShouldBeNull();

    [Fact]
    public void The_cycle_is_read_from_the_dropdown_item()
    {
        var nodes = Walk(new FakeTree()
            .Root(Page(Home, "Home", (GovernanceAliases.Cycle, "6 months")))
            .Child(Home, Folder(People, "People", (GovernanceAliases.Cycle, "24 months"))));

        nodes.Select(node => node.Cycle?.Months).ShouldBe([6, 24]);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("18 months")]
    public void An_unset_or_unknown_cycle_is_not_set_so_the_page_inherits(string? stored) =>
        Walk(new FakeTree().Root(Page(Home, "Home", (GovernanceAliases.Cycle, stored)))).Single().Cycle.ShouldBeNull();

    [Fact]
    public void Last_reviewed_is_read_from_a_page_only()
    {
        var reviewed = new DateOnly(2026, 3, 4);
        var nodes = Walk(new FakeTree()
            .Root(Page(Home, "Home", (GovernanceAliases.LastReviewed, reviewed)))
            .Child(Home, Page(About, "About", (GovernanceAliases.LastReviewed, null)))
            .Child(Home, Other(Settings, "Settings", (GovernanceAliases.LastReviewed, reviewed))));

        nodes.Select(node => node.LastReviewed).ShouldBe([reviewed, null, null]);
    }

    [Fact]
    public void Only_pages_have_an_address()
    {
        var nodes = Walk(new FakeTree()
            .Root(Page(Home, "Home"))
            .Child(Home, Folder(People, "People"))
            .Child(Home, Other(Settings, "Settings")));

        nodes.Select(node => node.Address).ShouldBe(["https://example.test/home", null, null]);
    }

    [Fact]
    public void An_item_that_is_not_governed_passes_nothing_down_even_if_it_has_the_fields()
    {
        var node = Walk(new FakeTree().Root(Other(Settings, "Settings", (GovernanceAliases.Owner, 9), (GovernanceAliases.Cycle, "3 months")))).Single();

        node.Owner.ShouldBeNull();
        node.Cycle.ShouldBeNull();
    }

    [Fact]
    public void The_creation_date_is_the_utc_day()
    {
        var item = Page(Home, "Home") with { Created = new DateTime(2026, 5, 31, 23, 30, 0, DateTimeKind.Utc) };

        Walk(new FakeTree().Root(item)).Single().Created.ShouldBe(new DateOnly(2026, 5, 31));
    }

    [Fact]
    public void A_local_creation_time_is_converted_to_utc_first()
    {
        var local = new DateTime(2026, 5, 31, 23, 30, 0, DateTimeKind.Local);
        var item = Page(Home, "Home") with { Created = local };

        Walk(new FakeTree().Root(item)).Single().Created.ShouldBe(DateOnly.FromDateTime(local.ToUniversalTime()));
    }

    private static IReadOnlyList<GovernanceNode> Walk(IPublishedTree tree) => PublishedTreeReader.Walk(tree, TestContext.Current.CancellationToken);

    private static Guid Key(int i) => new(i, 0, 0, new byte[8]);

    private static PublishedItem Page(Guid key, string name, params (string Alias, object? Value)[] values) =>
        Item(key, name, GovernanceAliases.PageComposition, values) with { Address = () => $"https://example.test/{name.ToLowerInvariant()}" };

    private static PublishedItem Folder(Guid key, string name, params (string Alias, object? Value)[] values) =>
        Item(key, name, GovernanceAliases.FolderComposition, values);

    private static PublishedItem Other(Guid key, string name, params (string Alias, object? Value)[] values) =>
        Item(key, name, "siteSettings", values);

    private static PublishedItem Item(Guid key, string name, string composition, (string Alias, object? Value)[] values)
    {
        var stored = values.ToDictionary(v => v.Alias, v => v.Value, StringComparer.Ordinal);
        return new PublishedItem(
            key,
            name,
            new HashSet<string>([composition], StringComparer.Ordinal),
            new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            () => throw new InvalidOperationException($"{name} is not a page; its address is never asked for."),
            alias => stored.GetValueOrDefault(alias));
    }

    private sealed class FakeTree : IPublishedTree
    {
        private readonly List<PublishedItem> _roots = [];
        private readonly Dictionary<Guid, List<PublishedItem>> _children = [];

        public FakeTree Root(PublishedItem item)
        {
            _roots.Add(item);
            return this;
        }

        public FakeTree Child(Guid parent, PublishedItem item)
        {
            if (!_children.TryGetValue(parent, out var list))
            {
                _children[parent] = list = [];
            }

            list.Add(item);
            return this;
        }

        public IEnumerable<PublishedItem> Roots() => _roots;

        public IEnumerable<PublishedItem> Children(Guid key) => _children.GetValueOrDefault(key) ?? [];
    }
}
