using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using PdfBuildEngine;
using PdfBuildEngine.Tests;

namespace PdfBuildEngine.StressSamples;

internal sealed class StressAssets(byte[] body, byte[] display, IReadOnlyDictionary<string, byte[]>? proofFonts = null) : IPdfAssetResolver
{
    internal const int RasterSize = 32;
    internal bool HasProofFonts => proofFonts is not null;
    private readonly Dictionary<string, byte[]> _lookup = new(StringComparer.Ordinal)
    {
        ["body"] = body,
        ["display"] = display,
        ["partial"] = TrueTypeFixture.Create(partial: true),
        ["pagination-metrics"] = TrueTypeFixture.Create(),
        ["overhang"] = TrueTypeFixture.Create(overhang: true),
        ["visible-space"] = TrueTypeFixture.Create(visibleSpace: true),
        ["raised-table"] = TrueTypeFixture.Create(raisedA: true),
        ["curve-edge"] = TrueTypeFixture.Create(raisedA: true, curvedA: true, aAdvance: 400),
        ["compound-curve-edge"] = TrueTypeFixture.Create(raisedA: true, curvedA: true, aAdvance: 400, wrapA: true),
        ["compound-clipped-link"] = TrueTypeFixture.Create(raisedA: true, leftBearing: -500, wrapA: true),
        ["curve-256"] = TrueTypeFixture.Create(aAdvance: 400, curvePoints: 256),
        ["curve-257"] = TrueTypeFixture.Create(aAdvance: 400, curvePoints: 257),
        ["retrace-straight"] = TrueTypeFixture.Create(aAdvance: 125, retrace: TrueTypeFixture.RetracePath.Straight),
        ["retrace-split"] = TrueTypeFixture.Create(aAdvance: 125, retrace: TrueTypeFixture.RetracePath.SplitStraight),
        ["retrace-quadratic"] = TrueTypeFixture.Create(aAdvance: 125, retrace: TrueTypeFixture.RetracePath.SplitQuadratic),
        ["retrace-255"] = TrueTypeFixture.Create(aAdvance: 125, retrace: TrueTypeFixture.RetracePath.Straight, retracePoints: 255),
        ["retrace-257"] = TrueTypeFixture.Create(aAdvance: 125, retrace: TrueTypeFixture.RetracePath.Straight, retracePoints: 257),
        ["raised-edge-bearing"] = TrueTypeFixture.Create(raisedA: true, aAdvance: 100, leftBearing: 100),
        ["zero-advance"] = TrueTypeFixture.Create(overhang: true, zeroAdvance: true),
        ["raster-rgb"] = Pixels(alpha: false),
        ["raster-alpha"] = Pixels(alpha: true),
        ["raster-png"] = CreatePng(),
        ["raster-png-copy"] = CreatePng(),
        ["alpha-bands-raw"] = AlphaBands(),
        ["alpha-bands-png"] = CreatePng(AlphaBands()),
        ["visual-color-key"] = ImageFixture.Png([0, 255, 0, 0, 0, 0, 255], height: 1, color: 2, transparency: [0, 255, 0, 0, 0, 0]),
        ["gallery-interlaced-control"] = ImageFixture.Png([0, 255, 0, 0, 255], height: 1, interlace: 1),
        ["visual-jpeg-gray"] = ImageFixture.Jpeg(1),
        ["visual-jpeg-color"] = ImageFixture.Jpeg(3),
        ["interpretation-bytes"] = [240, 20, 40, 128, 24, 200, 80, 255, 200, 60, 220, 64],
        ["chroma-numeric"] = ChromaticJpeg([1, 2, 3]),
        ["chroma-ascii"] = ChromaticJpeg("RGB"u8),
        ["chroma-adobe-rgb"] = ChromaticJpeg([1, 2, 3], 0),
        ["chroma-adobe-ycc"] = ChromaticJpeg("RGB"u8, 1),
        ["overlap-red"] = [255, 0, 0, 128],
        ["temperature-card"] = [20, 170, 20, 40, 80, 140, 20, 120, 90, 240, 240, 235],
        ["overlap-blue"] = [0, 0, 255, 128],
        ["overlap-green"] = [0, 255, 0],
        ["visual-twin"] = [56, 104, 214],
        ["visual-twin-edited"] = [56, 104, 215],
        ["prompt-cue-swatch"] = [43, 80, 254, 247, 183, 31],
        ["catalogue-wide"] = CataloguePixels(360, 128, alpha: false),
        ["catalogue-tall"] = CataloguePixels(96, 256, alpha: true)
    };

    internal PdfAssetHash Hash(string name) => new(name, Convert.ToHexString(SHA256.HashData(_lookup[name])));

    public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _lookup.TryGetValue(id, out var bytes) || (proofFonts?.TryGetValue(id, out bytes) ?? false)
            ? new ReadOnlyMemory<byte>(bytes) : (ReadOnlyMemory<byte>?)null;
    }

    public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken cancellationToken)
        => ValueTask.FromResult(Resolve(id, cancellationToken));

    internal static byte[] ChromaticJpeg(ReadOnlySpan<byte> ids, byte? transform = null)
    {
        using var output = new MemoryStream();
        output.Write([0xff, 0xd8]);
        if (transform is { } value)
            Segment(0xee, [.. "Adobe"u8, 0, 100, 0, 0, 0, 0, value]);
        Segment(0xdb, [0, .. Enumerable.Repeat((byte)8, 64)]);
        Segment(0xc0, [8, 0, 8, 0, 16, 3, ids[0], 0x11, 0, ids[1], 0x11, 0, ids[2], 0x11, 0]);
        Segment(0xc4, [0, 0, 0, 4, .. new byte[13], 4, 5, 6, 7, 0x10, 1, .. new byte[16]]);
        Segment(0xda, [3, ids[0], 0, ids[1], 0, ids[2], 0, 0, 63, 0]);
        // Two 8-by-8 blocks have different colors and no AC coefficients.
        output.Write([0x0e, 0x43, 0x95, 0x02, 0x33, 0xbc, 0x42, 0xbf, 0xff, 0xd9]);
        return output.ToArray();

        void Segment(byte marker, ReadOnlySpan<byte> bytes)
        {
            output.Write([0xff, marker, (byte)((bytes.Length + 2) >> 8), (byte)(bytes.Length + 2)]);
            output.Write(bytes);
        }
    }

    private static byte[] Pixels(bool alpha)
    {
        var bands = alpha ? 4 : 3;
        var values = new byte[RasterSize * RasterSize * bands];
        for (var y = 0; y < RasterSize; y++)
            for (var x = 0; x < RasterSize; x++)
            {
                var index = (y * RasterSize + x) * bands;
                values[index] = (byte)(42 + x * 6);
                values[index + 1] = (byte)(48 + y * 6);
                values[index + 2] = (byte)((x / 4 + y / 4) % 2 == 0 ? 196 : 88);
                if (alpha)
                    values[index + 3] = (byte)(x * 255 / (RasterSize - 1));
            }
        return values;
    }

    private static byte[] AlphaBands()
    {
        var pixels = Pixels(alpha: true);
        for (var i = 0; i < RasterSize * RasterSize; i++)
            pixels[i * 4 + 3] = (i % RasterSize) switch { < 10 => (byte)0, < 21 => (byte)128, _ => (byte)255 };
        return pixels;
    }

    private static byte[] CreatePng(byte[]? source = null)
    {
        using var png = new MemoryStream();
        png.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, RasterSize);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], RasterSize);
        header[8] = 8;
        header[9] = 6;
        WriteChunk(png, "IHDR"u8, header);
        using var packed = new MemoryStream();
        var pixels = source ?? Pixels(alpha: true);
        using (var compressor = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            for (var row = 0; row < RasterSize; row++)
            {
                compressor.WriteByte(0);
                compressor.Write(pixels.AsSpan(row * RasterSize * 4, RasterSize * 4));
            }
        WriteChunk(png, "IDAT"u8, packed.ToArray());
        WriteChunk(png, "IEND"u8, []);
        return png.ToArray();
    }

    private static byte[] CataloguePixels(int width, int height, bool alpha)
    {
        var bands = alpha ? 4 : 3;
        var pixels = new byte[width * height * bands];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var offset = (y * width + x) * bands;
            var ridge = (x * 7 + y * 11) % 126;
            pixels[offset] = (byte)(36 + x * 126 / width);
            pixels[offset + 1] = (byte)(56 + y * 146 / height);
            pixels[offset + 2] = (byte)(90 + ridge);
            if (alpha)
                pixels[offset + 3] = (byte)(255 * x / (width - 1));
        }
        return pixels;
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        output.Write(word);
        output.Write(type);
        output.Write(data);
        var crc = Update(Update(uint.MaxValue, type), data);
        BinaryPrimitives.WriteUInt32BigEndian(word, ~crc);
        output.Write(word);
    }

    private static uint Update(uint crc, ReadOnlySpan<byte> bytes)
    {
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
        }
        return crc;
    }
}
