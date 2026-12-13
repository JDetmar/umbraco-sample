using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// The disk walk the policy tests share reads this checkout only: not build output, and not another checkout nested inside it,
/// such as a parallel git worktree under .claude/worktrees (issue #161).
/// </summary>
public sealed class RepositoryRootTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("repository-root-");

    [Fact]
    public void Files_reads_the_checkout_and_skips_build_output()
    {
        Write(".git/config");
        Write("Root.csproj");
        Write("src/Lib/Lib.csproj");
        Write(".claude/tools/Tool.csproj");
        Write("src/Lib/bin/Release/Copy.csproj");
        Write("src/Lib/obj/Copy.csproj");
        Write("frontend/node_modules/pkg/Copy.csproj");
        Write(".git/modules/Copy.csproj");

        Found("*.csproj").ShouldBe(["Root.csproj", "src/Lib/Lib.csproj", ".claude/tools/Tool.csproj"], ignoreOrder: true);
    }

    [Fact]
    public void Files_skips_a_nested_worktree_or_submodule()
    {
        // A worktree or submodule marks its folder with a .git file that points at the Git directory.
        Write(".git/config");
        Write("Root.csproj");
        Write(".claude/worktrees/second/.git", "gitdir: /elsewhere/.git/worktrees/second");
        Write(".claude/worktrees/second/src/Lib/Lib.csproj");
        Write(".claude/worktrees/second/Root.csproj");

        Found("*.csproj").ShouldBe(["Root.csproj"]);
    }

    [Fact]
    public void Files_skips_a_nested_clone()
    {
        // A clone marks its folder with a .git folder.
        Write("Root.csproj");
        Write("vendor/clone/.git/config");
        Write("vendor/clone/Clone.csproj");
        Write("vendor/Kept.csproj");

        Found("*.csproj").ShouldBe(["Root.csproj", "vendor/Kept.csproj"], ignoreOrder: true);
    }

    [Fact]
    public void Files_does_not_follow_a_symbolic_link()
    {
        // Git stores a link, not what it points at, so a linked folder is not part of the repository's content.
        Write("real/Real.csproj");
        try
        {
            Directory.CreateSymbolicLink(Path.Join(_root.FullName, "link"), Path.Join(_root.FullName, "real"));
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            // Windows without Developer Mode refuses to create links; CI runs on Linux, where this test always runs.
            Assert.Skip($"This machine cannot create a symbolic link: {exception.Message}");
        }

        Found("*.csproj").ShouldBe(["real/Real.csproj"]);
    }

    public void Dispose() => _root.Delete(recursive: true);

    private List<string> Found(string searchPattern) =>
        [.. RepositoryRoot.Files(_root, searchPattern).Select(file => Path.GetRelativePath(_root.FullName, file.FullName).Replace('\\', '/'))];

    private void Write(string relativePath, string content = "")
    {
        var path = Path.Join(_root.FullName, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
