using Microsoft.Extensions.Diagnostics.HealthChecks;
using Shouldly;
using UmbracoSample.Flagship.Health;
using uSync.Core;

namespace UmbracoSample.Flagship.Tests.Health;

public sealed class SchemaDriftEvaluationTests
{
    [Fact]
    public void Matching_schema_is_healthy()
    {
        var result = SchemaDriftHealthCheck.Evaluate([Report("ContentTypeHandler", ChangeType.NoChange, ChangeType.Hidden, ChangeType.Information)]);

        result.Status.ShouldBe(HealthStatus.Healthy);
    }

    [Theory]
    [InlineData(ChangeType.Create)]
    [InlineData(ChangeType.Update)]
    [InlineData(ChangeType.Delete)]
    [InlineData(ChangeType.WillChange)]
    [InlineData(ChangeType.Removed)]
    [InlineData(ChangeType.Mismatch)]
    [InlineData(ChangeType.ParentMissing)]
    public void Any_drifted_item_is_unhealthy_and_named(ChangeType change)
    {
        var result = SchemaDriftHealthCheck.Evaluate(
        [
            Report("DataTypeHandler", ChangeType.NoChange),
            Report("ContentTypeHandler", ChangeType.NoChange, change),
        ]);

        result.Status.ShouldBe(HealthStatus.Unhealthy);
        result.Data["items"].ShouldBeOfType<List<string>>().ShouldHaveSingleItem().ShouldBe("ContentTypeHandler:item1");
        result.Description.ShouldNotBeNull().ShouldEndWith(": ContentTypeHandler:item1.", Case.Sensitive, "the log line must name what to fix");
    }

    [Fact]
    public void A_long_drift_list_names_the_first_items_and_counts_the_rest()
    {
        var changes = Enumerable.Repeat(ChangeType.Update, SchemaDriftHealthCheck.NamedInDescription + 3).ToArray();

        var result = SchemaDriftHealthCheck.Evaluate([Report("DataTypeHandler", changes)]);

        var last = SchemaDriftHealthCheck.NamedInDescription - 1;
        result.Description.ShouldNotBeNull().ShouldContain("DataTypeHandler:item0, DataTypeHandler:item1,");
        result.Description.ShouldContain($"DataTypeHandler:item{last} and 3 more.");
        result.Description.ShouldNotContain($"DataTypeHandler:item{SchemaDriftHealthCheck.NamedInDescription}");
        result.Data["items"].ShouldBeOfType<List<string>>().Count.ShouldBe(SchemaDriftHealthCheck.NamedInDescription + 3);
    }

    [Fact]
    public void Exactly_the_named_limit_names_every_item_and_counts_none()
    {
        var changes = Enumerable.Repeat(ChangeType.Update, SchemaDriftHealthCheck.NamedInDescription).ToArray();

        var result = SchemaDriftHealthCheck.Evaluate([Report("DataTypeHandler", changes)]);

        result.Description.ShouldNotBeNull().ShouldEndWith($"DataTypeHandler:item{SchemaDriftHealthCheck.NamedInDescription - 1}.");
        result.Description.ShouldNotContain("more");
    }

    [Fact]
    public void A_url_like_name_is_withheld_from_the_log_line() =>
        SchemaDriftHealthCheck.Safe("WebhookHandler:https://hooks.example/T000/secret-token")
            .ShouldBe("WebhookHandler:(name withheld: looks like a URL)");

    [Fact]
    public void A_long_name_is_cut()
    {
        var name = "ContentTypeHandler:" + new string('a', 200);

        var safe = SchemaDriftHealthCheck.Safe(name);

        safe.Length.ShouldBe(SchemaDriftHealthCheck.NameLength + 1);
        safe.ShouldEndWith("…");
    }

    [Fact]
    public void A_short_plain_name_is_shown_as_is() =>
        SchemaDriftHealthCheck.Safe("ContentTypeHandler:siteSettings").ShouldBe("ContentTypeHandler:siteSettings");

    [Theory]
    [InlineData(ChangeType.Fail)]
    [InlineData(ChangeType.ImportFail)]
    public void A_failed_comparison_is_unhealthy(ChangeType change)
    {
        var result = SchemaDriftHealthCheck.Evaluate([Report("ContentTypeHandler", change)]);

        result.Status.ShouldBe(HealthStatus.Unhealthy);
        result.Description.ShouldNotBeNull().ShouldContain("could not be compared");
        result.Description.ShouldContain("ContentTypeHandler:item0");
    }

    [Fact]
    public void No_handlers_is_unhealthy_rather_than_vacuously_healthy()
    {
        var result = SchemaDriftHealthCheck.Evaluate([]);

        result.Status.ShouldBe(HealthStatus.Unhealthy);
    }

    [Fact]
    public void Every_change_type_is_classified_deliberately()
    {
        // A new uSync ChangeType must be placed on purpose, not fall through as "no drift".
        ChangeType[] notDrift = [ChangeType.NoChange, ChangeType.Hidden, ChangeType.Information, ChangeType.Clean, ChangeType.Export, ChangeType.Import, ChangeType.Rolledback];
        var classified = SchemaDriftHealthCheck.DriftChanges
            .Concat(SchemaDriftHealthCheck.FailedChanges)
            .Concat(notDrift)
            .ToHashSet();

        Enum.GetValues<ChangeType>().Where(change => !classified.Contains(change)).ShouldBeEmpty();
    }

    private static HandlerReport Report(string handler, params ChangeType[] changes) =>
        new(handler, [.. changes.Select((change, index) => new ItemReport($"item{index}", change))]);
}
