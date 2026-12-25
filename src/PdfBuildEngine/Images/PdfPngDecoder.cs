using System.Buffers.Binary;
using System.IO.Compression;

namespace PdfBuildEngine;

internal sealed partial class PdfImageDecoder
{
    private static readonly uint[] PngCrc = BuildCrcTable();

    private PdfImageData Png(ReadOnlyMemory<byte> input, string path)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        var all = input.Span;
        if (!all.StartsWith(signature))
            throw Invalid(path);
        var offset = signature.Length;
        var chunks = new List<ReadOnlyMemory<byte>>();
        var total = 0;
        var width = 0;
        var height = 0;
        var channels = 0;
        var pixels = 0;
        var afterData = false;
        var palette = false;
        (byte Red, byte Green, byte Blue)? transparent = null;
        while (offset < all.Length)
        {
            _token.ThrowIfCancellationRequested();
            if (all.Length - offset < 12)
                throw Invalid(path);
            var length = BinaryPrimitives.ReadUInt32BigEndian(all[offset..]);
            if (length > all.Length - offset - 12)
                throw Invalid(path);
            var size = (int)length;
            var name = all.Slice(offset + 4, 4);
            var data = all.Slice(offset + 8, size);
            var checksum = BinaryPrimitives.ReadUInt32BigEndian(all.Slice(offset + 8 + size, 4));
            if (!CheckChunk(name, all.Slice(offset + 4, size + 4), checksum))
                throw Invalid(path);
            if (offset == signature.Length && !name.SequenceEqual("IHDR"u8))
                throw Invalid(path);
            if (name.SequenceEqual("IHDR"u8))
            {
                if (offset != signature.Length || size != 13)
                    throw Invalid(path);
                if (data[8] != 8 || data[9] is not (2 or 6) || data[10] != 0 || data[11] != 0 || data[12] != 0)
                    throw Unsupported(path);
                var w = BinaryPrimitives.ReadUInt32BigEndian(data);
                var h = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
                width = w <= int.MaxValue ? (int)w : 0;
                height = h <= int.MaxValue ? (int)h : 0;
                channels = data[9] == 2 ? 3 : 4;
                pixels = Reserve(width, height, channels, path);
            }
            else if (name.SequenceEqual("IDAT"u8))
            {
                if (afterData || chunks.Count >= 16_384)
                    throw Invalid(path);
                chunks.Add(input.Slice(offset + 8, size));
                total += size;
            }
            else if (name.SequenceEqual("IEND"u8))
            {
                if (size != 0 || total < 6 || all.Length - offset != 12)
                    throw Invalid(path);
                var compressed = new byte[total];
                var written = 0;
                foreach (var chunk in chunks)
                {
                    _token.ThrowIfCancellationRequested();
                    chunk.Span.CopyTo(compressed.AsSpan(written));
                    written += chunk.Length;
                }
                return DecodeScanlines(compressed, width, height, channels, pixels, transparent, path);
            }
            else
            {
                if (name.SequenceEqual("PLTE"u8))
                {
                    if (palette || transparent.HasValue || chunks.Count != 0 || size is 0 or > 768 || size % 3 != 0)
                        throw Invalid(path);
                    palette = true;
                }
                else if (name.SequenceEqual("tRNS"u8))
                {
                    if (channels != 3 || transparent.HasValue || chunks.Count != 0 || size != 6 ||
                        data[0] != 0 || data[2] != 0 || data[4] != 0)
                        throw Invalid(path);
                    ReserveBytes(pixels, path);
                    transparent = (data[1], data[3], data[5]);
                }
                else if ((name[0] & 32) == 0 || name.SequenceEqual("acTL"u8) ||
                    name.SequenceEqual("fcTL"u8) || name.SequenceEqual("fdAT"u8))
                    throw Unsupported(path);
                afterData |= chunks.Count != 0;
            }
            offset += 12 + size;
        }
        throw Invalid(path);
    }

    private PdfImageData DecodeScanlines(byte[] compressed, int width, int height, int channels, int pixels,
        (byte Red, byte Green, byte Blue)? transparent, string path)
    {
        if ((compressed[0] & 15) != 8 || (compressed[0] >> 4) > 7 || (compressed[1] & 32) != 0 ||
            ((compressed[0] << 8) | compressed[1]) % 31 != 0)
            throw Invalid(path);
        using var source = new MemoryStream(compressed, writable: false);
        using var zlib = new ZLibStream(source, CompressionMode.Decompress);
        var colors = new byte[pixels * 3];
        var alpha = channels == 4 || transparent.HasValue ? new byte[pixels] : [];
        var current = new byte[width * channels];
        var previous = new byte[current.Length];
        uint a = 1;
        uint b = 0;
        for (var row = 0; row < height; row++)
        {
            _token.ThrowIfCancellationRequested();
            var filter = zlib.ReadByte();
            if (filter is < 0 or > 4)
                throw Invalid(path);
            zlib.ReadExactly(current);
            a = (a + (uint)filter) % 65_521;
            b = (b + a) % 65_521;
            for (var i = 0; i < current.Length; i++)
            {
                if (i % 16_384 == 0)
                    _token.ThrowIfCancellationRequested();
                a = (a + current[i]) % 65_521;
                b = (b + a) % 65_521;
                var left = i < channels ? 0 : current[i - channels];
                var up = previous[i];
                var diagonal = i < channels ? 0 : previous[i - channels];
                var prediction = filter switch
                {
                    1 => left, 2 => up, 3 => (left + up) / 2, 4 => Paeth(left, up, diagonal), _ => 0
                };
                current[i] = unchecked((byte)(current[i] + prediction));
            }

            var start = row * width;
            if (channels == 3)
            {
                current.AsSpan().CopyTo(colors.AsSpan(start * 3));
                if (transparent is { } key)
                {
                    for (var col = 0; col < width; col++)
                    {
                        var sourceOffset = col * 3;
                        alpha[start + col] = current[sourceOffset] == key.Red && current[sourceOffset + 1] == key.Green &&
                            current[sourceOffset + 2] == key.Blue ? (byte)0 : (byte)255;
                    }
                }
            }
            else
            {
                for (var col = 0; col < width; col++)
                {
                    current.AsSpan(col * 4, 3).CopyTo(colors.AsSpan((start + col) * 3));
                    alpha[start + col] = current[col * 4 + 3];
                }
            }
            (previous, current) = (current, previous);
        }
        if (zlib.ReadByte() >= 0 || BinaryPrimitives.ReadUInt32BigEndian(compressed.AsSpan(compressed.Length - 4)) != ((b << 16) | a))
            throw Invalid(path);
        return PdfImageData.Create(width, height, 3, colors, alpha, null);
    }

    private bool CheckChunk(ReadOnlySpan<byte> name, ReadOnlySpan<byte> data, uint expected)
    {
        if ((name[2] & 32) != 0)
            return false;
        foreach (var value in name)
            if (value is not (>= (byte)'A' and <= (byte)'Z') and not (>= (byte)'a' and <= (byte)'z'))
                return false;
        var crc = uint.MaxValue;
        for (var i = 0; i < data.Length; i++)
        {
            if (i % 16_384 == 0)
                _token.ThrowIfCancellationRequested();
            crc = PngCrc[(crc ^ data[i]) & 255] ^ (crc >> 8);
        }
        return ~crc == expected;
    }

    private static uint[] BuildCrcTable()
    {
        var result = new uint[256];
        for (uint i = 0; i < result.Length; i++)
        {
            var value = i;
            for (var bit = 0; bit < 8; bit++)
                value = (value >> 1) ^ ((value & 1) == 0 ? 0 : 0xEDB88320);
            result[i] = value;
        }
        return result;
    }

    private static int Paeth(int left, int above, int diagonal)
    {
        var guess = left + above - diagonal;
        var dl = Math.Abs(guess - left);
        var da = Math.Abs(guess - above);
        var dd = Math.Abs(guess - diagonal);
        return dl <= da && dl <= dd ? left : da <= dd ? above : diagonal;
    }
}
