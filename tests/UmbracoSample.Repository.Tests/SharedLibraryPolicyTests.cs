using System.Xml.Linq;
using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// The shared libraries stay shared (ADR 0020, ES-018): none depends on a site host, and each takes only the packages
/// its job needs, so a second host can reuse them without inheriting this site.
/// </summary>
public sealed class SharedLibraryPolicyTests
{
    /// <summary>Each shared library and the only packages it may reference directly.</summary>
    public static TheoryData<string, string[]> SharedLibraries => new()
    {
        { "UmbracoSample.Domain", [] },
        {
            "UmbracoSample.ServiceDefaults",
            [
                "Microsoft.Extensions.Http.Resilience", "Azure.Identity", "Azure.Monitor.OpenTelemetry.Exporter", "OpenTelemetry.Exporter.OpenTelemetryProtocol",
                "OpenTelemetry.Extensions.Hosting", "OpenTelemetry.Instrumentation.AspNetCore", "OpenTelemetry.Instrumentation.Http", "OpenTelemetry.Instrumentation.Runtime",
            ]
        },
        { "UmbracoSample.Security", [] },
        { "UmbracoSample.Components", ["Umbraco.Cms.Web.Common"] },
        { "UmbracoSample.Views", ["Umbraco.Cms.Web.Common"] },
        { "UmbracoSample.Governance", ["Umbraco.Cms.Web.Common"] },
        {
            "UmbracoSample.Hosting",
            ["Umbraco.Cms", "uSync", "Umbraco.StorageProviders.AzureBlob", "Azure.Extensions.AspNetCore.DataProtection.Blobs", "Azure.Extensions.AspNetCore.DataProtection.Keys"]
        },
    };

    [Theory]
    [MemberData(nameof(SharedLibraries))]
    public void A_shared_library_references_no_host_and_only_its_own_packages(string library, string[] allowedPackages)
    {
        var project = Project(library);

        var shared = SharedLibraries.Select(row => row.Data.Item1).ToHashSet(StringComparer.Ordinal);
        project.Descendants("ProjectReference").Select(reference => Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value.Replace('\\', '/')))
            .ShouldAllBe(name => shared.Contains(name),
                $"{library} may reference only other shared libraries, never a host such as UmbracoSample.Flagship.");
        project.Descendants("PackageReference").Select(reference => (string)reference.Attribute("Include")!)
            .ShouldBeSubsetOf(allowedPackages, $"{library} takes a new package only with a reason in the pull request (ES-015).");
    }

    [Fact]
    public void A_host_references_no_other_host()
    {
        // Each host is a site of its own (ADR 0020, ADR 0024): what two hosts share lives in a shared library, never in
        // one host that the other references. A host is a project under src with a Program.cs, apart from the AppHost.
        var hosts = Directory.EnumerateDirectories(Path.Join(RepositoryRoot.Find().FullName, "src"), "UmbracoSample.*")
            .Where(folder => File.Exists(Path.Join(folder, "Program.cs")))
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(name => name != "UmbracoSample.AppHost")
            .ToList();
        hosts.ShouldContain("UmbracoSample.Flagship");
        hosts.ShouldContain("UmbracoSample.MultiSite");

        foreach (var host in hosts)
        {
            Project(host).Descendants("ProjectReference")
                .Select(reference => Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value.Replace('\\', '/')))
                .ShouldNotContain(name => hosts.Contains(name), $"{host} references another host; move what they share into a shared library.");
        }
    }

    [Fact]
    public void The_umbraco_packages_the_libraries_use_move_with_umbraco_itself()
    {
        var versions = XDocument.Load(Path.Join(RepositoryRoot.Find().FullName, "Directory.Packages.props"))
            .Descendants("PackageVersion")
            .ToDictionary(entry => (string)entry.Attribute("Include")!, entry => (string)entry.Attribute("Version")!);

        // They are parts of the approved Umbraco.Cms (docs/dependencies.md), so they never drift from its version.
        versions["Umbraco.Cms.Core"].ShouldBe(versions["Umbraco.Cms"]);
        versions["Umbraco.Cms.Web.Common"].ShouldBe(versions["Umbraco.Cms"]);
    }

    private static XDocument Project(string name) =>
        XDocument.Load(Path.Join(RepositoryRoot.Find().FullName, "src", name, $"{name}.csproj"));
}
