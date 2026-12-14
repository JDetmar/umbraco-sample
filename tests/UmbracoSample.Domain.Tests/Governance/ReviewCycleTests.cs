using CsCheck;
using Shouldly;
using UmbracoSample.Domain.Governance;

namespace UmbracoSample.Domain.Tests.Governance;

public sealed class ReviewCycleTests
{
    [Theory]
    [InlineData("3 months", 3)]
    [InlineData("6 months", 6)]
    [InlineData("12 months", 12)]
    [InlineData("24 months", 24)]
    public void Each_dropdown_item_parses_to_its_months(string stored, int months)
    {
        ReviewCycle.TryParse(stored, out var cycle).ShouldBeTrue();
        cycle.Months.ShouldBe(months);
        cycle.ToString().ShouldBe(stored);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("12")]
    [InlineData("12 Months")]
    [InlineData(" 12 months")]
    [InlineData("12 months ")]
    [InlineData("1 months")]
    [InlineData("36 months")]
    [InlineData("12 month")]
    [InlineData("[\"12 months\"]")]
    public void Anything_else_is_not_a_cycle(string? stored)
    {
        // A value that is not one of the four items, such as one left behind when an item is removed, counts as not set,
        // so the page inherits its cycle (data-model.md, "Data types").
        ReviewCycle.TryParse(stored, out var cycle).ShouldBeFalse();
        cycle.ShouldBe(default);
    }

    [Fact]
    public void Only_the_four_items_parse() =>
        Gen.String.Sample(text =>
            ReviewCycle.TryParse(text, out _).ShouldBe(text is "3 months" or "6 months" or "12 months" or "24 months"));

    [Fact]
    public void The_default_is_12_months() => ReviewCycle.Default.Months.ShouldBe(12);

    [Fact]
    public void There_are_exactly_four_cycles() =>
        ReviewCycle.All.Select(cycle => cycle.Months).ShouldBe([3, 6, 12, 24]);

    [Fact]
    public void Every_cycle_round_trips_through_its_stored_item()
    {
        foreach (var cycle in ReviewCycle.All)
        {
            ReviewCycle.TryParse(cycle.ToString(), out var parsed).ShouldBeTrue();
            parsed.ShouldBe(cycle);
        }
    }

    [Fact]
    public void A_default_instance_is_not_a_cycle_a_caller_can_mistake_for_one() =>
        // The struct's zero value is never one of the four cycles, so code that forgets to parse cannot pass it off as one.
        ReviewCycle.All.ShouldNotContain(default(ReviewCycle));
}
