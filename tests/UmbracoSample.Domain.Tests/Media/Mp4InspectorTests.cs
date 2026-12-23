using CsCheck;
using Shouldly;
using UmbracoSample.Domain.Media;
using static UmbracoSample.Domain.Tests.Media.Mp4Builder;

namespace UmbracoSample.Domain.Tests.Media;

/// <summary>
/// The upload check's reader (ADR 0039, threat model 0003): each limit at its boundary and one past it, each way a file
/// can state something the site refuses, and hostile structures (ES-001, ES-007, ES-047).
/// </summary>
public sealed class Mp4InspectorTests
{
    private static readonly int[] QuarterTurn = [0, 0x10000, 0, -0x10000, 0, 0, 0, 0, 0x40000000];
    private static readonly int[] QuarterTurnBack = [0, -0x10000, 0, 0x10000, 0, 0, 0, 0, 0x40000000];
    private static readonly int[] HalfTurn = [-0x10000, 0, 0, 0, -0x10000, 0, 0, 0, 0x40000000];

    private const string LocationKey = "com.apple.quicktime.location.ISO6709";

    [Fact]
    public void A_plain_video_is_accepted_with_its_facts()
    {
        var file = new Mp4Builder().Build();

        Mp4Inspector.Inspect(file).ShouldBe(new VideoInspectionResult.Accepted(TimeSpan.FromSeconds(2), 640, 360, file.Length));
    }

    [Fact]
    public void The_64_bit_headers_are_read_as_the_32_bit_ones()
    {
        var file = new Mp4Builder { HeaderVersion = 1, MediaUnits = 75_000 }.Build();

        Mp4Inspector.Inspect(file).ShouldBe(new VideoInspectionResult.Accepted(TimeSpan.FromSeconds(2.5), 640, 360, file.Length));
        Refusal(new Mp4Builder { HeaderVersion = 1, MovieUnits = 1UL << 40 }).ShouldBe(VideoRefusalReason.TooLong);
        Refusal(new Mp4Builder { HeaderVersion = 1, TrackUnits = ulong.MaxValue }).ShouldBe(VideoRefusalReason.TooLong);
        Refusal(new Mp4Builder { HeaderVersion = 1, MediaUnits = ulong.MaxValue }).ShouldBe(VideoRefusalReason.TooLong);
    }

    [Theory]
    [InlineData("vide", "avc1")]
    [InlineData("vide", "avc3")]
    public void Both_h264_sample_entries_are_accepted(string handler, string codec) =>
        IsAccepted(new Mp4Builder { Handler = handler, Codec = codec }).ShouldBeTrue();

    [Theory]
    [InlineData("hvc1")]
    [InlineData("hev1")]
    [InlineData("av01")]
    [InlineData("vp09")]
    [InlineData("mp4v")]
    [InlineData("AVC1")]
    public void Another_codec_is_refused(string codec) =>
        Refusal(new Mp4Builder { Codec = codec }).ShouldBe(VideoRefusalReason.NotH264);

    [Fact]
    public void Two_sample_entries_are_refused_even_when_both_are_h264() =>
        Refusal(new Mp4Builder { SampleEntries = 2 }).ShouldBe(VideoRefusalReason.NotH264);

    [Fact]
    public void A_lone_track_that_is_not_video_is_refused() =>
        Refusal(new Mp4Builder { Handler = "text" }).ShouldBe(VideoRefusalReason.NotH264);

    [Fact]
    public void A_file_of_exactly_4_MB_is_accepted_and_one_byte_more_is_refused()
    {
        var atTheLimit = new Mp4Builder().BuildWithLength(VideoLimits.MaxBytes);
        atTheLimit.Length.ShouldBe(4_194_304);

        Mp4Inspector.Inspect(atTheLimit).ShouldBeOfType<VideoInspectionResult.Accepted>().Length.ShouldBe(4_194_304);
        Refusal(new Mp4Builder().BuildWithLength(VideoLimits.MaxBytes + 1)).ShouldBe(VideoRefusalReason.TooLarge);
        Refusal(new byte[VideoLimits.MaxBytes + 1]).ShouldBe(VideoRefusalReason.TooLarge);
    }

    [Fact]
    public void Twenty_seconds_is_accepted_and_one_unit_more_in_any_header_is_refused()
    {
        var longest = new Mp4Builder { MovieUnits = 12_000, TrackUnits = 12_000, MediaUnits = 600_000 };

        Mp4Inspector.Inspect(longest.Build()).ShouldBeOfType<VideoInspectionResult.Accepted>().Duration.ShouldBe(TimeSpan.FromSeconds(20));
        Refusal(longest with { MovieUnits = 12_001 }).ShouldBe(VideoRefusalReason.TooLong);
        Refusal(longest with { TrackUnits = 12_001 }).ShouldBe(VideoRefusalReason.TooLong);
        Refusal(longest with { MediaUnits = 600_001 }).ShouldBe(VideoRefusalReason.TooLong);
    }

    [Fact]
    public void The_longest_duration_any_header_states_is_the_one_reported()
    {
        Duration(new Mp4Builder { MovieUnits = 1800 }).ShouldBe(TimeSpan.FromSeconds(3));
        Duration(new Mp4Builder { TrackUnits = 2400 }).ShouldBe(TimeSpan.FromSeconds(4));
        Duration(new Mp4Builder { MediaUnits = 150_000 }).ShouldBe(TimeSpan.FromSeconds(5));
        Duration(new Mp4Builder { MovieScale = uint.MaxValue, MovieUnits = uint.MaxValue, TrackUnits = 0 }).ShouldBe(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void A_header_without_a_duration_or_a_time_scale_is_refused()
    {
        Refusal(new Mp4Builder { MovieUnits = 0 }).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(new Mp4Builder { MovieScale = 0 }).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(new Mp4Builder { MediaUnits = 0 }).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(new Mp4Builder { MediaScale = 0 }).ShouldBe(VideoRefusalReason.Unreadable);
    }

    [Theory]
    [InlineData(1920, 1080, true)]
    [InlineData(608, 1080, true)]
    [InlineData(1921, 1080, false)]
    [InlineData(1920, 1081, false)]
    [InlineData(1080, 1920, false)]
    public void The_frame_may_be_1920_by_1080(ushort width, ushort height, bool accepted)
    {
        var file = new Mp4Builder { CodedSize = (width, height), TrackSize = ((uint)width << 16, (uint)height << 16) };

        VideoInspectionResult expected = accepted
            ? new VideoInspectionResult.Accepted(TimeSpan.FromSeconds(2), width, height, file.Build().Length)
            : new VideoInspectionResult.Refused(VideoRefusalReason.TooWideOrTall);
        Mp4Inspector.Inspect(file.Build()).ShouldBe(expected);
    }

    [Fact]
    public void The_larger_of_the_track_header_and_the_sample_entry_counts()
    {
        Refusal(new Mp4Builder { TrackSize = (1921u << 16, 360u << 16) }).ShouldBe(VideoRefusalReason.TooWideOrTall);
        Refusal(new Mp4Builder { TrackSize = (640u << 16, 1081u << 16) }).ShouldBe(VideoRefusalReason.TooWideOrTall);
        Refusal(new Mp4Builder { CodedSize = (1921, 360) }).ShouldBe(VideoRefusalReason.TooWideOrTall);
        Refusal(new Mp4Builder { CodedSize = (640, 1081) }).ShouldBe(VideoRefusalReason.TooWideOrTall);
        Size(new Mp4Builder { TrackSize = (0, 0) }).ShouldBe((640, 360));
        Size(new Mp4Builder { CodedSize = (0, 0) }).ShouldBe((640, 360));
    }

    [Fact]
    public void A_part_of_a_pixel_counts_as_one()
    {
        Size(new Mp4Builder { TrackSize = ((640u << 16) + 1, 360u << 16) }).ShouldBe((641, 360));
        Refusal(new Mp4Builder { TrackSize = ((1920u << 16) + 1, 360u << 16) }).ShouldBe(VideoRefusalReason.TooWideOrTall);
        Refusal(new Mp4Builder { TrackSize = (uint.MaxValue, uint.MaxValue) }).ShouldBe(VideoRefusalReason.TooWideOrTall);
    }

    [Fact]
    public void A_video_with_no_width_or_no_height_is_refused()
    {
        Refusal(new Mp4Builder { TrackSize = (0, 360u << 16), CodedSize = (0, 360) }).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(new Mp4Builder { TrackSize = (640u << 16, 0), CodedSize = (640, 0) }).ShouldBe(VideoRefusalReason.Unreadable);
    }

    [Fact]
    public void A_video_turned_a_quarter_is_judged_as_it_is_shown()
    {
        // A phone films portrait video as landscape frames with a turn, so 1920 by 1080 turned is 1080 by 1920.
        var landscape = new Mp4Builder { CodedSize = (1920, 1080), TrackSize = (1920u << 16, 1080u << 16) };
        var portrait = new Mp4Builder { CodedSize = (1080, 1920), TrackSize = (1080u << 16, 1920u << 16) };

        Refusal(landscape with { Matrix = QuarterTurn }).ShouldBe(VideoRefusalReason.TooWideOrTall);
        Refusal(landscape with { Matrix = QuarterTurnBack }).ShouldBe(VideoRefusalReason.TooWideOrTall);
        Size(landscape with { Matrix = HalfTurn }).ShouldBe((1920, 1080));
        Size(portrait with { Matrix = QuarterTurn }).ShouldBe((1920, 1080));
        Size(portrait with { Matrix = QuarterTurnBack, HeaderVersion = 1 }).ShouldBe((1920, 1080));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void A_matrix_that_is_not_a_quarter_turn_leaves_the_size_alone(int entry)
    {
        // Each of the four entries that make a quarter turn, changed on its own.
        int[] matrix = [.. QuarterTurn];
        matrix[entry] = matrix[entry] == 0 ? 0x10000 : 0;

        Size(new Mp4Builder { Matrix = matrix }).ShouldBe((640, 360));
    }

    [Fact]
    public void Sound_is_refused_and_named_before_the_second_track_is()
    {
        Refusal(new Mp4Builder { InMovie = new Mp4Builder { Handler = "soun", Codec = "mp4a" }.Track() }).ShouldBe(VideoRefusalReason.HasAudio);
        Refusal(new Mp4Builder { Handler = "soun" }).ShouldBe(VideoRefusalReason.HasAudio);
        Refusal(new Mp4Builder { Handler = "soun", InMovie = new Mp4Builder().Track() }).ShouldBe(VideoRefusalReason.HasAudio);
    }

    [Fact]
    public void A_refused_thing_that_appears_twice_does_not_cancel_out()
    {
        var sound = new Mp4Builder { Handler = "soun", Codec = "mp4a" }.Track();
        Refusal(new Mp4Builder { InMovie = Join(sound, sound) }).ShouldBe(VideoRefusalReason.HasAudio);

        foreach (var twice in new[]
        {
            Box("udta", Box("©xyz"), Box("©xyz")),
            Box("meta", Keys(LocationKey, LocationKey)),
            Box("meta", Box("ilst", Box("©xyz"), Box("©xyz"))),
        })
        {
            Refusal(new Mp4Builder { InMovie = twice }).ShouldBe(VideoRefusalReason.HasLocationMetadata, Convert.ToHexString(twice));
        }
    }

    [Theory]
    [InlineData("vide")]
    [InlineData("tmcd")]
    [InlineData("text")]
    public void A_second_track_of_any_other_kind_is_refused(string handler) =>
        Refusal(new Mp4Builder { InMovie = new Mp4Builder { Handler = handler }.Track() }).ShouldBe(VideoRefusalReason.MoreThanOneTrack);

    public static TheoryData<string, byte[]> LocationBoxes => new()
    {
        { "QuickTime position", Box("udta", Box("©xyz", new byte[8])) },
        { "3GPP location", Box("udta", Box("loci", new byte[8])) },
        { "after another box", Box("udta", Box("©mak", new byte[8]), Box("©xyz", new byte[8])) },
        { "before QuickTime's closing zero", Box("udta", Box("©xyz", new byte[8]), new byte[4]) },
        { "key in an ISO metadata box in user data", Box("udta", Box("meta", new byte[4], Keys(LocationKey))) },
        { "key in a QuickTime metadata box in user data", Box("udta", Box("meta", Box("hdlr", new byte[24]), Keys(LocationKey))) },
        { "key in an ISO metadata box", Box("meta", new byte[4], Keys(LocationKey)) },
        { "key in a QuickTime metadata box", Box("meta", Keys(LocationKey)) },
        { "second key", Box("meta", Keys("com.apple.quicktime.make", LocationKey)) },
        { "place name", Box("meta", Keys("com.apple.quicktime.location.name")) },
        { "item", Box("meta", new byte[4], Box("ilst", Box("©nam", new byte[8]), Box("©xyz", new byte[8]))) },
        { "3GPP item", Box("meta", Box("ilst", Box("loci", new byte[8]))) },
    };

    [Theory]
    [MemberData(nameof(LocationBoxes))]
    public void Location_metadata_is_refused_wherever_a_file_can_carry_it(string what, byte[] box)
    {
        Refusal(new Mp4Builder { InMovie = box }).ShouldBe(VideoRefusalReason.HasLocationMetadata, $"{what}, in the movie");
        Refusal(new Mp4Builder { InTrack = box }).ShouldBe(VideoRefusalReason.HasLocationMetadata, $"{what}, in the track");
        if (box.AsSpan(4, 4).SequenceEqual("meta"u8))
        {
            Refusal(new Mp4Builder { AfterMovie = box }).ShouldBe(VideoRefusalReason.HasLocationMetadata, $"{what}, in the file");
            Refusal(new Mp4Builder { AfterFileType = box }).ShouldBe(VideoRefusalReason.HasLocationMetadata, $"{what}, before the movie");
        }
    }

    [Fact]
    public void Other_metadata_is_accepted()
    {
        IsAccepted(new Mp4Builder { InMovie = Box("udta", Box("©too", new byte[8]), new byte[4]) }).ShouldBeTrue();
        IsAccepted(new Mp4Builder { InMovie = Box("udta") }).ShouldBeTrue();
        IsAccepted(new Mp4Builder { InMovie = Box("meta") }).ShouldBeTrue();
        IsAccepted(new Mp4Builder { InTrack = Box("meta", new byte[4], Keys("com.apple.quicktime.model")) }).ShouldBeTrue();
        IsAccepted(new Mp4Builder { AfterMovie = Box("free", Box("©xyz")) }).ShouldBeTrue("a free box holds nothing");
    }

    [Fact]
    public void Damaged_metadata_is_refused()
    {
        foreach (var damaged in new[]
        {
            Box("udta", new byte[3]),
            Box("udta", new byte[5]),
            Box("udta", new byte[8]),
            Box("udta", Box("free"), [0, 0, 0, 1]),
            Box("udta", Box("meta", Header(9, "keys"))),
            Box("meta", new byte[4], Header(7, "free")),
            Box("meta", Box("keys", new byte[7])),
            Box("meta", Box("keys", new byte[8], Header(9, "mdta"))),
            Box("meta", Box("ilst", Header(9, "free"))),
        })
        {
            Refusal(new Mp4Builder { InMovie = damaged }).ShouldBe(VideoRefusalReason.Unreadable, Convert.ToHexString(damaged));
            Refusal(new Mp4Builder { InTrack = damaged }).ShouldBe(VideoRefusalReason.Unreadable, Convert.ToHexString(damaged));
        }

        Refusal(new Mp4Builder { AfterMovie = Box("meta", Box("keys", new byte[7])) }).ShouldBe(VideoRefusalReason.Unreadable);
    }

    [Theory]
    [InlineData("isom", "")]
    [InlineData("iso2", "")]
    [InlineData("iso6", "")]
    [InlineData("mp41", "")]
    [InlineData("mp42", "")]
    [InlineData("avc1", "")]
    [InlineData("M4V ", "M4V mp42")]
    [InlineData("qt  ", "qt  xxxxiso4")]
    public void An_mp4_brand_may_be_the_major_one_or_any_compatible_one(string major, string compatible) =>
        IsAccepted(new Mp4Builder { FileType = Box("ftyp", Chars(major), U32(0), Chars(compatible)) }).ShouldBeTrue();

    [Theory]
    [InlineData("qt  ", "qt  ")]
    [InlineData("avif", "avifmif1miaf")]
    [InlineData("heic", "heicmif1")]
    [InlineData("iso1", "")]
    [InlineData("iso7", "")]
    [InlineData("ISO2", "")]
    [InlineData("qt  ", "xxisom")]
    [InlineData("qt  ", "iso")]
    public void A_file_with_no_mp4_brand_is_not_an_mp4(string major, string compatible) =>
        Refusal(new Mp4Builder { FileType = Box("ftyp", Chars(major), U32(0), Chars(compatible)) }).ShouldBe(VideoRefusalReason.NotMp4);

    [Fact]
    public void A_file_that_does_not_start_with_its_file_type_is_not_an_mp4()
    {
        var builder = new Mp4Builder();

        Refusal([]).ShouldBe(VideoRefusalReason.NotMp4);
        Refusal(Chars("<!doctype html><script>alert(1)</script>")).ShouldBe(VideoRefusalReason.NotMp4);
        Refusal(Join(Chars("<!-- -->"), builder.Build())).ShouldBe(VideoRefusalReason.NotMp4);
        Refusal(builder with { FileType = [] }).ShouldBe(VideoRefusalReason.NotMp4);
        Refusal(builder with { FileType = Join(Box("free"), builder.FileType) }).ShouldBe(VideoRefusalReason.NotMp4);
        Refusal(builder with { FileType = Box("ftyp", Chars("isom"), new byte[3]) }).ShouldBe(VideoRefusalReason.NotMp4);
        Refusal(Header(uint.MaxValue, "ftyp")).ShouldBe(VideoRefusalReason.NotMp4);
    }

    [Fact]
    public void Markup_inside_a_valid_video_is_not_the_readers_to_judge()
    {
        // Threat model 0003, V1: video/mp4 with nosniff is what keeps these bytes from running.
        var markup = Chars("<!doctype html><script>alert(1)</script>");

        IsAccepted(new Mp4Builder { AfterFileType = Box("free", markup) }).ShouldBeTrue();
        IsAccepted(new Mp4Builder { AfterMovie = Box("mdat", markup) }).ShouldBeTrue();
    }

    [Fact]
    public void A_missing_box_is_refused()
    {
        var b = new Mp4Builder();
        var information = b.MediaInformation();

        foreach (var movie in new[]
        {
            [],
            Box("moov"),
            Box("moov", b.MovieHeader()),
            Box("moov", b.Track()),
            Box("moov", b.MovieHeader(), Box("trak")),
            Box("moov", b.MovieHeader(), Box("trak", b.Media())),
            Box("moov", b.MovieHeader(), Box("trak", b.TrackHeader())),
            Box("moov", b.MovieHeader(), Box("trak", b.TrackHeader(), Box("mdia", b.HandlerBox(), information))),
            Box("moov", b.MovieHeader(), Box("trak", b.TrackHeader(), Box("mdia", b.MediaHeader(), information))),
            Box("moov", b.MovieHeader(), Box("trak", b.TrackHeader(), Box("mdia", b.MediaHeader(), b.HandlerBox()))),
            WithInformation(Box("minf")),
            WithInformation(Box("minf", Box("stbl"))),
            WithInformation(Box("minf", Box("stbl", Box("stsd", new byte[8])))),
            WithInformation(Box("minf", Box("stbl", Box("stsd", new byte[4], U32(1))))),
        })
        {
            Refusal(Join(b.FileType, movie, b.AfterMovie)).ShouldBe(VideoRefusalReason.Unreadable, Convert.ToHexString(movie));
        }
    }

    [Fact]
    public void A_repeated_box_is_refused()
    {
        var b = new Mp4Builder();
        var table = Box("stbl", b.SampleDescriptions());

        Refusal(b with { AfterMovie = b.Movie() }).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(b with { InMovie = b.MovieHeader() }).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(b with { InTrack = b.TrackHeader() }).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(b with { InTrack = b.Media() }).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(b with { InMedia = b.MediaHeader() }).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(b with { InMedia = b.HandlerBox() }).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(b with { InMedia = b.MediaInformation() }).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(Join(b.FileType, WithInformation(Box("minf", table, table)))).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(Join(b.FileType, WithInformation(Box("minf", Box("stbl", b.SampleDescriptions(), b.SampleDescriptions()))))).ShouldBe(VideoRefusalReason.Unreadable);
    }

    [Theory]
    [InlineData("mvhd")]
    [InlineData("tkhd")]
    [InlineData("mdhd")]
    [InlineData("hdlr")]
    [InlineData("stsd")]
    [InlineData("avc1")]
    public void A_box_cut_short_is_refused_at_every_length(string type)
    {
        // The bytes each box must have before the reader can use it; one fewer is refused, and none reads past the end.
        foreach (var version in new byte[] { 0, 1 })
        {
            var b = new Mp4Builder { HeaderVersion = version };
            var full = type switch
            {
                "mvhd" => b.MovieHeader(),
                "tkhd" => b.TrackHeader(),
                "mdhd" => b.MediaHeader(),
                "hdlr" => b.HandlerBox(),
                "stsd" => b.SampleDescriptions(),
                _ => b.SampleEntry(),
            };
            var needed = (type, version) switch
            {
                ("mvhd" or "mdhd", 0) => 20,
                ("mvhd" or "mdhd", _) => 32,
                ("tkhd", 0) => 84,
                ("tkhd", _) => 96,
                ("hdlr", _) => 12,
                ("stsd", _) => full.Length - 8,
                _ => 28,
            };
            for (var length = 0; length <= needed; length++)
            {
                var file = Join(b.FileType, With(b, type, Box(type, full[8..(8 + length)])));
                (Mp4Inspector.Inspect(file) is VideoInspectionResult.Accepted).ShouldBe(length == needed, $"{type} version {version} with {length} bytes");
            }
        }
    }

    [Theory]
    [InlineData("mvhd")]
    [InlineData("tkhd")]
    [InlineData("mdhd")]
    public void A_header_version_that_does_not_exist_is_refused(string type)
    {
        var b = new Mp4Builder { HeaderVersion = 1 };
        var header = type switch
        {
            "mvhd" => b.MovieHeader(),
            "tkhd" => b.TrackHeader(),
            _ => b.MediaHeader(),
        };
        header[8] = 2;

        Refusal(Join(b.FileType, With(b, type, header))).ShouldBe(VideoRefusalReason.Unreadable);
    }

    [Fact]
    public void Fragmented_files_are_refused()
    {
        Refusal(new Mp4Builder { AfterMovie = Box("moof", new byte[8]) }).ShouldBe(VideoRefusalReason.Unreadable);
        Refusal(new Mp4Builder { InMovie = Box("mvex", new byte[8]) }).ShouldBe(VideoRefusalReason.Unreadable);
    }

    [Fact]
    public void A_box_whose_size_does_not_fit_is_refused()
    {
        foreach (var damaged in new[]
        {
            Header(0, "free")[..7],
            Header(2, "free"),
            Header(7, "free"),
            Header(9, "free"),
            Header(uint.MaxValue, "free"),
            Header(1, "free"),
            Join(Header(1, "free"), new byte[7]),
            Join(Header(1, "free"), U64(15)),
            Join(Header(1, "free"), U64(17)),
            Join(Header(1, "free"), U64(ulong.MaxValue)),
            Join(Header(1, "free"), U64(1UL << 32)),
        })
        {
            Refusal(new Mp4Builder { AfterMovie = damaged }).ShouldBe(VideoRefusalReason.Unreadable, Convert.ToHexString(damaged));
            Refusal(new Mp4Builder { InMovie = damaged }).ShouldBe(VideoRefusalReason.Unreadable, Convert.ToHexString(damaged));
            Refusal(new Mp4Builder { InTrack = damaged }).ShouldBe(VideoRefusalReason.Unreadable, Convert.ToHexString(damaged));
            Refusal(new Mp4Builder { InMedia = damaged }).ShouldBe(VideoRefusalReason.Unreadable, Convert.ToHexString(damaged));
        }
    }

    [Fact]
    public void The_long_and_the_open_ended_forms_of_a_box_are_read()
    {
        var b = new Mp4Builder();

        IsAccepted(b with { AfterMovie = LongBox("mdat", new byte[4]) }).ShouldBeTrue();
        IsAccepted(b with { AfterMovie = LongBox("mdat", []) }).ShouldBeTrue();
        IsAccepted(b with { AfterMovie = Join(Header(0, "mdat"), new byte[4]) }).ShouldBeTrue("a last box of size 0 runs to the end of the file");
        Refusal(b with { AfterMovie = LongBox("meta", Keys(LocationKey)) }).ShouldBe(VideoRefusalReason.HasLocationMetadata);
        Refusal(b with { InMovie = Header(0, "free") }).ShouldBe(VideoRefusalReason.Unreadable, "size 0 means nothing inside another box");
    }

    [Fact]
    public void The_most_boxes_a_file_may_have_is_512_wherever_they_are()
    {
        // ftyp, moov, mvhd, trak, tkhd, mdia, mdhd, hdlr, minf, vmhd, stbl, stsd, stts and avc1.
        const int inThePlainFile = 14;
        byte[] Free(int count) => Join([.. Enumerable.Repeat(Box("free"), count)]);

        // Each place, and the boxes it adds around the ones counted.
        var plain = new Mp4Builder { AfterMovie = [] };
        var places = new (string Name, int Around, Func<int, Mp4Builder> With)[]
        {
            ("file", 0, count => plain with { AfterMovie = Free(count) }),
            ("moov", 0, count => plain with { InMovie = Free(count) }),
            ("trak", 0, count => plain with { InTrack = Free(count) }),
            ("mdia", 0, count => plain with { InMedia = Free(count) }),
            ("udta", 1, count => plain with { InMovie = Box("udta", Free(count)) }),
            ("meta", 1, count => plain with { InMovie = Box("meta", Free(count)) }),
            ("keys", 2, count => plain with { InMovie = Box("meta", Keys([.. Enumerable.Repeat("a", count)])) }),
            ("ilst", 2, count => plain with { InMovie = Box("meta", Box("ilst", Free(count))) }),
            ("everywhere", 0, count => plain with { InMedia = Free(100), InTrack = Free(100), InMovie = Free(100), AfterMovie = Free(count - 300) }),
        };
        foreach (var (name, around, with) in places)
        {
            var most = Mp4Inspector.MaxBoxes - inThePlainFile - around;
            IsAccepted(with(most)).ShouldBeTrue(name);
            Refusal(with(most + 1)).ShouldBe(VideoRefusalReason.Unreadable, name);
        }
    }

    // Generated files.

    private static readonly Gen<Mp4Builder> WithinTheLimits =
        Gen.Select(Gen.UInt[1, uint.MaxValue], Gen.UInt[1, uint.MaxValue], Gen.Double[0, 1], Gen.Int[1, 1920], Gen.Int[1, 1080], Gen.Byte[0, 1])
            .Select((movieScale, mediaScale, part, width, height, version) => new Mp4Builder
            {
                HeaderVersion = version,
                MovieScale = movieScale,
                MovieUnits = Units(movieScale, part, version),
                TrackUnits = Units(movieScale, part, version),
                MediaScale = mediaScale,
                MediaUnits = Units(mediaScale, part, version),
                CodedSize = ((ushort)width, (ushort)height),
                TrackSize = ((uint)width << 16, (uint)height << 16),
            });

    /// <summary>A part of 20 seconds in units of this scale, at least one, and no more than the header's version can hold.</summary>
    private static ulong Units(uint scale, double part, byte version) =>
        Math.Clamp((ulong)(20.0 * scale * part), 1, version == 1 ? 20UL * scale : Math.Min(20UL * scale, uint.MaxValue));

    [Fact]
    public void Every_file_within_the_limits_is_accepted_and_one_past_any_limit_is_refused_for_it()
    {
        WithinTheLimits.Sample(
            file =>
            {
                Size(file).ShouldBe((file.CodedSize.Width, file.CodedSize.Height));
                Duration(file).ShouldBeLessThanOrEqualTo(TimeSpan.FromSeconds(20));

                var v1 = file with { HeaderVersion = 1 };
                Refusal(v1 with { MovieUnits = (20UL * file.MovieScale) + 1 }).ShouldBe(VideoRefusalReason.TooLong);
                Refusal(v1 with { TrackUnits = (20UL * file.MovieScale) + 1 }).ShouldBe(VideoRefusalReason.TooLong);
                Refusal(v1 with { MediaUnits = (20UL * file.MediaScale) + 1 }).ShouldBe(VideoRefusalReason.TooLong);
                Refusal(file with { CodedSize = (1921, file.CodedSize.Height) }).ShouldBe(VideoRefusalReason.TooWideOrTall);
                Refusal(file with { CodedSize = (file.CodedSize.Width, 1081) }).ShouldBe(VideoRefusalReason.TooWideOrTall);
            },
            iter: 2_000);
    }

    /// <summary>Trees of real box types at any place, with sizes that are mostly right and sometimes hostile.</summary>
    private static readonly Gen<byte[]> HostileBoxes = Gen.Recursive<byte[]>((depth, inner) =>
        Gen.Select(
                OneOf("moov", "mvhd", "trak", "tkhd", "mdia", "mdhd", "hdlr", "minf", "stbl", "stsd", "avc1", "udta", "meta", "keys", "ilst", "©xyz", "free", "moof", "mvex"),
                Gen.Frequency((8, Gen.Const(-1L)), (1, OneOf(0L, 1L, 7L, 8L, 0x7FFFFFFFL, 0xFFFFFFFFL)), (1, Gen.UInt.Select(size => (long)size))),
                Gen.Byte.Array[0, 40],
                depth > 6 ? Gen.Const(Array.Empty<byte[]>()) : inner.Array[0, 4])
            .Select((type, size, bytes, children) =>
            {
                var box = Box(type, bytes, Join(children));
                return size < 0 ? box : Join(U32((uint)size), box[4..]);
            }));

    [Fact]
    public void Hostile_structures_are_judged_without_throwing()
    {
        var builder = new Mp4Builder();
        HostileBoxes.Array[0, 5].Sample(
            boxes =>
            {
                var hostile = Join(boxes);
                Mp4Inspector.Inspect(Join(builder.FileType, hostile)).ShouldNotBeNull();
                Mp4Inspector.Inspect((builder with { InMovie = hostile }).Build()).ShouldNotBeNull();
                Mp4Inspector.Inspect((builder with { InTrack = hostile }).Build()).ShouldNotBeNull();
                Mp4Inspector.Inspect((builder with { InMedia = hostile }).Build()).ShouldNotBeNull();
            },
            iter: 5_000);
    }

    [Fact]
    public void A_valid_file_with_any_bytes_overwritten_or_cut_is_judged_without_throwing()
    {
        var file = (new Mp4Builder { InMovie = Box("udta", Box("meta", new byte[4], Keys("a"))), InTrack = Box("meta", Box("ilst", Box("free"))) }).Build();
        Gen.Select(Gen.Select(Gen.Int[0, file.Length - 1], Gen.OneOf(Gen.Byte, OneOf<byte>(0, 1, 8, 0x7F, 0xFF))).Array[1, 6], Gen.Int[0, file.Length])
            .Sample(
                (changes, length) =>
                {
                    byte[] damaged = [.. file];
                    foreach (var (at, value) in changes)
                    {
                        damaged[at] = value;
                    }

                    Mp4Inspector.Inspect(damaged).ShouldNotBeNull();
                    Mp4Inspector.Inspect(damaged.AsSpan(0, length)).ShouldNotBeNull();
                },
                iter: 5_000);
    }

    [Fact]
    public void Any_bytes_are_judged_without_throwing()
    {
        var fileType = new Mp4Builder().FileType;
        Gen.Byte.Array[0, 400].Sample(
            bytes =>
            {
                Mp4Inspector.Inspect(bytes).ShouldNotBeNull();
                Mp4Inspector.Inspect(Join(fileType, bytes)).ShouldNotBeNull();
            },
            iter: 5_000);
    }

    [Fact]
    public void The_reader_allocates_next_to_nothing_whatever_sizes_a_file_states()
    {
        // ES-047: a stated size of 4 GB costs no memory. The allowance is the reader's own state and the result.
        var file = new Mp4Builder { InMovie = Header(uint.MaxValue, "udta"), AfterMovie = new byte[1_000_000] }.Build();
        Mp4Inspector.Inspect(file);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = Mp4Inspector.Inspect(file);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        result.ShouldBe(new VideoInspectionResult.Refused(VideoRefusalReason.Unreadable));
        allocated.ShouldBeLessThan(4_096);
    }

    private static Gen<T> OneOf<T>(params T[] values) => Gen.Int[0, values.Length - 1].Select(index => values[index]);

    private static byte[] Keys(params string[] names) =>
        Box("keys", new byte[4], U32((uint)names.Length), Join([.. names.Select(name => Box("mdta", Chars(name)))]));

    /// <summary>The movie box of a plain file with another media information box.</summary>
    private static byte[] WithInformation(byte[] information)
    {
        var b = new Mp4Builder();
        return Box("moov", b.MovieHeader(), Box("trak", b.TrackHeader(), Box("mdia", b.MediaHeader(), b.HandlerBox(), information)));
    }

    /// <summary>The movie box of a file with one of its boxes replaced.</summary>
    private static byte[] With(Mp4Builder b, string type, byte[] replacement)
    {
        byte[] Or(string which, byte[] own) => which == type ? replacement : own;
        var descriptions = type == "avc1" ? Box("stsd", new byte[4], U32(1), replacement) : Or("stsd", b.SampleDescriptions());
        return Box(
            "moov",
            Or("mvhd", b.MovieHeader()),
            Box("trak", Or("tkhd", b.TrackHeader()), Box("mdia", Or("mdhd", b.MediaHeader()), Or("hdlr", b.HandlerBox()), Box("minf", Box("stbl", descriptions)))));
    }

    private static VideoRefusalReason Refusal(Mp4Builder file) => Refusal(file.Build());

    private static VideoRefusalReason Refusal(byte[] file) =>
        Mp4Inspector.Inspect(file).ShouldBeOfType<VideoInspectionResult.Refused>().Reason;

    private static bool IsAccepted(Mp4Builder file) => Mp4Inspector.Inspect(file.Build()) is VideoInspectionResult.Accepted;

    private static VideoInspectionResult.Accepted Accepted(Mp4Builder file) =>
        Mp4Inspector.Inspect(file.Build()).ShouldBeOfType<VideoInspectionResult.Accepted>();

    private static TimeSpan Duration(Mp4Builder file) => Accepted(file).Duration;

    private static (int Width, int Height) Size(Mp4Builder file) => (Accepted(file).Width, Accepted(file).Height);
}
