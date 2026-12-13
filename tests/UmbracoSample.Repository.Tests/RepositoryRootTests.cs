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
