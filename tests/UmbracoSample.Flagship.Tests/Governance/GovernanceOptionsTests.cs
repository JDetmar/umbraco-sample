using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Shouldly;
using UmbracoSample.Governance;

namespace UmbracoSample.Flagship.Tests.Governance;

/// <summary>
/// The governance start date (research R9): unset or empty is a decision not yet made, which the summary reports; a value
/// that is not an ISO date is a typing mistake, which stops the site at start-up.
/// </summary>
public sealed class GovernanceOptionsTests
{
    [Fact]
    public void An_iso_date_is_the_start() =>
        Options(("Governance:StartDate", "2026-12-01")).Start.ShouldBe(new DateOnly(2026, 12, 1));

    [Fact]
    public void An_unset_start_date_is_no_start() => Options().Start.ShouldBeNull();

    [Fact]
    public void An_empty_start_date_is_no_start() => Options(("Governance:StartDate", string.Empty)).Start.ShouldBeNull();

    [Theory]
    [InlineData("01/12/2026")]
    [InlineData("2026-13-01")]
    [InlineData("2026-02-30")]
    [InlineData("2026-12-01T00:00:00Z")]
    [InlineData("2026-1-1")]
    [InlineData(" 2026-12-01")]
    [InlineData("   ")]
    [InlineData("tomorrow")]
    public void A_start_date_that_is_not_an_iso_date_is_refused(string value) =>
        Should.Throw<OptionsValidationException>(() => Options(("Governance:StartDate", value)))
            .Message.ShouldContain($"Governance:StartDate is '{value}'");

    [Fact]
    public async Task A_host_with_a_malformed_start_date_does_not_start()
    {
        // The same registration the site uses, in a minimal host: ValidateOnStart runs when the host starts.
        using var host = Host(("Governance:StartDate", "2026-31-12"));

        var failure = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
        failure.Message.ShouldContain("Governance:StartDate is '2026-31-12'");
    }

    [Fact]
    public async Task A_host_with_no_start_date_starts()
    {
        using var host = Host();

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    private static IHost Host(params (string Key, string Value)[] settings)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(settings.Select(setting => new KeyValuePair<string, string?>(setting.Key, setting.Value)));
        builder.Services.AddGovernanceOptions(builder.Configuration);
        return builder.Build();
    }

    private static GovernanceOptions Options(params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting => new KeyValuePair<string, string?>(setting.Key, setting.Value)))
            .Build();
        using var services = new ServiceCollection().AddGovernanceOptions(configuration).BuildServiceProvider();
        return services.GetRequiredService<IOptions<GovernanceOptions>>().Value;
    }
}
