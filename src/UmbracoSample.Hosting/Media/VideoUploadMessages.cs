using UmbracoSample.Domain.Media;

namespace UmbracoSample.Hosting.Media;

/// <summary>What an editor reads when a video is refused: each message names the one limit to fix (ES-034).</summary>
public static class VideoUploadMessages
{
    public static string For(VideoRefusalReason reason) => reason switch
    {
        VideoRefusalReason.TooLarge => "The video is larger than 4 MB.",
        VideoRefusalReason.TooLong => "The video is longer than 20 seconds.",
        VideoRefusalReason.TooWideOrTall => "The video is larger than 1920 × 1080 pixels.",
        VideoRefusalReason.HasAudio => "The video has a sound track. Remove it and upload the file again.",
        VideoRefusalReason.HasLocationMetadata => "The video contains location metadata. Remove it and upload the file again.",
        VideoRefusalReason.MoreThanOneTrack or VideoRefusalReason.NotH264 => "The video must be MP4 with H.264 video and nothing else.",
        _ => "The file is not a video the site can use.",
    };
}
