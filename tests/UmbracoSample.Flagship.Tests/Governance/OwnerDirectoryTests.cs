using Shouldly;
using Umbraco.Cms.Core.Models.Membership;
using UmbracoSample.Domain.Governance;
using UmbracoSample.Governance;

namespace UmbracoSample.Flagship.Tests.Governance;

/// <summary>
/// Who counts as an owner (research R7, FR-005): a user that exists and is not disabled. Locked out, invited and
/// never-signed-in users still count, because each is a person who can be asked to review.
/// </summary>
public sealed class OwnerDirectoryTests
{
    [Theory]
    [InlineData(UserState.Active, true)]
    [InlineData(UserState.LockedOut, true)]
    [InlineData(UserState.Invited, true)]
    [InlineData(UserState.Inactive, true)]
    [InlineData(UserState.Disabled, false)]
    public void Only_a_disabled_user_is_not_an_active_owner(UserState state, bool active) =>
        OwnerDirectory.From([Id("7")], [new OwnerDirectory.User(7, "Ada", state)])[Id("7")].Active.ShouldBe(active);

    [Fact]
    public void A_deleted_user_is_an_inactive_owner_shown_by_id()
    {
        var owner = OwnerDirectory.From([Id("8")], [])[Id("8")];

        owner.Active.ShouldBeFalse();
        owner.DisplayName.ShouldBe("User 8");
    }

    [Fact]
    public void A_stored_id_that_is_not_a_user_id_is_an_inactive_owner() =>
        OwnerDirectory.From([Id("not-a-number")], [new OwnerDirectory.User(1, "Ada", UserState.Active)])[Id("not-a-number")].Active.ShouldBeFalse();

    [Fact]
    public void The_name_is_shown_and_an_email_address_never_is()
    {
        var owners = OwnerDirectory.From(
            [Id("1"), Id("2")],
            [new OwnerDirectory.User(1, "Ada Lovelace", UserState.Active), new OwnerDirectory.User(2, "ada@example.com", UserState.Active)]);

        owners[Id("1")].DisplayName.ShouldBe("Ada Lovelace");
        owners[Id("2")].DisplayName.ShouldBe("User 2");
    }

    [Fact]
    public void Every_id_asked_for_is_in_the_directory_and_no_other()
    {
        var owners = OwnerDirectory.From([Id("1"), Id("3")], [new OwnerDirectory.User(1, "Ada", UserState.Active), new OwnerDirectory.User(2, "Bo", UserState.Active)]);

        owners.Keys.ShouldBe([Id("1"), Id("3")], ignoreOrder: true);
    }

    [Fact]
    public void The_user_ids_to_load_are_the_distinct_numeric_ones() =>
        OwnerDirectory.UserIds([Id("1"), Id("1"), Id("-1"), Id("x")]).ShouldBe([1, -1], ignoreOrder: true);

    private static OwnerId Id(string value) => OwnerId.TryParse(value, out var id) ? id : throw new ArgumentException(value);
}
