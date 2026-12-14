using CsCheck;
using Shouldly;
using UmbracoSample.Domain.Governance;
using static UmbracoSample.Domain.Tests.Governance.TestTrees;

namespace UmbracoSample.Domain.Tests.Governance;

public sealed class InheritanceTests
{
    // Properties over generated trees (FR-002 to FR-004)

    [Fact]
    public void The_effective_owner_is_the_nearest_setters_on_the_path_the_page_included() =>
        Forest.Sample(nodes =>
        {
            var resolved = Inheritance.Resolve(nodes).ToDictionary(node => node.Node.Key);

            foreach (var node in nodes)
            {
                var setter = NearestSetter(nodes, node, candidate => candidate.Owner is not null);
                var owner = resolved[node.Key].Owner;

                if (setter is null)
                {
                    owner.ShouldBeNull();
                }
                else
                {
                    owner.ShouldNotBeNull();
                    owner.Value.ShouldBe(setter.Owner!.Value);
                    owner.Source.ShouldBe(new NodeRef(setter.Key, setter.Name));
                }
            }
        });

    [Fact]
    public void The_effective_cycle_is_the_nearest_setters_on_the_path_or_the_default() =>
        Forest.Sample(nodes =>
        {
            var resolved = Inheritance.Resolve(nodes).ToDictionary(node => node.Node.Key);

            foreach (var node in nodes)
            {
                var setter = NearestSetter(nodes, node, candidate => candidate.Cycle is not null);
                var cycle = resolved[node.Key].Cycle;

                if (setter is null)
                {
                    cycle.Value.ShouldBe(ReviewCycle.Default);
                    cycle.Source.ShouldBeNull("no setter gives the default cycle, with \"default\" as its source");
                }
                else
                {
                    cycle.Value.ShouldBe(setter.Cycle!.Value);
                    cycle.Source.ShouldBe(new NodeRef(setter.Key, setter.Name));
                }
            }
        });

    [Fact]
    public void Every_node_belongs_to_its_root_and_the_section_under_it() =>
        Forest.Sample(nodes =>
        {
            var resolved = Inheritance.Resolve(nodes).ToDictionary(node => node.Node.Key);

            foreach (var node in nodes)
            {
                var path = PathToRoot(nodes, node);
                var root = path[^1];
                var section = path.Count == 1 ? root : path[^2];

                resolved[node.Key].Site.ShouldBe(new NodeRef(root.Key, root.Name));
                resolved[node.Key].Section.ShouldBe(new NodeRef(section.Key, section.Name));
            }
        });

    [Fact]
    public void Every_node_is_resolved_once_in_the_order_given() =>
        Forest.Sample(nodes => Inheritance.Resolve(nodes).Select(node => node.Node).ShouldBe(nodes));

    // Examples

    [Fact]
    public void A_sections_owner_and_cycle_apply_to_every_page_beneath_it()
    {
        var owner = Owner("10");
        var nodes = new[]
        {
            Page(0, null),
            Page(1, 0, owner, Cycle(6), name: "Services"),
            Page(2, 1),
            Page(3, 2),
        };

        var resolved = Inheritance.Resolve(nodes);

        foreach (var node in resolved.Skip(1))
        {
            node.Owner.ShouldBe(new Inherited<OwnerId>(owner, new NodeRef(Key(1), "Services")));
            node.Cycle.ShouldBe(new Inherited<ReviewCycle>(Cycle(6), new NodeRef(Key(1), "Services")));
        }
    }

    [Fact]
    public void A_page_that_sets_its_own_owner_keeps_it_and_passes_it_down()
    {
        var nodes = new[]
        {
            Page(0, null, Owner("1")),
            Page(1, 0, Owner("2")),
            Page(2, 1, Owner("3"), name: "Own"),
            Page(3, 2),
        };

        var resolved = Inheritance.Resolve(nodes);

        resolved[2].Owner!.Value.ShouldBe(Owner("3"));
        resolved[2].Owner!.Source.ShouldBe(new NodeRef(Key(2), "Own"));
        resolved[3].Owner!.Value.ShouldBe(Owner("3"));
        resolved[3].Owner!.Source.ShouldBe(new NodeRef(Key(2), "Own"));
    }

    [Fact]
    public void A_folder_passes_its_owner_and_cycle_to_the_pages_in_it_and_is_their_section()
    {
        // US1 scenario 8: the People folder's owner applies to person pages, and the folder is their section.
        var nodes = new[]
        {
            Page(0, null, Owner("1"), name: "Home"),
            Folder(1, 0, Owner("2"), Cycle(24), name: "People"),
            Page(2, 1, name: "A person"),
        };

        var person = Inheritance.Resolve(nodes)[2];

        person.Owner!.Value.ShouldBe(Owner("2"));
        person.Owner.Source.ShouldBe(new NodeRef(Key(1), "People"));
        person.Cycle.Value.ShouldBe(Cycle(24));
        person.Section.ShouldBe(new NodeRef(Key(1), "People"));
        person.Site.ShouldBe(new NodeRef(Key(0), "Home"));
    }

    [Fact]
    public void A_node_that_is_neither_page_nor_folder_passes_values_down_unchanged()
    {
        // Research R5: anything else passes the inherited values to its children and never sets them, even if it holds one.
        var nodes = new[]
        {
            Page(0, null, Owner("1"), Cycle(3), name: "Home"),
            Other(1, 0, Owner("9"), Cycle(24)),
            Page(2, 1),
        };

        var page = Inheritance.Resolve(nodes)[2];

        page.Owner!.Value.ShouldBe(Owner("1"));
        page.Owner.Source.ShouldBe(new NodeRef(Key(0), "Home"));
        page.Cycle.Value.ShouldBe(Cycle(3));
    }

    [Fact]
    public void With_no_setter_a_page_has_no_owner_and_the_default_cycle()
    {
        var page = Inheritance.Resolve([Page(0, null), Page(1, 0)])[1];

        page.Owner.ShouldBeNull();
        page.Cycle.ShouldBe(new Inherited<ReviewCycle>(ReviewCycle.Default, null));
    }

    [Fact]
    public void The_home_page_is_its_own_section()
    {
        var home = Inheritance.Resolve([Page(0, null, name: "Home")])[0];

        home.Section.ShouldBe(new NodeRef(Key(0), "Home"));
        home.Site.ShouldBe(new NodeRef(Key(0), "Home"));
    }

    [Fact]
    public void An_owner_on_one_site_never_applies_to_another()
    {
        var resolved = Inheritance.Resolve([Page(0, null, Owner("1")), Page(1, 0), Page(2, null), Page(3, 2)]);

        resolved[1].Owner!.Value.ShouldBe(Owner("1"));
        resolved[3].Owner.ShouldBeNull();
        resolved[3].Site.Key.ShouldBe(Key(2));
    }

    [Fact]
    public void A_moved_page_takes_its_values_from_its_new_place()
    {
        // US1 scenario 6: nothing is stored per page, so the next walk works it out from where the page now sits.
        GovernanceNode[] Tree(int parentOfMoved) =>
        [
            Page(0, null),
            Page(1, 0, Owner("1"), Cycle(3)),
            Page(2, 0, Owner("2"), Cycle(24)),
            Page(3, parentOfMoved),
        ];

        var before = Inheritance.Resolve(Tree(1))[3];
        var after = Inheritance.Resolve(Tree(2))[3];

        (before.Owner!.Value, before.Cycle.Value, before.Section.Key).ShouldBe((Owner("1"), Cycle(3), Key(1)));
        (after.Owner!.Value, after.Cycle.Value, after.Section.Key).ShouldBe((Owner("2"), Cycle(24), Key(2)));
    }

    // Input contract

    [Fact]
    public void A_child_before_its_parent_is_refused() =>
        Should.Throw<ArgumentException>(() => Inheritance.Resolve([Page(1, 0), Page(0, null)]).ToList())
            .Message.ShouldContain(Key(1).ToString());

    [Fact]
    public void A_parent_missing_from_the_walk_is_refused() =>
        Should.Throw<ArgumentException>(() => Inheritance.Resolve([Page(0, null), Page(2, 7)]).ToList());

    [Fact]
    public void A_key_seen_twice_is_refused() =>
        Should.Throw<ArgumentException>(() => Inheritance.Resolve([Page(0, null), Page(0, null)]))
            .Message.ShouldContain("more than once");

    [Fact]
    public void A_cycle_that_was_never_parsed_is_refused() =>
        // A reader that built a node with the default instance would otherwise pass a wrong cycle down unseen.
        Should.Throw<ArgumentException>(() => Inheritance.Resolve([Page(0, null, cycle: default(ReviewCycle))]))
            .Message.ShouldContain("one of the four cycles");

    [Fact]
    public void An_owner_id_that_was_never_parsed_is_refused() =>
        Should.Throw<ArgumentException>(() => Inheritance.Resolve([Page(0, null), Other(1, 0, owner: default(OwnerId))]))
            .Message.ShouldContain("TryParse");

    [Fact]
    public void No_list_at_all_is_refused() =>
        Should.Throw<ArgumentNullException>(() => Inheritance.Resolve(null!));

    [Fact]
    public void A_node_that_is_its_own_parent_is_refused() =>
        Should.Throw<ArgumentException>(() => Inheritance.Resolve([Page(0, 0)]).ToList());

    [Fact]
    public void No_nodes_give_no_results() => Inheritance.Resolve([]).ShouldBeEmpty();

    /// <summary>The oracle: walk up from the node to the root and take the first page or folder that sets the value.</summary>
    private static GovernanceNode? NearestSetter(List<GovernanceNode> nodes, GovernanceNode node, Func<GovernanceNode, bool> sets) =>
        PathToRoot(nodes, node).FirstOrDefault(candidate => candidate.Kind is NodeKind.Page or NodeKind.Folder && sets(candidate));

    /// <summary>The node, its parent, and so on up to its root.</summary>
    private static List<GovernanceNode> PathToRoot(List<GovernanceNode> nodes, GovernanceNode node)
    {
        var path = new List<GovernanceNode> { node };
        while (path[^1].ParentKey is { } parent)
        {
            path.Add(nodes.Single(candidate => candidate.Key == parent));
        }

        return path;
    }
}
