using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// A host overrides a shared view by placing a view at the same path under its own Views folder; the host's view then
/// wins (ADR 0020, ADR 0024). An override is a deliberate act: each host lists its overrides in view-overrides.txt, and
/// a host may have only a few, so the shared views stay the ones that render.
/// </summary>
public sealed class ViewOverridePolicyTests
{
    private const string SharedViewsProject = "UmbracoSample.Views";
    private const string OverrideList = "view-overrides.txt";

    /// <summary>Raising this cap is a reviewed change, with the reason in the pull request.</summary>
    private const int MaximumOverrides = 5;

    /// <summary>
    /// Each project compiles its own view imports and view start, so a host's copy of these is not an override.
    /// </summary>
    private static readonly string[] PerProjectFiles = ["_ViewImports.cshtml", "_ViewStart.cshtml"];

    private static readonly string Src = Path.Join(RepositoryRoot.Find().FullName, "src");

    /// <summary>Every site host: a project under src with a Views folder, other than the shared views themselves.</summary>
    public static TheoryData<string> Hosts => [.. HostNames()];

    [Fact]
    public void The_shared_views_and_at_least_one_host_exist()
    {
        Directory.Exists(Path.Join(Src, SharedViewsProject, "Views")).ShouldBeTrue();
        HostNames().ShouldContain("UmbracoSample.Flagship");
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void A_host_lists_exactly_the_shared_views_it_overrides(string host)
    {
        var hostFolder = Path.Join(Src, host);
        var listFile = Path.Join(hostFolder, OverrideList);
        File.Exists(listFile).ShouldBeTrue($"{host} has a Views folder, so it needs {OverrideList}, even with no overrides.");

        var listed = ReadList(listFile);
        listed.ShouldBeUnique($"{host}/{OverrideList} lists a view twice.");
        Overrides(hostFolder, Path.Join(Src, SharedViewsProject)).ShouldBe(
            [.. listed.Order(StringComparer.Ordinal)],
            $"{host} overrides exactly the shared views at the same path under its Views folder. List each in {OverrideList} " +
            "with the reason in the pull request, or delete the host's copy so the shared view renders.");
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void A_host_overrides_only_a_few_shared_views(string host)
    {
        ReadList(Path.Join(Src, host, OverrideList)).Count.ShouldBeLessThanOrEqualTo(MaximumOverrides,
            $"{host} overrides more than {MaximumOverrides} shared views; change the shared view, or give the site a component of its own.");
    }

    [Fact]
    public void An_override_is_a_host_view_at_a_shared_path()
    {
        var root = Directory.CreateTempSubdirectory("view-overrides-");
        try
        {
            var host = Path.Join(root.FullName, "host");
            var shared = Path.Join(root.FullName, "shared");
            Touch(host, "Views/Partials/Components/Hero.cshtml");
            Touch(host, "Views/Partials/Offering.cshtml");
            Touch(host, "Views/_ViewImports.cshtml");
            Touch(shared, "Views/Partials/Components/Hero.cshtml");
            Touch(shared, "Views/Partials/Components/Quote.cshtml");
            Touch(shared, "Views/_ViewImports.cshtml");

            Overrides(host, shared).ShouldBe(["Views/Partials/Components/Hero.cshtml"]);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Paths relative to the host project, with forward slashes, of host views that shadow a shared view.</summary>
    private static List<string> Overrides(string hostFolder, string sharedFolder) =>
    [
        .. Directory.EnumerateFiles(Path.Join(hostFolder, "Views"), "*", SearchOption.AllDirectories)
            .Where(file => !PerProjectFiles.Contains(Path.GetFileName(file), StringComparer.OrdinalIgnoreCase))
            .Select(file => Path.GetRelativePath(hostFolder, file))
            .Where(relative => File.Exists(Path.Join(sharedFolder, relative)))
            .Select(relative => relative.Replace('\\', '/'))
            .Order(StringComparer.Ordinal),
    ];

    private static List<string> ReadList(string file) =>
    [
        .. File.ReadAllLines(file)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#')),
    ];

    private static IEnumerable<string> HostNames() =>
        Directory.EnumerateDirectories(Src, "UmbracoSample.*")
            .Where(folder => Directory.Exists(Path.Join(folder, "Views")))
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(name => name != SharedViewsProject)
            .Order(StringComparer.Ordinal);

    private static void Touch(string folder, string relative)
    {
        var path = Path.Join(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
    }
}
