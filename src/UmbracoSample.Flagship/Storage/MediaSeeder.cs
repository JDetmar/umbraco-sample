using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Notifications;

namespace UmbracoSample.Flagship.Storage;

/// <summary>Where seed images are written: Umbraco's media file system, local disk or Blob storage alike.</summary>
public interface IMediaSeedTarget
{
    bool Exists(string path);

    void Write(string path, Stream content);
}

/// <summary>
/// Writes the committed seed images (the <c>SeedMedia</c> folder) into the media store at the paths their uSync media
/// items expect, so imported content has real images (docs/seed-media.md). Fixture images seed locally and in CI only:
/// they are not in the published image, so in dev there are none until non-fixture seed images exist. uSync carries
/// media metadata, not files. It runs only where content import is on, never where only settings are imported
/// (production), writes only files that are missing, and refuses any path that would leave the media root.
/// </summary>
public sealed partial class MediaSeeder(IMediaSeedTarget target, ILogger<MediaSeeder> logger)
{
    public const string FolderName = "SeedMedia";

    /// <summary>True when uSync imports content at first boot or at startup: the only places seed media belongs.</summary>
    public static bool IsEnabled(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return IsAll(configuration["uSync:Settings:FirstBootGroup"]) || IsAll(configuration["uSync:Settings:ImportAtStartup"]);

        static bool IsAll(string? group) => string.Equals(group?.Trim(), "All", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// True when <paramref name="path"/> is a plain relative path under the media root: forward slashes, segments of
    /// lower-case letters, digits, hyphens, underscores and dots, no empty, <c>.</c> or <c>..</c> segment.
    /// </summary>
    public static bool IsSafe(string? path) =>
        path is { Length: > 0 and <= 200 }
        && path.Split('/') is var segments
        && segments.All(segment => segment.Length > 0 && segment is not "." and not ".."
            && segment.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_' or '.'));

    /// <summary>Copies every seed file under <paramref name="seedRoot"/> that the media store lacks. Returns how many it wrote.</summary>
    public int Seed(string seedRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(seedRoot);
        if (!Directory.Exists(seedRoot))
        {
            return 0;
        }

        var written = 0;
        // Hidden and system files (.DS_Store, .gitkeep) and links are never seed media.
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
        foreach (var file in Directory.EnumerateFiles(seedRoot, "*", options).Where(file => !Path.GetFileName(file).StartsWith('.')).Order(StringComparer.Ordinal))
        {
            var path = Path.GetRelativePath(seedRoot, file).Replace(Path.DirectorySeparatorChar, '/');
            if (!IsSafe(path))
            {
                LogRefusedPath(logger, path);
                continue;
            }

            if (target.Exists(path))
            {
                continue;
            }

            using var content = File.OpenRead(file);
            target.Write(path, content);
            written++;
        }

        LogSeeded(logger, written);
        return written;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Seed media: wrote {Count} missing file(s) to the media store.")]
    private static partial void LogSeeded(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Seed media: refused {Path}, which is not a plain path under the media root.")]
    private static partial void LogRefusedPath(ILogger logger, string path);
}

/// <summary>The media file system as a seed target. Never overwrites: a file an editor replaced stays.</summary>
public sealed class MediaFileSystemSeedTarget(MediaFileManager media) : IMediaSeedTarget
{
    public bool Exists(string path) => media.FileSystem.FileExists(path);

    public void Write(string path, Stream content) => media.FileSystem.AddFile(path, content, overrideIfExists: false);
}

/// <summary>Seeds media once Umbraco has started, when content import is on.</summary>
public sealed class MediaSeedHandler(MediaSeeder seeder, IConfiguration configuration, IWebHostEnvironment environment)
    : INotificationHandler<UmbracoApplicationStartedNotification>
{
    public void Handle(UmbracoApplicationStartedNotification notification)
    {
        if (MediaSeeder.IsEnabled(configuration))
        {
            seeder.Seed(Path.Join(environment.ContentRootPath, MediaSeeder.FolderName));
        }
    }
}

/// <summary>Registers the seeder.</summary>
public sealed class MediaSeedComposer : Umbraco.Cms.Core.Composing.IComposer
{
    public void Compose(Umbraco.Cms.Core.DependencyInjection.IUmbracoBuilder builder)
    {
        builder.Services.AddSingleton<IMediaSeedTarget, MediaFileSystemSeedTarget>();
        builder.Services.AddSingleton<MediaSeeder>();
        builder.AddNotificationHandler<UmbracoApplicationStartedNotification, MediaSeedHandler>();
    }
}
