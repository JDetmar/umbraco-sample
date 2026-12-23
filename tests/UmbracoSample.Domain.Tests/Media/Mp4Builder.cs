using System.Buffers.Binary;
using System.Text;

namespace UmbracoSample.Domain.Tests.Media;

/// <summary>
/// Builds MP4 files box by box for the inspector's tests, valid by default, with each part replaceable. Written apart from
/// scripts/seed-video.mjs, which makes the corpus, so neither the inspector nor the corpus is checked against itself.
/// </summary>
internal sealed record Mp4Builder
{
    private static readonly int[] Upright = [0x10000, 0, 0, 0, 0x10000, 0, 0, 0, 0x40000000];

    public byte[] FileType { get; init; } = Box("ftyp", Chars("isom"), U32(0), Chars("isommp42"));

    /// <summary>1 for the 64-bit forms of the movie, track and media headers.</summary>
    public byte HeaderVersion { get; init; }

    public uint MovieScale { get; init; } = 600;

    public ulong MovieUnits { get; init; } = 1200;

    public ulong TrackUnits { get; init; } = 1200;

    public uint MediaScale { get; init; } = 30_000;

    public ulong MediaUnits { get; init; } = 60_000;

    /// <summary>The track header's size, as 16.16 fixed point.</summary>
    public (uint Width, uint Height) TrackSize { get; init; } = (640u << 16, 360u << 16);

    public (ushort Width, ushort Height) CodedSize { get; init; } = (640, 360);

    public int[] Matrix { get; init; } = Upright;

    public string Handler { get; init; } = "vide";

    public string Codec { get; init; } = "avc1";

    public uint SampleEntries { get; init; } = 1;

    public byte[] AfterFileType { get; init; } = [];

    public byte[] InMovie { get; init; } = [];

    public byte[] InTrack { get; init; } = [];

    public byte[] InMedia { get; init; } = [];

    public byte[] AfterMovie { get; init; } = Box("mdat", new byte[16]);

    public byte[] MovieHeader() => Box("mvhd", Times(MovieScale, MovieUnits), new byte[80]);

    public byte[] TrackHeader() => Box(
        "tkhd",
        HeaderVersion == 1 ? Join([1, 0, 0, 3], new byte[16], U32(1), new byte[4], U64(TrackUnits)) : Join([0, 0, 0, 3], new byte[8], U32(1), new byte[4], U32((uint)TrackUnits)),
        new byte[16],
        Join([.. Matrix.Select(value => U32(unchecked((uint)value)))]),
        U32(TrackSize.Width),
        U32(TrackSize.Height));

    public byte[] MediaHeader() => Box("mdhd", Times(MediaScale, MediaUnits), new byte[4]);

    public byte[] HandlerBox() => Box("hdlr", new byte[8], Chars(Handler), new byte[13]);

    public byte[] SampleEntry() => Box(Codec, new byte[24], U16(CodedSize.Width), U16(CodedSize.Height), new byte[50]);

    public byte[] SampleDescriptions() => Box("stsd", new byte[4], U32(SampleEntries), Join([.. Enumerable.Repeat(SampleEntry(), (int)SampleEntries)]));

    public byte[] MediaInformation() => Box("minf", Box("vmhd", new byte[12]), Box("stbl", SampleDescriptions(), Box("stts", new byte[8])));

    public byte[] Media() => Box("mdia", MediaHeader(), HandlerBox(), MediaInformation(), InMedia);

    public byte[] Track() => Box("trak", TrackHeader(), Media(), InTrack);

    public byte[] Movie() => Box("moov", MovieHeader(), Track(), InMovie);

    public byte[] Build() => Join(FileType, AfterFileType, Movie(), AfterMovie);

    /// <summary>A file padded with a free box to exactly this many bytes.</summary>
    public byte[] BuildWithLength(int length)
    {
        var file = Build();
        return Join(file, Box("free", new byte[length - file.Length - 8]));
    }

    public static byte[] Box(string type, params byte[][] content)
    {
        var body = Join(content);
        return Join(U32((uint)body.Length + 8), Chars(type), body);
    }

    /// <summary>A box in the form whose size is 64 bits.</summary>
    public static byte[] LongBox(string type, byte[] content) => Join(U32(1), Chars(type), U64((ulong)content.Length + 16), content);

    /// <summary>A box header that states this size, whatever follows it.</summary>
    public static byte[] Header(uint size, string type) => Join(U32(size), Chars(type));

    public static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(part => part)];

    /// <summary>One byte per character, so © is A9 as it is in a box type.</summary>
    public static byte[] Chars(string value) => Encoding.Latin1.GetBytes(value);

    public static byte[] U16(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        return bytes;
    }

    public static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    public static byte[] U64(ulong value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
        return bytes;
    }

    private byte[] Times(uint scale, ulong units) => HeaderVersion == 1
        ? Join([1, 0, 0, 0], new byte[16], U32(scale), U64(units))
        : Join([0, 0, 0, 0], new byte[8], U32(scale), U32((uint)units));
}
