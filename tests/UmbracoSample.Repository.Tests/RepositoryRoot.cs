namespace UmbracoSample.Repository.Tests;

/// <summary>Locates the repository root so policy tests can read committed files.</summary>
internal static class RepositoryRoot
{
    /// <summary>Build output, dependencies and Git's own folder: never part of the repository's content.</summary>
    private static readonly HashSet<string> IgnoredFolders = new(["bin", "obj", "node_modules", ".git"], StringComparer.Ordinal);

    public static DirectoryInfo Find()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Join(directory.FullName, "UmbracoSample.slnx")))
        {
            directory = directory.Parent;
        }

        return directory ?? throw new InvalidOperationException("Repository root (UmbracoSample.slnx) not found above the test output folder.");
    }

    /// <summary>Paths tracked by Git, relative to the repository root, with forward slashes.</summary>
    public static IEnumerable<string> TrackedFiles() => LsFiles("-z");

    /// <summary>
    /// Paths Git tracks as a gitlink (mode 160000): a submodule, or a repository committed inside this one. The disk walk
    /// skips such a folder because it is another checkout, so a policy test keeps the list empty.
    /// </summary>
    public static IEnumerable<string> Gitlinks() =>
        LsFiles("-s -z")
            .Where(entry => entry.StartsWith("160000 ", StringComparison.Ordinal))
            .Select(entry => entry[(entry.IndexOf('\t', StringComparison.Ordinal) + 1)..]);

    private static string[] LsFiles(string arguments)
    {
        var startInfo = new System.Diagnostics.ProcessStartInfo("git", $"ls-files {arguments}")
        {
            WorkingDirectory = Find().FullName,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };

        using var git = System.Diagnostics.Process.Start(startInfo)
            ?? throw new InvalidOperationException("Could not start git.");
        var output = git.StandardOutput.ReadToEnd();

        // ES-043: a bounded wait; ls-files on this repository takes milliseconds.
        if (!git.WaitForExit(TimeSpan.FromSeconds(30)) || git.ExitCode != 0)
        {
            throw new InvalidOperationException($"git ls-files failed with exit code {git.ExitCode}.");
        }

        return output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// Files on disk below the repository root that match the pattern, untracked ones included, so a rule can catch a file
    /// before anyone commits it. Skips build output, dependencies and Git's own folder, and any checkout nested inside this
    /// one, such as a parallel worktree under .claude/worktrees: its files belong to that checkout, not to this one.
    /// </summary>
    public static IEnumerable<FileInfo> Files(string searchPattern) => Files(Find(), searchPattern);

    internal static IEnumerable<FileInfo> Files(DirectoryInfo root, string searchPattern) =>
        Folders(root).SelectMany(folder => folder.EnumerateFiles(searchPattern));

    private static IEnumerable<DirectoryInfo> Folders(DirectoryInfo root)
    {
        var pending = new Stack<DirectoryInfo>([root]);
        while (pending.TryPop(out var folder))
        {
            yield return folder;
            foreach (var child in folder.EnumerateDirectories())
            {
                // A symbolic link is not followed: Git stores the link, not what it points at.
                if (!IgnoredFolders.Contains(child.Name) && child.LinkTarget is null && !IsCheckout(child))
                {
                    pending.Push(child);
                }
            }
        }
    }

    /// <summary>
    /// A worktree or submodule holds a .git file; a clone holds a .git folder. A .git that is a broken link or cannot be read
    /// does not count, so that folder is still walked.
    /// </summary>
    private static bool IsCheckout(DirectoryInfo folder) => Path.Exists(Path.Join(folder.FullName, ".git"));
}
