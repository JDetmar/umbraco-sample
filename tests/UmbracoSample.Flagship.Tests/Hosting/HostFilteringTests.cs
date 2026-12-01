using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Shouldly;
using UmbracoSample.Hosting.Web;

namespace UmbracoSample.Flagship.Tests.Hosting;

/// <summary>A host that serves sites by hostname fails closed without host filtering outside Development (ADR 0024).</summary>
public sealed class HostFilteringTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("site-a.example.com;*")]
    [InlineData(" ; ")]
    public void Outside_development_missing_or_open_host_filtering_stops_startup(string? allowed) =>
        Should.Throw<InvalidOperationException>(() => HostFiltering.Require(Configuration(allowed), new Environment(Environments.Production)))
            .Message.ShouldContain("AllowedHosts");

    [Fact]
    public void Outside_development_a_list_of_hosts_is_accepted() =>
        HostFiltering.Require(Configuration("site-a.example.com;app.example.net"), new Environment(Environments.Production));

    [Fact]
    public void Development_needs_none() =>
        HostFiltering.Require(Configuration(null), new Environment(Environments.Development));

    private static IConfiguration Configuration(string? allowed) =>
        new ConfigurationBuilder().AddInMemoryCollection([new KeyValuePair<string, string?>("AllowedHosts", allowed)]).Build();

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "test";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
