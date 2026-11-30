using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using UmbracoSample.Web.Storage;

namespace UmbracoSample.Web.Tests.Storage;

/// <summary>The seed media writer: only where content import is on, only missing files, never outside the media root (docs/seed-media.md).</summary>
public sealed class MediaSeederTests : IDisposable
{
    private readonly string _seedRoot = Path.Combine(Path.GetTempPath(), "seed-media-tests-" + Guid.NewGuid().ToString("N"));

    public MediaSeederTests() => Directory.CreateDirectory(Path.Combine(_seedRoot, "fixtures"));

    public void Dispose() => Directory.Delete(_seedRoot, recursive: true);

    [Fact]
    public void The_production_configuration_never_seeds()
    {
        // appsettings.json is what production runs with: only settings are imported.
        var production = new ConfigurationBuilder().AddJsonFile(Path.Combine(WebProject(), "appsettings.json")).Build();

        MediaSeeder.IsEnabled(production).ShouldBeFalse();
    }

    [Fact]
    public void Development_and_dev_seed_because_they_import_content()
    {
        var development = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(WebProject(), "appsettings.json"))
            .AddJsonFile(Path.Combine(WebProject(), "appsettings.Development.json"))
            .Build();
        var dev = Config(("uSync:Settings:FirstBootGroup", "Settings"), ("uSync:Settings:ImportAtStartup", "All"));

        MediaSeeder.IsEnabled(development).ShouldBeTrue();
        MediaSeeder.IsEnabled(dev).ShouldBeTrue("the dev stack sets uSync__Settings__ImportAtStartup to All");
        MediaSeeder.IsEnabled(Config()).ShouldBeFalse();
    }

    [Theory]
    [InlineData("fixtures/hero.png", true)]
    [InlineData("a/b/c_d-e.1.png", true)]
    [InlineData("", false)]
    [InlineData("../secret.png", false)]
    [InlineData("fixtures/../../x.png", false)]
    [InlineData("./x.png", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData("fixtures//x.png", false)]
    [InlineData("fixtures\\x.png", false)]
    [InlineData("C:/x.png", false)]
    [InlineData("Fixtures/X.png", false)]
    [InlineData("fixtures/x y.png", false)]
    [InlineData("fixtures/%2e%2e/x.png", false)]
    public void Only_plain_paths_under_the_media_root_are_safe(string path, bool safe) => MediaSeeder.IsSafe(path).ShouldBe(safe);

    [Fact]
    public void Seeding_writes_missing_files_once_and_never_overwrites()
    {
        File.WriteAllBytes(Path.Combine(_seedRoot, "fixtures", "a.png"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(_seedRoot, "fixtures", "b.png"), [4, 5]);
        var target = new FakeTarget { Files = { ["fixtures/b.png"] = [9] } };
        var seeder = new MediaSeeder(target, NullLogger<MediaSeeder>.Instance);

        seeder.Seed(_seedRoot).ShouldBe(1);
        seeder.Seed(_seedRoot).ShouldBe(0, "a second run finds every file there");

        target.Files["fixtures/a.png"].ShouldBe([1, 2, 3]);
        target.Files["fixtures/b.png"].ShouldBe([9], "a file already in the store is left as it is");
    }

    [Fact]
    public void A_file_whose_path_is_not_plain_is_refused()
    {
        File.WriteAllBytes(Path.Combine(_seedRoot, "fixtures", "Upper Case.png"), [1]);
        var target = new FakeTarget();

        new MediaSeeder(target, NullLogger<MediaSeeder>.Instance).Seed(_seedRoot).ShouldBe(0);

        target.Files.ShouldBeEmpty();
    }

    [Fact]
    public void Dotfiles_are_never_seed_media()
    {
        File.WriteAllBytes(Path.Combine(_seedRoot, "fixtures", ".gitkeep"), []);
        File.WriteAllBytes(Path.Combine(_seedRoot, ".DS_Store"), [1]);
        var target = new FakeTarget();

        new MediaSeeder(target, NullLogger<MediaSeeder>.Instance).Seed(_seedRoot).ShouldBe(0);

        target.Files.ShouldBeEmpty();
    }

    [Fact]
    public void A_missing_seed_folder_seeds_nothing() =>
        new MediaSeeder(new FakeTarget(), NullLogger<MediaSeeder>.Instance).Seed(Path.Combine(_seedRoot, "missing")).ShouldBe(0);

    [Fact]
    public void The_committed_seed_images_are_all_plain_paths()
    {
        var root = Path.Combine(WebProject(), MediaSeeder.FolderName);
        var paths = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/'))
            .ToList();

        paths.ShouldNotBeEmpty();
        paths.ShouldAllBe(path => MediaSeeder.IsSafe(path));
    }

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(pair => pair.Key, pair => (string?)pair.Value)).Build();

    private static string WebProject()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "UmbracoSample.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory!.FullName, "src", "UmbracoSample.Web");
    }

    private sealed class FakeTarget : IMediaSeedTarget
    {
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

        public bool Exists(string path) => Files.ContainsKey(path);

        public void Write(string path, Stream content)
        {
            using var copy = new MemoryStream();
            content.CopyTo(copy);
            Files[path] = copy.ToArray();
        }
    }
}
