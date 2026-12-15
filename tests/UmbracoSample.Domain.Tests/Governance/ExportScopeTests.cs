using CsCheck;
using Shouldly;
using UmbracoSample.Domain.Governance;
using static UmbracoSample.Domain.Tests.Governance.TestTrees;

namespace UmbracoSample.Domain.Tests.Governance;

/// <summary>
/// Which rows a user may download (data-model.md, "Export scope"; FR-016, spec US4 scenario 5): the pages at or under one
/// of the user's start nodes, or every page when a start node is the content root. Values are still inherited from above
/// a start node; only the rows are limited.
/// </summary>
public sealed class ExportScopeTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly DateOnly Start = new(2026, 1, 1);

    [Fact]
    public void The_content_root_gives_every_row_in_tree_order() =>
        Forest.Sample(nodes =>
        {
            var rows = Evaluate(nodes).Rows;

            ExportScope.AllSites.Select(nodes, rows).ShouldBe(rows);
        });

    [Fact]
    public void Start_nodes_give_exactly_the_rows_at_or_under_one_of_them_in_tree_order() =>
        Forest.SelectMany(nodes => Gen.Int[0, nodes.Count - 1].Array[0, 4].Select(picks => (nodes, picks))).Sample(sample =>
        {
            var (nodes, picks) = sample;
            var starts = picks.Select(pick => nodes[pick].Key).ToHashSet();
            var rows = Evaluate(nodes).Rows;

            var selected = ExportScope.Under(starts).Select(nodes, rows);

            selected.ShouldBe(rows.Where(row => PathOf(nodes, row.Key).Any(starts.Contains)));
        });

    [Fact]
    public void No_start_node_gives_no_rows() =>
        Forest.Sample(nodes => ExportScope.Under([]).Select(nodes, Evaluate(nodes).Rows).ShouldBeEmpty());

    [Fact]
    public void A_start_node_on_one_site_gives_none_of_another_s()
    {
        // Two sites, as on the multi-site host: an editor whose start node is site A's root sees only site A.
        List<GovernanceNode> nodes = [Page(1, null), Page(2, 1), Page(3, null), Page(4, 3)];
        var rows = Evaluate(nodes).Rows;

        ExportScope.Under([Key(1)]).Select(nodes, rows).Select(row => row.Key).ShouldBe([Key(1), Key(2)]);
        ExportScope.Under([Key(1), Key(3)]).Select(nodes, rows).Count.ShouldBe(4);
    }

    [Fact]
    public void A_start_node_below_the_owner_s_page_keeps_the_inherited_owner()
    {
        List<GovernanceNode> nodes = [Page(1, null, owner: Owner("1")), Folder(2, 1), Page(3, 2), Page(4, 1)];
        var rows = Evaluate(nodes).Rows;

        var row = ExportScope.Under([Key(2)]).Select(nodes, rows).ShouldHaveSingleItem();

        row.Key.ShouldBe(Key(3));
        row.Owner.ShouldNotBeNull().Id.ShouldBe(Owner("1"));
        row.OwnerSetOn.ShouldBe(new NodeRef(Key(1), "Page 1"));
    }

    [Fact]
    public void A_start_node_that_is_not_in_the_published_tree_gives_no_rows()
    {
        List<GovernanceNode> nodes = [Page(1, null), Page(2, 1)];

        ExportScope.Under([Key(99)]).Select(nodes, Evaluate(nodes).Rows).ShouldBeEmpty();
    }

    private static List<Guid> PathOf(List<GovernanceNode> nodes, Guid key)
    {
        var byKey = nodes.ToDictionary(node => node.Key);
        var path = new List<Guid>();
        for (Guid? at = key; at is { } current; at = byKey[current].ParentKey)
        {
            path.Add(current);
        }

        return path;
    }

    private static GovernanceResult Evaluate(List<GovernanceNode> nodes) =>
        GovernanceEvaluation.Evaluate(nodes, OwnerIds.ToDictionary(id => id, id => new Owner(id, $"Owner {id}", active: true)), Start, Today);
}
