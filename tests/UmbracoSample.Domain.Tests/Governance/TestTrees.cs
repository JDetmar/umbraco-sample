using CsCheck;
using UmbracoSample.Domain.Governance;

namespace UmbracoSample.Domain.Tests.Governance;

/// <summary>Builds governance trees for the tests: by hand for examples, and generated for properties.</summary>
internal static class TestTrees
{
    public static readonly DateOnly Created = new(2025, 6, 1);

    public static readonly OwnerId[] OwnerIds = [.. Enumerable.Range(1, 5).Select(id => Owner(id.ToString(System.Globalization.CultureInfo.InvariantCulture)))];

    /// <summary>
    /// A generated forest in tree order (every parent before its children): one to forty nodes, a few roots, every kind,
    /// and owners and cycles set on some nodes, unset on most.
    /// </summary>
    public static readonly Gen<List<GovernanceNode>> Forest =
        Gen.Int[1, 40].SelectMany(count =>
            Gen.Select(Gen.Int[0, int.MaxValue], Gen.Int[0, 9], Gen.Enum<NodeKind>(), Gen.Int[0, 9], Gen.Int[0, 7], Gen.Int[0, 600])
                .Array[count]
                .Select(specs =>
                {
                    var nodes = new List<GovernanceNode>(count);
                    for (var i = 0; i < specs.Length; i++)
                    {
                        var (parent, root, kind, owner, cycle, reviewed) = specs[i];
                        nodes.Add(new GovernanceNode(
                            Key(i),
                            i == 0 || root == 0 ? null : nodes[parent % i].Key,
                            $"Node {i}",
                            kind,
                            Created,
                            kind == NodeKind.Page ? $"https://site.test/{i}/" : null,
                            owner < OwnerIds.Length ? OwnerIds[owner] : null,
                            cycle < ReviewCycle.All.Count ? ReviewCycle.All[cycle] : null,
                            kind == NodeKind.Page && reviewed < 400 ? Created.AddDays(reviewed) : null));
                    }

                    return nodes;
                }));

    public static Guid Key(int index) => new(index, 0, 0, new byte[8]);

    public static OwnerId Owner(string id) => OwnerId.TryParse(id, out var owner) ? owner : throw new ArgumentException(id);

    public static ReviewCycle Cycle(int months) => ReviewCycle.All.Single(cycle => cycle.Months == months);

    public static GovernanceNode Page(int index, int? parent, OwnerId? owner = null, ReviewCycle? cycle = null, DateOnly? lastReviewed = null, string? name = null) =>
        new(Key(index), parent is { } p ? Key(p) : null, name ?? $"Page {index}", NodeKind.Page, Created, $"https://site.test/{index}/", owner, cycle, lastReviewed);

    public static GovernanceNode Folder(int index, int? parent, OwnerId? owner = null, ReviewCycle? cycle = null, string? name = null) =>
        new(Key(index), parent is { } p ? Key(p) : null, name ?? $"Folder {index}", NodeKind.Folder, Created, null, owner, cycle, null);

    public static GovernanceNode Other(int index, int? parent, OwnerId? owner = null, ReviewCycle? cycle = null) =>
        new(Key(index), parent is { } p ? Key(p) : null, $"Other {index}", NodeKind.Other, Created, null, owner, cycle, null);
}
