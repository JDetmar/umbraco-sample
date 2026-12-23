using Umbraco.Cms.Core.Strings;
using UmbracoSample.Domain.Media;

namespace UmbracoSample.Hosting.Media;

/// <summary>
/// Judges an uploaded MP4 before the site keeps it (ADR 0039, threat model 0003). It reads at most the size limit and one
/// byte, within a time limit (ES-043), and refuses whatever it cannot read (ES-034). A refusal is logged with its reason
/// and the upload's key, never the file's name, which can hold personal data (ES-025).
/// </summary>
public sealed partial class VideoUploadCheck(IShortStringHelper names, TimeProvider clock, ILogger<VideoUploadCheck> logger)
{
    private const string Extension = ".mp4";

    /// <summary>How long reading one upload may take. The file has already reached the server, so this is ample.</summary>
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    /// <summary>
    /// True when a file of this name would be served as MP4. The name is judged as given and as the media store would
    /// write it: Umbraco's extension list accepts <c>mp4</c> followed by a character with no width, which the store drops.
    /// </summary>
    public bool AppliesTo(string? fileName)
    {
        var name = fileName?.Trim() ?? string.Empty;
        return name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)
            || names.CleanStringForSafeFileName(name.ToLowerInvariant()).EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Why the site refuses the video in <paramref name="open"/>'s stream, or null when it accepts it.</summary>
    public async Task<VideoRefusalReason?> RefusalAsync(Guid uploadKey, Func<Stream> open, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(open);

        VideoRefusalReason? reason;
        try
        {
            using var deadline = new CancellationTokenSource(Deadline, clock);
            using var either = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token, cancellationToken);
            await using var file = open();
            var bytes = new byte[VideoLimits.MaxBytes + 1];
            var length = await file.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, either.Token);
            reason = (Mp4Inspector.Inspect(bytes.AsSpan(0, length)) as VideoInspectionResult.Refused)?.Reason;
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            reason = VideoRefusalReason.Unreadable;
        }

        if (reason is not null)
        {
            LogRefused(logger, uploadKey, reason.Value);
        }

        return reason;
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Video upload {UploadKey} refused: {Reason}")]
    private static partial void LogRefused(ILogger logger, Guid uploadKey, VideoRefusalReason reason);
}
