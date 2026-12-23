namespace UmbracoSample.Domain.Media;

/// <summary>
/// What a background video may be (ADR 0039). Fixed in code and the same for every site: a per-site setting is added
/// only when a real site needs other numbers. Each limit is inclusive.
/// </summary>
public static class VideoLimits
{
    /// <summary>4 MB, as the back office counts it.</summary>
    public const int MaxBytes = 4 * 1024 * 1024;

    public const int MaxSeconds = 20;

    public const int MaxWidth = 1920;

    public const int MaxHeight = 1080;
}
