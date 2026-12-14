using System.Globalization;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Services;
using UmbracoSample.Domain.Governance;

namespace UmbracoSample.Governance;

/// <summary>
/// The back-office users named as owners (research R7). Nothing new about a person is stored: an owner is a reference to
/// a user Umbraco already keeps, loaded here by id in one call.
/// </summary>
public sealed class OwnerDirectory(IUserService users)
{
    /// <summary>The users behind <paramref name="ids"/>, one owner per distinct id, in one batch load.</summary>
    public IReadOnlyDictionary<OwnerId, Owner> Load(IEnumerable<OwnerId> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var wanted = ids.Distinct().ToList();
        var userIds = UserIds(wanted);
        var found = userIds.Length == 0 ? [] : users.GetUsersById(userIds).Select(user => new User(user.Id, user.Name, user.UserState));
        return From(wanted, found);
    }

    /// <summary>A back-office user, as far as governance needs one.</summary>
    public sealed record User(int Id, string? Name, UserState State);

    /// <summary>
    /// An owner per id: a user that is not disabled is an active owner; a disabled user, a deleted one or an id that is
    /// no user id is an inactive one, which counts as no owner (FR-005).
    /// </summary>
    public static IReadOnlyDictionary<OwnerId, Owner> From(IEnumerable<OwnerId> ids, IEnumerable<User> found)
    {
        var byId = found.ToDictionary(user => user.Id);
        return ids.Distinct().ToDictionary(
            id => id,
            id => UserId(id) is { } userId && byId.TryGetValue(userId, out var user)
                ? new Owner(id, user.Name, user.State != UserState.Disabled)
                : new Owner(id, name: null, active: false));
    }

    /// <summary>The distinct user ids among <paramref name="ids"/>; the user picker stores an integer id.</summary>
    public static int[] UserIds(IEnumerable<OwnerId> ids) =>
        [.. ids.Select(UserId).OfType<int>().Distinct()];

    private static int? UserId(OwnerId id) =>
        int.TryParse(id.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var userId) ? userId : null;
}
