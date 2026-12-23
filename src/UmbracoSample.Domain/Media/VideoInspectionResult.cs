namespace UmbracoSample.Domain.Media;

/// <summary>The one limit a refused video breaks. The host turns it into the editor's message.</summary>
public enum VideoRefusalReason
{
    /// <summary>Over <see cref="VideoLimits.MaxBytes"/>.</summary>
    TooLarge = 1,

    /// <summary>Over <see cref="VideoLimits.MaxSeconds"/>.</summary>
    TooLong,

    /// <summary>Over <see cref="VideoLimits.MaxWidth"/> or <see cref="VideoLimits.MaxHeight"/>, as displayed.</summary>
    TooWideOrTall,

    /// <summary>It has a sound track, even a silent one.</summary>
    HasAudio,

    /// <summary>It records where it was filmed (threat model 0003, D3).</summary>
    HasLocationMetadata,

    /// <summary>It has a second track that is not sound.</summary>
    MoreThanOneTrack,

    /// <summary>Its track is not H.264 video.</summary>
    NotH264,

    /// <summary>It does not start as an MP4 file does.</summary>
    NotMp4,

    /// <summary>It starts as an MP4 file, but its structure is damaged, fragmented or beyond the reader's bounds.</summary>
    Unreadable,
}

/// <summary>What <see cref="Mp4Inspector"/> found: the facts of a video the site accepts, or why it refuses the file.</summary>
public abstract record VideoInspectionResult
{
    private VideoInspectionResult()
    {
    }

    /// <summary>A video within every limit.</summary>
    /// <param name="Duration">The longest duration the file states.</param>
    /// <param name="Width">The width it is shown at, in pixels, after any rotation.</param>
    /// <param name="Height">The height it is shown at, in pixels, after any rotation.</param>
    /// <param name="Length">The file's size in bytes.</param>
    public sealed record Accepted(TimeSpan Duration, int Width, int Height, int Length) : VideoInspectionResult;

    /// <summary>A file the site does not accept.</summary>
    /// <param name="Reason">The limit it breaks; when it breaks several, the first the inspector looks for.</param>
    public sealed record Refused(VideoRefusalReason Reason) : VideoInspectionResult;
}
