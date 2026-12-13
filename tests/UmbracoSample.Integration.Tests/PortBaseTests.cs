using Aspire.Hosting.ApplicationModel;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// `make run PORT_BASE=...` (LocalPorts) only lets a second checkout run its own stack if the AppHost really gives each
/// site and the dashboard the ports of that base; the port layout itself is tested fast in Repository.Tests. A swapped
/// endpoint or a dashboard setting that no longer wins over the launch profile would put a stack on another checkout's
/// ports, so the app model is checked here without starting it. That the Aspire CLI keeps these settings under
/// `make run` is shown by running it, not here.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PortBaseTests
{
    // Any free base works; this one is far from the default stack's ports.
    private const int Base = 47300;

    [Fact]
    public async Task A_port_base_moves_both_sites_and_the_dashboard()
    {
        await using var builder = await CreateAsync([$"UMBRACO_SAMPLE_PORT_BASE={Base}"]);

        HttpPort(builder, "web").ShouldBe(Base);
        HttpPort(builder, "multisite").ShouldBe(Base + 1);
        builder.Configuration["ASPNETCORE_URLS"].ShouldBe($"https://localhost:{Base + 2};http://localhost:{Base + 3}");
        builder.Configuration["ASPIRE_DASHBOARD_OTLP_ENDPOINT_URL"].ShouldBe($"https://localhost:{Base + 4}");
        builder.Configuration["ASPIRE_RESOURCE_SERVICE_ENDPOINT_URL"].ShouldBe($"https://localhost:{Base + 5}");
    }

    [Fact]
    public async Task Without_a_port_base_the_launch_profiles_decide()
    {
        await using var builder = await CreateAsync([]);

        HttpPort(builder, "web").ShouldBe(43835, "The flagship's launch profile, as before.");
        HttpPort(builder, "multisite").ShouldBe(43836, "The multi-site host's launch profile, as before.");
        (builder.Configuration["ASPNETCORE_URLS"] ?? string.Empty).ShouldNotContain($":{Base + 2}");
    }

    [Fact]
    public async Task A_port_base_that_is_not_a_whole_number_stops_the_start()
    {
        var failure = await Should.ThrowAsync<ArgumentException>(() => CreateAsync(["UMBRACO_SAMPLE_PORT_BASE=44 000"]));

        failure.Message.ShouldContain("PORT_BASE must be a whole number");
    }

    private static int? HttpPort(IDistributedApplicationTestingBuilder builder, string resource) =>
        builder.Resources.Single(r => r.Name == resource).Annotations.OfType<EndpointAnnotation>().Single(e => e.Name == "http").Port;

    private static async Task<IDistributedApplicationTestingBuilder> CreateAsync(string[] arguments)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        return await DistributedApplicationTestingBuilder.CreateAsync<Projects.UmbracoSample_AppHost>(
            [.. arguments, "Parameters:umbraco-admin-password=unused-model-only"],
            deadline.Token);
    }
}
