using Shouldly;
using UmbracoSample.Domain.Media;

namespace UmbracoSample.Domain.Tests.Media;

/// <summary>
/// Retained cases for the MP4 inspector (ES-007), under corpus/: valid-*.mp4 must be accepted, and invalid-reason-*.mp4
/// refused for the reason its name gives. scripts/seed-video.mjs writes most of them. Every input that ever breaks the
/// inspector, or that a property test shrinks to, joins them by hand with "-regression-" in its name.
/// </summary>
public sealed class Mp4CorpusTests
{
    private static readonly string Corpus = Path.Join(AppContext.BaseDirectory, "Media", "corpus");

    public static TheoryData<string> Files =>
        [.. Directory.EnumerateFiles(Corpus, "*.mp4").Select(file => Path.GetFileName(file)!).Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(Files))]
    public void Corpus_case_is_judged_as_its_name_says(string file)
    {
        var result = Mp4Inspector.Inspect(File.ReadAllBytes(Path.Join(Corpus, file)));

        if (file.StartsWith("valid-", StringComparison.Ordinal))
        {
            result.ShouldBeOfType<VideoInspectionResult.Accepted>();
        }
        else
        {
            file.ShouldStartWith("invalid-");
            var reason = Enum.Parse<VideoRefusalReason>(Path.GetFileNameWithoutExtension(file).Split('-')[1], ignoreCase: true);
            result.ShouldBe(new VideoInspectionResult.Refused(reason));
        }
    }

    [Fact]
    public void The_corpus_has_a_case_for_every_reason_but_size()
    {
        // The 4 MB limit is tested in memory (Mp4InspectorTests), so the repository holds no 4 MB files.
        var covered = Files.Select(row => row.Data.Split('-', '.')).Where(name => name[0] == "invalid").Select(name => name[1]).ToHashSet(StringComparer.OrdinalIgnoreCase);

        Enum.GetNames<VideoRefusalReason>().Where(reason => !covered.Contains(reason)).ShouldBe([nameof(VideoRefusalReason.TooLarge)]);
    }

    [Theory]
    [InlineData("fixtures/page-header-video.mp4")]
    [InlineData("fixtures/page-header-white.mp4")]
    [InlineData("sample/v2/background.mp4")]
    public void The_seed_videos_are_ones_the_site_accepts(string path)
    {
        // Accepted means one track and no sound, so the seeded video is silent (spec, User Story 1, scenario 7).
        var file = File.ReadAllBytes(Path.Join(ArchitectureTests.RepositoryRoot(), "src", "UmbracoSample.Flagship", "SeedMedia", path));

        Mp4Inspector.Inspect(file).ShouldBe(new VideoInspectionResult.Accepted(TimeSpan.FromSeconds(2), 160, 90, file.Length));
    }
}
