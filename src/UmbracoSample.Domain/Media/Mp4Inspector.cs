using System.Buffers.Binary;

namespace UmbracoSample.Domain.Media;

/// <summary>
/// Reads just enough of an uploaded MP4 (ISO/IEC 14496-12) to hold it to <see cref="VideoLimits"/> (ADR 0039, threat model
/// 0003). The bytes are untrusted, so the reader never throws, never allocates by a size the file states, checks every
/// size against the bytes that are left before using it, and refuses whatever it cannot read (ES-026, ES-047). It opens
/// only the boxes it knows, at fixed places, so nothing in the file can make it recurse; the deepest it goes is the sample
/// entry, inside <c>moov/trak/mdia/minf/stbl/stsd</c>.
/// It checks structure, not pictures: bytes of any kind may sit in the media data, and serving the file as
/// <c>video/mp4</c> with <c>nosniff</c> is what keeps those from running (threat model 0003, V1).
/// </summary>
public static class Mp4Inspector
{
    /// <summary>The most boxes and metadata keys one file may have. A plain one-track export has about 30.</summary>
    public const int MaxBoxes = 512;

    /// <summary>Inspects a whole file. A caller that stops reading early passes more than <see cref="VideoLimits.MaxBytes"/> bytes.</summary>
    public static VideoInspectionResult Inspect(ReadOnlySpan<byte> file)
    {
        if (file.Length > VideoLimits.MaxBytes)
        {
            return new VideoInspectionResult.Refused(VideoRefusalReason.TooLarge);
        }

        if (!StartsAsMp4(file))
        {
            return new VideoInspectionResult.Refused(VideoRefusalReason.NotMp4);
        }

        var movie = new Movie();
        return movie.TryRead(file)
            ? movie.Judge(file.Length)
            : new VideoInspectionResult.Refused(VideoRefusalReason.Unreadable);
    }

    /// <summary>
    /// True when the file's first bytes are a complete file type box that names an MP4 brand. It must be first, so a file
    /// that starts with markup or script is never taken for a video.
    /// </summary>
    private static bool StartsAsMp4(ReadOnlySpan<byte> file)
    {
        var budget = new Budget();
        var boxes = new Boxes(file, budget, Ending.OpenBox);
        if (!boxes.Next() || !boxes.Is("ftyp"u8) || boxes.Payload.Length < 8)
        {
            return false;
        }

        // The major brand, a version, then the compatible brands, four bytes each.
        if (IsMp4Brand(boxes.Payload[..4]))
        {
            return true;
        }

        for (var brands = boxes.Payload[8..]; brands.Length >= 4; brands = brands[4..])
        {
            if (IsMp4Brand(brands[..4]))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsMp4Brand(ReadOnlySpan<byte> brand) =>
        brand.SequenceEqual("isom"u8)
        || (brand[..3].SequenceEqual("iso"u8) && brand[3] is >= (byte)'2' and <= (byte)'6')
        || brand.SequenceEqual("mp41"u8)
        || brand.SequenceEqual("mp42"u8)
        || brand.SequenceEqual("avc1"u8);

    /// <summary>A length of time as a file states it: a count of units, and how many units make a second.</summary>
    private readonly record struct Duration(ulong Units, uint PerSecond)
    {
        /// <summary>Whether it is over the limit, in whole numbers: 20 × a 32-bit scale always fits.</summary>
        public bool IsTooLong => Units > (ulong)VideoLimits.MaxSeconds * PerSecond;

        /// <summary>Exact for any duration within the limit: the units are then under 2^37, and 2^37 × 10^7 fits.</summary>
        public TimeSpan ToTimeSpan() => TimeSpan.FromTicks((long)(Units * TimeSpan.TicksPerSecond / PerSecond));
    }

    /// <summary>What a list of boxes may end with, besides its last box.</summary>
    private enum Ending
    {
        /// <summary>Nothing: the last box ends where its container does.</summary>
        None,

        /// <summary>At the top level, a box of size 0, which runs to the end of the file.</summary>
        OpenBox,

        /// <summary>In user data, a 32-bit zero, which QuickTime writes.</summary>
        Zero,
    }

    /// <summary>How many more boxes the file may have, shared by every list of boxes in it.</summary>
    private sealed class Budget
    {
        private int _left = MaxBoxes;

        public bool TrySpend() => _left-- > 0;
    }

    /// <summary>
    /// Steps through the boxes of one container. Each box is a 32-bit size that counts itself, a four-letter type and a
    /// payload; a size of 1 means that a 64-bit size follows the type.
    /// </summary>
    private ref struct Boxes
    {
        private const int HeaderLength = 8;
        private const int LongHeaderLength = 16;

        private readonly Budget _budget;
        private readonly Ending _ending;
        private ReadOnlySpan<byte> _rest;
        private ReadOnlySpan<byte> _type;

        /// <summary>Starts before the first box.</summary>
        /// <param name="container">The bytes that hold the boxes.</param>
        /// <param name="budget">How many more boxes the file may have, spent here.</param>
        /// <param name="ending">How the list may end.</param>
        public Boxes(ReadOnlySpan<byte> container, Budget budget, Ending ending = Ending.None)
        {
            _rest = container;
            _budget = budget;
            _ending = ending;
        }

        public ReadOnlySpan<byte> Payload { get; private set; }

        /// <summary>True once a header was damaged, stated more bytes than are left, or was one box too many.</summary>
        public bool Failed { get; private set; }

        public readonly bool Is(ReadOnlySpan<byte> type) => _type.SequenceEqual(type);

        /// <summary>Moves to the next box; false at the end, and on a failure, which <see cref="Failed"/> tells apart.</summary>
        public bool Next()
        {
            if (_rest.IsEmpty || (_ending == Ending.Zero && _rest.SequenceEqual("\0\0\0\0"u8)))
            {
                return false;
            }

            if (_rest.Length < HeaderLength || !_budget.TrySpend())
            {
                return Fail();
            }

            var header = HeaderLength;
            ulong size = BinaryPrimitives.ReadUInt32BigEndian(_rest);
            if (size == 0 && _ending == Ending.OpenBox)
            {
                size = (ulong)_rest.Length;
            }
            else if (size == 1)
            {
                if (_rest.Length < LongHeaderLength)
                {
                    return Fail();
                }

                header = LongHeaderLength;
                size = BinaryPrimitives.ReadUInt64BigEndian(_rest[HeaderLength..]);
            }

            if (size < (ulong)header || size > (ulong)_rest.Length)
            {
                return Fail();
            }

            // Now no larger than the bytes that are left, so it fits an int.
            var length = (int)size;
            _type = _rest[4..HeaderLength];
            Payload = _rest[header..length];
            _rest = _rest[length..];
            return true;
        }

        private bool Fail()
        {
            Failed = true;
            _rest = default;
            return false;
        }
    }

    /// <summary>What the reader has gathered about the file so far.</summary>
    private sealed class Movie
    {
        private readonly Budget _budget = new();
        private Duration _movieDuration;
        private ulong _trackUnits;
        private Duration _mediaDuration;
        private int _tracks;
        private bool _hasAudio;
        private bool _hasLocation;
        private bool _isH264;
        private int _width;
        private int _height;

        /// <summary>Reads the file's boxes; false when the file is damaged, fragmented or beyond the reader's bounds.</summary>
        public bool TryRead(ReadOnlySpan<byte> file)
        {
            var seenMovie = false;
            var boxes = new Boxes(file, _budget, Ending.OpenBox);
            while (boxes.Next())
            {
                if (boxes.Is("moov"u8))
                {
                    if (seenMovie || !TryReadMovie(boxes.Payload))
                    {
                        return false;
                    }

                    seenMovie = true;
                }
                else if (boxes.Is("moof"u8) || (boxes.Is("meta"u8) && !TryReadMetadata(boxes.Payload)))
                {
                    // A fragmented file states no duration up front.
                    return false;
                }
            }

            return seenMovie && !boxes.Failed;
        }

        /// <summary>Holds a file that was read to the limits, naming the first it breaks.</summary>
        public VideoInspectionResult Judge(int length)
        {
            if (_hasAudio)
            {
                return Refuse(VideoRefusalReason.HasAudio);
            }

            if (_tracks > 1)
            {
                return Refuse(VideoRefusalReason.MoreThanOneTrack);
            }

            if (!_isH264)
            {
                return Refuse(VideoRefusalReason.NotH264);
            }

            if (_hasLocation)
            {
                return Refuse(VideoRefusalReason.HasLocationMetadata);
            }

            if (_width > VideoLimits.MaxWidth || _height > VideoLimits.MaxHeight)
            {
                return Refuse(VideoRefusalReason.TooWideOrTall);
            }

            // The track header counts in the movie's units, so the longer of the two can be compared directly.
            var shown = _movieDuration with { Units = Math.Max(_movieDuration.Units, _trackUnits) };
            if (shown.IsTooLong || _mediaDuration.IsTooLong)
            {
                return Refuse(VideoRefusalReason.TooLong);
            }

            var (a, b) = (shown.ToTimeSpan(), _mediaDuration.ToTimeSpan());
            return new VideoInspectionResult.Accepted(a > b ? a : b, _width, _height, length);
        }

        private static VideoInspectionResult.Refused Refuse(VideoRefusalReason reason) => new(reason);

        private bool TryReadMovie(ReadOnlySpan<byte> payload)
        {
            var seenHeader = false;
            var boxes = new Boxes(payload, _budget);
            while (boxes.Next())
            {
                if (boxes.Is("mvhd"u8))
                {
                    if (seenHeader || !TryReadTimes(boxes.Payload, out _movieDuration))
                    {
                        return false;
                    }

                    seenHeader = true;
                }
                else if (boxes.Is("mvex"u8)
                    || (boxes.Is("trak"u8) && !TryReadTrack(boxes.Payload))
                    || !TryReadIfMetadata(boxes))
                {
                    // mvex announces fragments.
                    return false;
                }
            }

            return seenHeader && _tracks > 0 && !boxes.Failed;
        }

        private bool TryReadTrack(ReadOnlySpan<byte> payload)
        {
            _tracks++;
            var seenHeader = false;
            var seenMedia = false;
            var rotated = false;
            var isVideo = false;
            var (width, height) = (0, 0);
            var (codedWidth, codedHeight) = (0, 0);
            var boxes = new Boxes(payload, _budget);
            while (boxes.Next())
            {
                if (boxes.Is("tkhd"u8))
                {
                    if (seenHeader || !TryReadTrackHeader(boxes.Payload, out rotated, out width, out height))
                    {
                        return false;
                    }

                    seenHeader = true;
                }
                else if (boxes.Is("mdia"u8))
                {
                    if (seenMedia || !TryReadMedia(boxes.Payload, out isVideo, out codedWidth, out codedHeight))
                    {
                        return false;
                    }

                    seenMedia = true;
                }
                else if (!TryReadIfMetadata(boxes))
                {
                    return false;
                }
            }

            if (boxes.Failed || !seenHeader || !seenMedia)
            {
                return false;
            }

            if (!isVideo)
            {
                return true;
            }

            // The larger of what the track header and the sample entry state, turned the way it is shown.
            (width, height) = (Math.Max(width, codedWidth), Math.Max(height, codedHeight));
            (_width, _height) = rotated ? (height, width) : (width, height);
            return width > 0 && height > 0;
        }

        /// <summary>The track header: its duration, its size as 16.16 fixed point, and its matrix, which can turn it a quarter.</summary>
        private bool TryReadTrackHeader(ReadOnlySpan<byte> payload, out bool rotated, out int width, out int height)
        {
            (rotated, width, height) = (false, 0, 0);
            if (payload.Length is 0 || payload[0] > 1)
            {
                return false;
            }

            var isLong = payload[0] == 1;
            var duration = isLong ? 28 : 20;
            var matrix = isLong ? 52 : 40;
            const int matrixLength = 36;
            if (payload.Length < matrix + matrixLength + 8)
            {
                return false;
            }

            var units = isLong
                ? BinaryPrimitives.ReadUInt64BigEndian(payload[duration..])
                : BinaryPrimitives.ReadUInt32BigEndian(payload[duration..]);
            _trackUnits = Math.Max(_trackUnits, units);

            // The matrix is a, b, u, c, d, v, x, y, w. A quarter turn either way leaves a and d zero.
            rotated = BinaryPrimitives.ReadInt32BigEndian(payload[matrix..]) == 0
                && BinaryPrimitives.ReadInt32BigEndian(payload[(matrix + 4)..]) != 0
                && BinaryPrimitives.ReadInt32BigEndian(payload[(matrix + 12)..]) != 0
                && BinaryPrimitives.ReadInt32BigEndian(payload[(matrix + 16)..]) == 0;
            width = WholePixels(payload[(matrix + matrixLength)..]);
            height = WholePixels(payload[(matrix + matrixLength + 4)..]);
            return true;
        }

        /// <summary>A 16.16 fixed-point length in whole pixels, a part of a pixel counting as one.</summary>
        private static int WholePixels(ReadOnlySpan<byte> value) =>
            (int)((BinaryPrimitives.ReadUInt32BigEndian(value) + 0xFFFFUL) >> 16);

        private bool TryReadMedia(ReadOnlySpan<byte> payload, out bool isVideo, out int width, out int height)
        {
            (isVideo, width, height) = (false, 0, 0);
            var seenHeader = false;
            var seenHandler = false;
            ReadOnlySpan<byte> information = default;
            var boxes = new Boxes(payload, _budget);
            while (boxes.Next())
            {
                if (boxes.Is("mdhd"u8))
                {
                    if (seenHeader || !TryReadTimes(boxes.Payload, out _mediaDuration))
                    {
                        return false;
                    }

                    seenHeader = true;
                }
                else if (boxes.Is("hdlr"u8))
                {
                    // Version and flags, a reserved word, then what kind of track this is.
                    if (seenHandler || boxes.Payload.Length < 12)
                    {
                        return false;
                    }

                    seenHandler = true;
                    var handler = boxes.Payload[8..12];
                    isVideo = handler.SequenceEqual("vide"u8);
                    _hasAudio |= handler.SequenceEqual("soun"u8);
                }
                else if (boxes.Is("minf"u8))
                {
                    if (!information.IsEmpty)
                    {
                        return false;
                    }

                    information = boxes.Payload;
                }
            }

            // Only a video track is read further: any other kind is refused for what it is.
            return seenHeader && seenHandler && !boxes.Failed
                && (!isVideo || TryReadSampleEntry(information, out width, out height));
        }

        /// <summary>
        /// The one sample entry of a video track, which names its codec and coded size. More than one entry means the
        /// picture can change codec part-way, so only a single H.264 entry counts as H.264.
        /// </summary>
        private bool TryReadSampleEntry(ReadOnlySpan<byte> information, out int width, out int height)
        {
            (width, height) = (0, 0);
            if (!TryFindOnly(information, "stbl"u8, out var table)
                || !TryFindOnly(table, "stsd"u8, out var descriptions)
                || descriptions.Length < 8)
            {
                return false;
            }

            var count = BinaryPrimitives.ReadUInt32BigEndian(descriptions[4..]);
            var entries = new Boxes(descriptions[8..], _budget);
            if (count == 0 || !entries.Next() || entries.Payload.Length < 28)
            {
                return false;
            }

            _isH264 = count == 1 && (entries.Is("avc1"u8) || entries.Is("avc3"u8));
            width = BinaryPrimitives.ReadUInt16BigEndian(entries.Payload[24..]);
            height = BinaryPrimitives.ReadUInt16BigEndian(entries.Payload[26..]);
            return true;
        }

        /// <summary>The payload of the only box of this type; false when there is none, more than one, or a damaged box.</summary>
        private bool TryFindOnly(ReadOnlySpan<byte> container, ReadOnlySpan<byte> type, out ReadOnlySpan<byte> payload)
        {
            payload = default;
            var found = 0;
            var boxes = new Boxes(container, _budget);
            while (boxes.Next())
            {
                if (boxes.Is(type))
                {
                    payload = boxes.Payload;
                    found++;
                }
            }

            return found == 1 && !boxes.Failed;
        }

        /// <summary>
        /// The time scale and duration of a movie or media header, which share a layout. Both must be above zero: a file
        /// that states no duration is one the limit cannot be checked on.
        /// </summary>
        private static bool TryReadTimes(ReadOnlySpan<byte> payload, out Duration duration)
        {
            duration = default;
            if (payload.Length is 0 || payload[0] > 1)
            {
                return false;
            }

            var isLong = payload[0] == 1;
            var scale = isLong ? 20 : 12;
            if (payload.Length < scale + (isLong ? 12 : 8))
            {
                return false;
            }

            var units = isLong
                ? BinaryPrimitives.ReadUInt64BigEndian(payload[(scale + 4)..])
                : BinaryPrimitives.ReadUInt32BigEndian(payload[(scale + 4)..]);
            duration = new Duration(units, BinaryPrimitives.ReadUInt32BigEndian(payload[scale..]));
            return duration is { Units: > 0, PerSecond: > 0 };
        }

        /// <summary>Reads the box when it is one that can hold metadata; true for any other box, which is passed over.</summary>
        private bool TryReadIfMetadata(Boxes box) =>
            box.Is("udta"u8) ? TryReadUserData(box.Payload)
            : !box.Is("meta"u8) || TryReadMetadata(box.Payload);

        private bool TryReadUserData(ReadOnlySpan<byte> payload)
        {
            var boxes = new Boxes(payload, _budget, Ending.Zero);
            while (boxes.Next())
            {
                _hasLocation |= IsLocation(boxes);
                if (boxes.Is("meta"u8) && !TryReadMetadata(boxes.Payload))
                {
                    return false;
                }
            }

            return !boxes.Failed;
        }

        /// <summary>
        /// A metadata box, in either form: ISO files put a version and flags, always zero, before the boxes inside;
        /// QuickTime files do not, and the size of a first box is never zero.
        /// </summary>
        private bool TryReadMetadata(ReadOnlySpan<byte> payload)
        {
            var boxes = new Boxes(payload.StartsWith("\0\0\0\0"u8) ? payload[4..] : payload, _budget);
            while (boxes.Next())
            {
                if ((boxes.Is("keys"u8) && !TryReadKeys(boxes.Payload))
                    || (boxes.Is("ilst"u8) && !TryReadItems(boxes.Payload)))
                {
                    return false;
                }
            }

            return !boxes.Failed;
        }

        /// <summary>The names of a QuickTime metadata list. Each is laid out as a box is, its namespace in place of a type.</summary>
        private bool TryReadKeys(ReadOnlySpan<byte> payload)
        {
            if (payload.Length < 8)
            {
                return false;
            }

            var keys = new Boxes(payload[8..], _budget);
            while (keys.Next())
            {
                // Its ISO 6709 position, and the keys beside it that give the place's name or the position's accuracy.
                _hasLocation |= keys.Payload.StartsWith("com.apple.quicktime.location."u8);
            }

            return !keys.Failed;
        }

        private bool TryReadItems(ReadOnlySpan<byte> payload)
        {
            var items = new Boxes(payload, _budget);
            while (items.Next())
            {
                _hasLocation |= IsLocation(items);
            }

            return !items.Failed;
        }

        /// <summary>The QuickTime (<c>©xyz</c>) and 3GPP (<c>loci</c>) location boxes.</summary>
        private static bool IsLocation(Boxes box) => box.Is([0xA9, (byte)'x', (byte)'y', (byte)'z']) || box.Is("loci"u8);
    }
}
