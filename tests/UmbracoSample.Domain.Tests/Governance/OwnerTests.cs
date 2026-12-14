using CsCheck;
using Shouldly;
using UmbracoSample.Domain.Governance;

namespace UmbracoSample.Domain.Tests.Governance;

public sealed class OwnerTests
{
    [Theory]
    [InlineData("Ada Example")]
    [InlineData("A")]
    [InlineData("Ünïcødé Name")]
    public void A_name_is_shown_as_it_is(string name) =>
        new Owner(Id("42"), name, active: true).DisplayName.ShouldBe(name);

    [Theory]
    [InlineData("ada@example.test")]
    [InlineData("@")]
    [InlineData("Ada (ada@example.test)")]
    public void A_name_that_holds_an_at_sign_is_shown_as_the_user_id(string name) =>
        // Umbraco lets an administrator type an email address as a user's name; the summary and list never show one (FR-017).
        new Owner(Id("42"), name, active: true).DisplayName.ShouldBe("User 42");

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_name_is_shown_as_the_user_id(string name) =>
        new Owner(Id("7"), name, active: false).DisplayName.ShouldBe("User 7");

    [Fact]
    public void A_display_name_never_holds_an_at_sign() =>
        Gen.Select(Gen.String, Gen.Int[1, int.MaxValue]).Sample((name, id) =>
            new Owner(Id(id.ToString(System.Globalization.CultureInfo.InvariantCulture)), name, active: true).DisplayName.ShouldNotContain('@'));

    [Fact]
    public void An_owner_keeps_no_name_but_its_display_name() =>
        // Nothing that reads an owner can reach the name as typed, so an email address cannot leak through a row (FR-017).
        typeof(Owner).GetProperties().Select(property => property.Name).ShouldBe(["Id", "DisplayName", "Active"], ignoreOrder: true);

    [Fact]
    public void An_owner_with_an_id_that_was_never_parsed_is_refused() =>
        Should.Throw<ArgumentException>(() => new Owner(default, "Ada", active: true));

    [Fact]
    public void A_missing_name_is_shown_as_the_user_id() =>
        new Owner(Id("8"), null, active: true).DisplayName.ShouldBe("User 8");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void A_blank_owner_id_is_no_owner(string? stored) =>
        OwnerId.TryParse(stored, out _).ShouldBeFalse();

    [Theory]
    [InlineData("42", "42")]
    [InlineData(" 42 ", "42")]
    [InlineData("1e8f2a4c-6d1b-4b4f-9f2e-3a5c7d9b1e20", "1e8f2a4c-6d1b-4b4f-9f2e-3a5c7d9b1e20")]
    public void A_stored_owner_id_is_kept_trimmed(string stored, string expected)
    {
        OwnerId.TryParse(stored, out var id).ShouldBeTrue();
        id.Value.ShouldBe(expected);
        id.ToString().ShouldBe(expected);
    }

    [Fact]
    public void An_id_with_an_at_sign_is_refused() =>
        // A display name falls back to the id, so an id must never carry an email address into the summary or list.
        OwnerId.TryParse("ada@example.test", out _).ShouldBeFalse();

    private static OwnerId Id(string value) => OwnerId.TryParse(value, out var id) ? id : throw new ArgumentException(value);
}
