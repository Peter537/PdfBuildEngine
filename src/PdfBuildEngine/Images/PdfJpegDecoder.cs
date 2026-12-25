using System.Buffers.Binary;

namespace PdfBuildEngine;

internal sealed partial class PdfImageDecoder
{
    private PdfImageData Jpeg(ReadOnlyMemory<byte> input, string path)
    {
        var bytes = input.Span;
        if (bytes.Length < 4 || bytes[0] != 0xff || bytes[1] != 0xd8)
            throw Invalid(path);
        var offset = 2;
        var width = 0;
        var height = 0;
        var channels = 0;
        var jpegTransform = -1;
        var restartInterval = 0;
        var quantization = 0;
        var huffman = new JpegHuffman?[8];
        var completed = 0;
        Span<byte> identifiers = stackalloc byte[3];
        Span<byte> quantizers = stackalloc byte[3];
        Span<byte> sampling = stackalloc byte[3];
        Span<JpegScanComponent> selectors = stackalloc JpegScanComponent[3];
        while (offset < bytes.Length)
        {
            _token.ThrowIfCancellationRequested();
            if (bytes[offset++] != 0xff)
                throw Invalid(path);
            while (offset < bytes.Length && bytes[offset] == 0xff)
                offset++;
            if (offset == bytes.Length)
                throw Invalid(path);
            var marker = bytes[offset++];
            if (marker == 0xd9)
            {
                if (channels == 0 || completed != (1 << channels) - 1 || offset != bytes.Length)
                    throw Invalid(path);
                var transform = channels == 1 ? 0 : jpegTransform >= 0 ? jpegTransform
                    : identifiers[..channels].SequenceEqual("RGB"u8) ? 0 : 1;
                return PdfImageData.Create(width, height, channels, input, default, transform);
            }
            if (marker is 0 or 1 or >= 0xd0 and <= 0xd8 || bytes.Length - offset < 2)
                throw Invalid(path);
            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[offset..]);
            if (length < 2 || length > bytes.Length - offset)
                throw Invalid(path);
            var data = bytes.Slice(offset + 2, length - 2);
            offset += length;
            switch (marker)
            {
                case 0xc0:
                    if (data.Length < 6 || channels != 0)
                        throw Invalid(path);
                    channels = data[5];
                    if (data[0] != 8 || channels is not (1 or 3))
                        throw Unsupported(path);
                    if (data.Length != 6 + 3 * channels)
                        throw Invalid(path);
                    height = BinaryPrimitives.ReadUInt16BigEndian(data[1..]);
                    width = BinaryPrimitives.ReadUInt16BigEndian(data[3..]);
                    if (height == 0)
                        throw Unsupported(path);
                    if (width == 0)
                        throw Invalid(path);
                    for (var i = 0; i < channels; i++)
                    {
                        var component = data[(6 + 3 * i)..];
                        if (identifiers[..i].Contains(component[0]) || (component[1] >> 4) is < 1 or > 4 ||
                            (component[1] & 15) is < 1 or > 4 || component[2] > 3)
                            throw Invalid(path);
                        identifiers[i] = component[0];
                        sampling[i] = component[1];
                        quantizers[i] = component[2];
                    }
                    Reserve(width, height, channels, path);
                    break;
                case 0xc4:
                    ReadHuffmanTables(data, huffman, path);
                    break;
                case 0xdb:
                    quantization |= ReadQuantizers(data, path);
                    break;
                case 0xdd:
                    if (data.Length != 2)
                        throw Invalid(path);
                    restartInterval = BinaryPrimitives.ReadUInt16BigEndian(data);
                    break;
                case 0xda:
                    if (data.Length < 4 || channels == 0)
                        throw Invalid(path);
                    var count = data[0];
                    if (count == 0 || count > channels || data.Length != 4 + 2 * count ||
                        data[^3] != 0 || data[^2] != 63 || data[^1] != 0)
                        throw Invalid(path);
                    var previousComponent = -1;
                    for (var i = 0; i < count; i++)
                    {
                        var component = identifiers[..channels].IndexOf(data[1 + 2 * i]);
                        var index = data[2 + 2 * i];
                        var dc = index >> 4;
                        var ac = index & 15;
                        if (component <= previousComponent || (completed & (1 << component)) != 0 || dc > 1 || ac > 1 ||
                            huffman[dc] is null || huffman[ac + 4] is null ||
                            (quantization & (1 << quantizers[component])) == 0)
                            throw Invalid(path);
                        completed |= 1 << component;
                        selectors[i] = new JpegScanComponent(sampling[component], dc, ac + 4);
                        previousComponent = component;
                    }
                    offset = ValidateScan(bytes, offset, width, height, sampling[..channels], selectors[..count],
                        huffman, restartInterval, path);
                    break;
                case 0xee when data.StartsWith("Adobe"u8):
                    if (data.Length < 12 || data[11] > 1 || (jpegTransform >= 0 && jpegTransform != data[11]))
                        throw Unsupported(path);
                    jpegTransform = data[11];
                    break;
                case >= 0xe0 and <= 0xef or 0xfe:
                    break;
                default:
                    throw Unsupported(path);
            }
        }
        throw Invalid(path);
    }

    private static int ReadQuantizers(ReadOnlySpan<byte> data, string path)
    {
        var available = 0;
        if (data.IsEmpty)
            throw Invalid(path);
        while (!data.IsEmpty)
        {
            if ((data[0] >> 4) != 0)
                throw Unsupported(path);
            if (data.Length < 65 || data[0] > 3 || data.Slice(1, 64).Contains((byte)0))
                throw Invalid(path);
            available |= 1 << data[0];
            data = data[65..];
        }
        return available;
    }

    private static void ReadHuffmanTables(ReadOnlySpan<byte> data, JpegHuffman?[] tables, string path)
    {
        if (data.IsEmpty)
            throw Invalid(path);
        while (!data.IsEmpty)
        {
            if (data.Length < 17 || data[0] is not (0 or 1 or 0x10 or 0x11))
                throw Invalid(path);
            var symbols = 0;
            var remaining = 1;
            foreach (var atLength in data.Slice(1, 16))
            {
                symbols += atLength;
                remaining = 2 * remaining - atLength;
                if (remaining <= 0)
                    throw Invalid(path);
            }
            if (symbols is < 1 or > 256 || symbols > data.Length - 17)
                throw Invalid(path);
            var values = data.Slice(17, symbols);
            var isAc = (data[0] & 16) != 0;
            foreach (var value in values)
            {
                var size = value & 15;
                if (isAc ? size > 10 || size == 0 && value is not (0 or 0xf0) : value > 11)
                    throw Invalid(path);
            }
            var slot = (data[0] >> 4) * 4 + (data[0] & 15);
            tables[slot] = new JpegHuffman(data.Slice(1, 16), values);
            data = data[(17 + symbols)..];
        }
    }
}
