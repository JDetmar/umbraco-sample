using System.Text.Json;
using System.Xml.Linq;
using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// Aspire 17 builds through the pinned Aspire CLI local tool (ADR 0012, ES-013). The AppHost points at that tool's
/// package by version, so the hosting packages, the tool manifest and the AppHost's CLI version must agree. The AppHost
/// is a plain Microsoft.NET.Sdk project with an Aspire.Hosting.AppHost reference, not the obsolete Aspire SDK (ADR 0028).
/// </summary>
public sealed class AspireVersionPolicyTests
{
    [Fact]
    public void Aspire_cli_tool_and_packages_share_one_version_on_the_plain_sdk()
    {
        var root = RepositoryRoot.Find().FullName;

        using var tools = JsonDocument.Parse(File.ReadAllText(Path.Join(root, ".config", "dotnet-tools.json")));
        var cliTool = tools.RootElement.GetProperty("tools").GetProperty("aspire.cli");
        var toolVersion = cliTool.GetProperty("version").GetString();
        cliTool.GetProperty("rollForward").GetBoolean().ShouldBeFalse("ES-013: the Aspire CLI tool does not roll forward.");

        var appHost = XDocument.Load(Path.Join(root, "src", "UmbracoSample.AppHost", "UmbracoSample.AppHost.csproj"));
        var sdk = appHost.Root!.Attribute("Sdk")!.Value;
        var cliVersion = appHost.Descendants("AspireCliVersion").Single().Value;

        var references = appHost.Descendants("PackageReference").Select(r => r.Attribute("Include")!.Value).ToList();

        using var global = JsonDocument.Parse(File.ReadAllText(Path.Join(root, "global.json")));

        var packages = XDocument.Load(Path.Join(root, "Directory.Packages.props"))
            .Descendants("PackageVersion")
            .Where(p => p.Attribute("Include")!.Value.StartsWith("Aspire.", StringComparison.Ordinal))
            .Select(p => (Name: p.Attribute("Include")!.Value, Version: p.Attribute("Version")!.Value))
            .ToList();

        toolVersion.ShouldNotBeNullOrEmpty();
        cliVersion.ShouldBe(toolVersion, "AspireCliVersion in the AppHost must match the aspire.cli tool version.");
        sdk.ShouldBe("Microsoft.NET.Sdk", "ASPIRE012: the Aspire.AppHost.Sdk is obsolete (ADR 0028).");
        references.ShouldContain("Aspire.Hosting.AppHost", "The AppHost references Aspire.Hosting.AppHost explicitly (ADR 0028).");
        global.RootElement.TryGetProperty("msbuild-sdks", out _).ShouldBeFalse("global.json pins no Aspire SDK once the AppHost uses Microsoft.NET.Sdk (ADR 0028).");
        packages.ShouldNotBeEmpty();
        packages.Where(p => p.Version != toolVersion).ShouldBeEmpty("Every Aspire.* package version must match the Aspire CLI version.");
    }
}
