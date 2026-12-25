using System.Buffers.Binary;
using System.IO.Compression;

namespace PdfBuildEngine.Tests;

internal static class ImageFixture
{
    internal static byte[] Jpeg(byte components, ushort width = 2, byte[]? sampling = null,
        byte[]? entropy = null, bool reverseSelectors = false, bool restart = false, byte? extraDc = null, byte? extraAc = null)
    {
        using var output = new MemoryStream();
        output.Write([0xff, 0xd8]);
        Segment(0xdb, [0, .. Enumerable.Repeat((byte)1, 64)]);
        var frame = new List<byte> { 8, 0, 1, (byte)(width >> 8), (byte)width, components };
        var scan = new List<byte> { components };
        for (byte i = 1; i <= components; i++)
        {
            frame.AddRange([i, sampling is null ? (byte)0x11 : sampling[i - 1], 0]);
            scan.AddRange([reverseSelectors ? (byte)(components + 1 - i) : i, 0]);
        }
        Segment(0xc0, [.. frame]);
        Segment(0xc4, [.. Table(0, extraDc), .. Table(0x10, extraAc)]);
        if (restart)
            Segment(0xdd, [0, 1]);
        scan.AddRange([0, 63, 0]);
        Segment(0xda, [.. scan]);
        output.Write(entropy ?? [components == 1 ? (byte)0x3f : (byte)0x03]);
        output.Write([0xff, 0xd9]);
        return output.ToArray();

        static byte[] Table(byte kind, byte? extra)
        {
            var table = new byte[extra.HasValue ? 19 : 18];
            table[0] = kind;
            table[1] = 1;
            if (extra is { } value)
            {
                table[2] = 1;
                table[18] = value;
            }
            return table;
        }

        void Segment(byte marker, byte[] value)
        {
            output.Write([0xff, marker, (byte)((value.Length + 2) >> 8), (byte)(value.Length + 2)]);
            output.Write(value);
        }
    }

    internal static byte[] Png(byte[] scanlines, byte interlace = 0, byte height = 5, byte color = 6, byte[]? transparency = null)
    {
        using var output = new MemoryStream();
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Chunk("IHDR"u8, [0, 0, 0, 2, 0, 0, 0, height, 8, color, 0, 0, interlace]);
        if (transparency is not null)
            Chunk("tRNS"u8, transparency);
        using var encoded = new MemoryStream();
        using (var zlib = new ZLibStream(encoded, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(scanlines);
        var data = encoded.ToArray();
        Chunk("IDAT"u8, data[..(data.Length / 2)]);
        Chunk("IDAT"u8, data[(data.Length / 2)..]);
        Chunk("IEND"u8, []);
        return output.ToArray();

        void Chunk(ReadOnlySpan<byte> name, byte[] content)
        {
            Span<byte> integer = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(integer, content.Length);
            output.Write(integer);
            output.Write(name);
            output.Write(content);
            var crc = uint.MaxValue;
            foreach (var value in name.ToArray().Concat(content))
            {
                crc ^= value;
                for (var bit = 0; bit < 8; bit++)
                    crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0);
            }
            BinaryPrimitives.WriteUInt32BigEndian(integer, ~crc);
            output.Write(integer);
        }
    }
}
