using Microsoft.AspNetCore.Html;
using UmbracoSample.Components.Offices;

namespace UmbracoSample.Components.People;

/// <summary>Schema aliases for people (docs/components/people.md).</summary>
public static class PeopleFields
{
    public const string FolderAlias = "peopleFolder";
    public const string PersonAlias = "person";
    public const string LeadershipAlias = "leadership";
    public const string GroupAlias = "peopleGroup";

    /// <summary>Profile photos are requested at this width: twice the widest profile.</summary>
    public const int PhotoWidth = 480;
}

/// <summary>
/// A person as a bio page and profile cards show them, built only from their published fields. Offices are resolved
/// for the bio page only; on cards and bylines the list is empty.
/// </summary>
public sealed record PersonModel(
    int Id,
    Guid Key,
    string Name,
    string Url,
    string JobTitle,
    ImageModel? Photo,
    string ShortBio,
    IHtmlContent? FullBio,
    LinkModel? Email,
    LinkModel? Phone,
    IReadOnlyList<OfficeModel> Offices);

/// <summary>One named group of people on a leadership page, in the editor's order.</summary>
public sealed record PeopleGroupModel(string Label, IReadOnlyList<PersonModel> People);

/// <summary>A leadership page: its groups, as tabs when there are two or more (docs/components/leadership.md).</summary>
public sealed record LeadershipModel(Guid PageKey, string? Intro, IReadOnlyList<PeopleGroupModel> Groups)
{
    public bool AsTabs => Groups.Count > 1;

    /// <summary>A group's panel id, stable while the page exists, so a link to <c>#id</c> opens that tab.</summary>
    public string PanelId(int index) => $"tab-{PageKey.ToString("N")[..8]}-{index + 1}";
}
