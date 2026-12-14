using Shouldly;
using UmbracoSample.Domain.Governance;
using UmbracoSample.Governance;

namespace UmbracoSample.Flagship.Tests.Governance;

/// <summary>
/// The warning on publishing a page with no active owner (FR-020, research R10): the effective owner is the page's own,
/// else the nearest page or folder above it that sets one; the message names at most five pages and counts the rest.
/// Whether the owner is active is the owner directory's rule (<see cref="OwnerDirectoryTests"/>).
/// </summary>
public sealed class MissingOwnerWarningTests
{
    [Fact]
    public void The_page_s_own_owner_wins() =>
        MissingOwnerWarning.EffectiveOwner(Path((NodeKind.Page, "1"), (NodeKind.Page, "2"), (NodeKind.Page, "3"))).ShouldBe(Id("3"));

    [Fact]
    public void Without_its_own_the_nearest_ancestor_s_owner_applies() =>
        MissingOwnerWarning.EffectiveOwner(Path((NodeKind.Page, "1"), (NodeKind.Page, "2"), (NodeKind.Page, null))).ShouldBe(Id("2"));

    [Fact]
    public void A_folder_passes_its_owner_down() =>
        MissingOwnerWarning.EffectiveOwner(Path((NodeKind.Page, "1"), (NodeKind.Folder, "4"), (NodeKind.Page, null))).ShouldBe(Id("4"));

    [Fact]
    public void An_item_that_is_not_governed_passes_its_parent_s_owner_through() =>
        MissingOwnerWarning.EffectiveOwner(Path((NodeKind.Page, "1"), (NodeKind.Other, null), (NodeKind.Page, null))).ShouldBe(Id("1"));

    [Fact]
    public void No_owner_on_the_path_is_no_owner() =>
        MissingOwnerWarning.EffectiveOwner(Path((NodeKind.Page, null), (NodeKind.Page, null))).ShouldBeNull();

    [Fact]
    public void No_page_without_an_owner_is_no_message() => MissingOwnerWarning.Message([]).ShouldBeNull();

    [Fact]
    public void One_page_is_named() =>
        MissingOwnerWarning.Message(["About"]).ShouldBe("About is published but has no active content owner. Set Content owner on the page, or on the section or folder above it.");

    [Fact]
    public void Several_pages_are_one_message_naming_at_most_five()
    {
        var message = MissingOwnerWarning.Message(["A", "B", "C", "D", "E", "F", "G"]);

        message.ShouldBe("A, B, C, D, E and 2 more are published but have no active content owner. Set Content owner on the page, or on the section or folder above it.");
    }

    [Fact]
    public void Five_pages_are_all_named() =>
        MissingOwnerWarning.Message(["A", "B", "C", "D", "E"]).ShouldStartWith("A, B, C, D, E are published");

    private static OwnerId Id(string value) => OwnerId.TryParse(value, out var id) ? id : throw new ArgumentException(value);

    private static List<GovernanceNode> Path(params (NodeKind Kind, string? Owner)[] path)
    {
        var nodes = new List<GovernanceNode>();
        foreach (var (kind, owner) in path)
        {
            nodes.Add(new GovernanceNode(Guid.NewGuid(), nodes.Count == 0 ? null : nodes[^1].Key, $"Node {nodes.Count}", kind, default, null, owner is null ? null : Id(owner), null, null));
        }

        return nodes;
    }
}
