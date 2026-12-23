using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models.TemporaryFile;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.OperationStatus;
using Umbraco.Cms.Core.Strings;
using Umbraco.Extensions;
using UmbracoSample.Domain.Media;
using UmbracoSample.Hosting.Media;

namespace UmbracoSample.Flagship.Tests.Hosting;

/// <summary>
/// The video check in front of back-office uploads (ADR 0039): what it reads, what it says and logs, and that a refused
/// file is never kept. The reader has its own tests (Mp4InspectorTests); VideoUploadTests runs the whole path on both hosts.
/// </summary>
public sealed class VideoUploadCheckTests
{
    private static readonly Guid Upload = new("11111111-2222-3333-4444-555555555555");
    private static readonly byte[] Video = File.ReadAllBytes(Path.Join(Root(), "src", "UmbracoSample.Flagship", "SeedMedia", "fixtures", "page-header-video.mp4"));

    private readonly RecordingLogger _log = new();

    [Theory]
    [InlineData(VideoRefusalReason.TooLarge, "The video is larger than 4 MB.")]
    [InlineData(VideoRefusalReason.TooLong, "The video is longer than 20 seconds.")]
    [InlineData(VideoRefusalReason.TooWideOrTall, "The video is larger than 1920 × 1080 pixels.")]
    [InlineData(VideoRefusalReason.HasAudio, "The video has a sound track. Remove it and upload the file again.")]
    [InlineData(VideoRefusalReason.HasLocationMetadata, "The video contains location metadata. Remove it and upload the file again.")]
    [InlineData(VideoRefusalReason.MoreThanOneTrack, "The video must be MP4 with H.264 video and nothing else.")]
    [InlineData(VideoRefusalReason.NotH264, "The video must be MP4 with H.264 video and nothing else.")]
    [InlineData(VideoRefusalReason.NotMp4, "The file is not a video the site can use.")]
    [InlineData(VideoRefusalReason.Unreadable, "The file is not a video the site can use.")]
    public void Each_reason_names_its_limit(VideoRefusalReason reason, string message) =>
        VideoUploadMessages.For(reason).ShouldBe(message);

    [Fact]
    public void The_messages_state_the_limits_the_reader_applies()
    {
        VideoLimits.MaxBytes.ShouldBe(4 * 1024 * 1024);
        VideoLimits.MaxSeconds.ShouldBe(20);
        (VideoLimits.MaxWidth, VideoLimits.MaxHeight).ShouldBe((1920, 1080));
    }

    [Theory]
    [InlineData("clip.mp4", true)]
    [InlineData("clip.MP4", true)]
    [InlineData("clip.jpg.mp4", true)]
    [InlineData("clip.mp4 ", true)]
    [InlineData(".mp4", true)]
    [InlineData("clip.mp4\u200b", true)]
    [InlineData("clip.mp\u200d4", false)]
    [InlineData("clip.mp4.jpg", false)]
    [InlineData("clip.jpg", false)]
    [InlineData("mp4", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_names_the_site_would_serve_as_mp4_are_checked(string? name, bool applies) => Check().AppliesTo(name).ShouldBe(applies);

    [Fact]
    public void A_name_that_umbraco_allows_and_stores_as_mp4_is_checked_whatever_it_hides()
    {
        // Umbraco compares extensions as text in a culture, which skips characters with no width; the store then drops them.
        const string Hidden = "clip.mp4\u200b";
        var settings = new ContentSettings();
        settings.AllowedUploadedFileExtensions.Add("mp4");
        settings.IsFileAllowedForUpload("mp4\u200b").ShouldBeTrue("this is why the check looks at the stored name");

        Hidden.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase).ShouldBeFalse();
        Names().CleanStringForSafeFileName(Hidden).ShouldBe("clip.mp4");
        Check().AppliesTo(Hidden).ShouldBeTrue();
    }

    [Fact]
    public async Task A_video_within_the_limits_is_accepted_and_nothing_is_logged()
    {
        (await Refusal(() => new MemoryStream(Video))).ShouldBeNull();
        _log.Entries.ShouldBeEmpty();
    }

    [Fact]
    public async Task Reading_stops_one_byte_past_the_size_limit()
    {
        using var endless = new EndlessStream();

        (await Refusal(() => endless)).ShouldBe(VideoRefusalReason.TooLarge);
        endless.BytesRead.ShouldBe(VideoLimits.MaxBytes + 1);
    }

    [Fact]
    public async Task A_refusal_is_logged_with_its_reason_and_the_uploads_key()
    {
        await Refusal(() => new MemoryStream("<!doctype html>"u8.ToArray()));

        _log.Entries.ShouldBe([(LogLevel.Information, $"Video upload {Upload} refused: NotMp4")]);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_refused()
    {
        (await Refusal(() => throw new IOException("gone"))).ShouldBe(VideoRefusalReason.Unreadable);
        (await Refusal(() => new StalledStream(), new CancellationToken(canceled: true))).ShouldBe(VideoRefusalReason.Unreadable);
    }

    [Fact]
    public async Task A_read_that_outlasts_the_deadline_is_refused()
    {
        var clock = new DeadlineClock();
        var check = new VideoUploadCheck(Names(), clock, _log);

        (await check.RefusalAsync(Upload, () => new StalledStream(), TestContext.Current.CancellationToken)).ShouldBe(VideoRefusalReason.Unreadable);
        clock.Asked.ShouldBe(VideoUploadCheck.Deadline);
    }

    [Fact]
    public async Task A_refused_video_never_reaches_umbracos_temporary_files()
    {
        var umbraco = new RecordingFiles();
        var http = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var service = new CheckedTemporaryFileService(umbraco, Check(), http);

        var refused = await service.CreateAsync(Model("holiday.mp4", "not a video"u8.ToArray()));

        refused.Success.ShouldBeFalse();
        refused.Status.ShouldBe(TemporaryFileOperationStatus.UploadBlocked);
        umbraco.Created.ShouldBeEmpty();
        http.HttpContext.Items[typeof(VideoRefusalReason)].ShouldBe(VideoRefusalReason.NotMp4);
        _log.Entries.ShouldNotContain(entry => entry.Message.Contains("holiday", StringComparison.Ordinal), "the file's name can hold personal data (ES-025)");
    }

    [Fact]
    public async Task An_accepted_video_and_every_other_file_are_umbracos_to_judge()
    {
        var umbraco = new RecordingFiles();
        var service = new CheckedTemporaryFileService(umbraco, Check(), new HttpContextAccessor());

        (await service.CreateAsync(Model("clip.mp4", Video))).Success.ShouldBeTrue();
        (await service.CreateAsync(Model("photo.avif", "not a video"u8.ToArray()))).Success.ShouldBeTrue();

        umbraco.Created.ShouldBe(["clip.mp4", "photo.avif"]);
    }

    [Fact]
    public void The_composer_puts_the_check_in_front_of_umbracos_service()
    {
        var builder = new ServicesOnlyUmbracoBuilder();
        builder.Services.AddSingleton<ITemporaryFileService, RecordingFiles>();
        builder.Services.AddSingleton<IShortStringHelper>(Names());
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddLogging();

        new VideoMediaComposer().Compose(builder);

        using var provider = builder.Services.BuildServiceProvider();
        provider.GetServices<ITemporaryFileService>().ShouldHaveSingleItem().ShouldBeOfType<CheckedTemporaryFileService>();
    }

    [Fact]
    public void The_composer_stops_startup_when_it_cannot_find_umbracos_service()
    {
        Should.Throw<InvalidOperationException>(() => new VideoMediaComposer().Compose(new ServicesOnlyUmbracoBuilder()));

        var byFactory = new ServicesOnlyUmbracoBuilder();
        byFactory.Services.AddSingleton<ITemporaryFileService>(_ => new RecordingFiles());
        Should.Throw<InvalidOperationException>(() => new VideoMediaComposer().Compose(byFactory)).Message.ShouldContain("ADR 0039");
    }

    private VideoUploadCheck Check() => new(Names(), TimeProvider.System, _log);

    private Task<VideoRefusalReason?> Refusal(Func<Stream> open, CancellationToken? cancellationToken = null) =>
        Check().RefusalAsync(Upload, open, cancellationToken ?? TestContext.Current.CancellationToken);

    /// <summary>Umbraco's own file name clean-up, with its default settings.</summary>
    private static DefaultShortStringHelper Names() =>
        new DefaultShortStringHelper(new DefaultShortStringHelperConfig().WithDefault(new RequestHandlerSettings()));

    private static CreateTemporaryFileModel Model(string name, byte[] content) =>
        new() { Key = Upload, FileName = name, OpenReadStream = () => new MemoryStream(content) };

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Join(directory.FullName, "UmbracoSample.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not find UmbracoSample.slnx above the test output.");
    }

    private sealed class RecordingLogger : ILogger<VideoUploadCheck>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }

    /// <summary>Umbraco's service, keeping only the names of the files it was given.</summary>
    private sealed class RecordingFiles : ITemporaryFileService
    {
        public List<string> Created { get; } = [];

        public Task<Attempt<TemporaryFileModel?, TemporaryFileOperationStatus>> CreateAsync(CreateTemporaryFileModel createModel)
        {
            Created.Add(createModel.FileName);
            return Task.FromResult(Attempt.SucceedWithStatus<TemporaryFileModel?, TemporaryFileOperationStatus>(TemporaryFileOperationStatus.Success, null));
        }

        public Task<Attempt<TemporaryFileModel?, TemporaryFileOperationStatus>> DeleteAsync(Guid key) => throw new NotSupportedException();

        public Task<TemporaryFileModel?> GetAsync(Guid key) => throw new NotSupportedException();

        public Task<IEnumerable<Guid>> CleanUpOldTempFiles() => throw new NotSupportedException();
    }

    /// <summary>A stream of zeros with no end, which counts what is read.</summary>
    private sealed class EndlessStream : ReadOnlyStream
    {
        public long BytesRead { get; private set; }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            BytesRead += buffer.Length;
            buffer.Span.Clear();
            return ValueTask.FromResult(buffer.Length);
        }
    }

    /// <summary>A stream that gives nothing until the read is cancelled.</summary>
    private sealed class StalledStream : ReadOnlyStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }

    private abstract class ReadOnlyStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("The check reads asynchronously.");

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A clock whose timers fire at once and that remembers how long it was asked to wait.</summary>
    private sealed class DeadlineClock : TimeProvider
    {
        public TimeSpan? Asked { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Asked = dueTime;
            return System.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }
}
