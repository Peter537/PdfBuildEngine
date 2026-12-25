namespace PdfBuildEngine;

internal sealed partial class PdfImageDecoder
{
    private readonly record struct JpegScanComponent(byte Sampling, int DcTable, int AcTable);

    private int ValidateScan(ReadOnlySpan<byte> bytes, int offset, int width, int height, ReadOnlySpan<byte> sampling,
        ReadOnlySpan<JpegScanComponent> scan, JpegHuffman?[] tables, int restartInterval, string path)
    {
        var horizontal = 1;
        var vertical = 1;
        foreach (var component in sampling)
        {
            horizontal = Math.Max(horizontal, component >> 4);
            vertical = Math.Max(vertical, component & 15);
        }
        var interleaved = scan.Length > 1;
        int columns;
        int rows;
        if (interleaved)
        {
            var blocks = 0;
            foreach (var component in scan)
                blocks += BlocksPerMcu(component.Sampling);
            if (blocks > 10)
                throw Invalid(path);
            columns = DivideUp(width, 8 * horizontal);
            rows = DivideUp(height, 8 * vertical);
        }
        else
        {
            columns = DivideUp(width * (scan[0].Sampling >> 4), 8 * horizontal);
            rows = DivideUp(height * (scan[0].Sampling & 15), 8 * vertical);
        }

        var reader = new JpegBits(bytes, offset, path);
        var restart = 0;
        var total = columns * rows;
        for (var unit = 0; unit < total; unit++)
        {
            if (unit % 256 == 0)
                _token.ThrowIfCancellationRequested();
            if (restartInterval != 0 && unit != 0 && unit % restartInterval == 0)
            {
                reader.Restart(restart, _token);
                restart = (restart + 1) & 7;
            }
            foreach (var component in scan)
            {
                var blocks = interleaved ? BlocksPerMcu(component.Sampling) : 1;
                for (var index = 0; index < blocks; index++)
                    ValidateBlock(tables[component.DcTable]!, tables[component.AcTable]!, ref reader, path);
            }
        }
        return reader.End();

        static int BlocksPerMcu(byte factor) => (factor >> 4) * (factor & 15);
        static int DivideUp(int numerator, int divisor) => (numerator + divisor - 1) / divisor;
    }

    private static void ValidateBlock(JpegHuffman dc, JpegHuffman ac, ref JpegBits bits, string path)
    {
        var size = dc.Read(ref bits, path);
        if (size > 11)
            throw Invalid(path);
        bits.Skip(size);
        var position = 1;
        while (position < 64)
        {
            var symbol = ac.Read(ref bits, path);
            if (symbol == 0)
                return;
            if (symbol == 0xf0)
            {
                position += 16;
                if (position > 64)
                    throw Invalid(path);
                continue;
            }
            size = (byte)(symbol & 15);
            position += (symbol >> 4) + 1;
            if (size is 0 or > 10 || position > 64)
                throw Invalid(path);
            bits.Skip(size);
        }
    }

    private sealed class JpegHuffman
    {
        private readonly byte[] _counts;
        private readonly byte[] _symbols;
        private readonly int[] _codes = new int[16];
        private readonly int[] _offsets = new int[16];

        internal JpegHuffman(ReadOnlySpan<byte> counts, ReadOnlySpan<byte> symbols)
        {
            _counts = counts.ToArray();
            _symbols = symbols.ToArray();
            var code = 0;
            var offset = 0;
            for (var length = 0; length < _counts.Length; length++)
            {
                _codes[length] = code;
                _offsets[length] = offset;
                code = (code + _counts[length]) * 2;
                offset += _counts[length];
            }
        }

        internal byte Read(ref JpegBits reader, string path)
        {
            var code = 0;
            for (var length = 0; length < _counts.Length; length++)
            {
                code = code * 2 + reader.ReadBit();
                var delta = code - _codes[length];
                if ((uint)delta < _counts[length])
                    return _symbols[_offsets[length] + delta];
            }
            throw Invalid(path);
        }
    }

    private ref struct JpegBits
    {
        private readonly ReadOnlySpan<byte> _data;
        private readonly string _path;
        private int _offset;
        private int _value;
        private int _left;

        internal JpegBits(ReadOnlySpan<byte> data, int offset, string path)
        {
            _data = data;
            _offset = offset;
            _path = path;
        }

        internal int ReadBit()
        {
            if (_left == 0)
            {
                if (_offset == _data.Length)
                    throw Invalid(_path);
                _value = _data[_offset++];
                if (_value == 255 && (_offset == _data.Length || _data[_offset++] != 0))
                    throw Invalid(_path);
                _left = 8;
            }
            return (_value >> --_left) & 1;
        }

        internal void Skip(int count)
        {
            for (var index = 0; index < count; index++)
                ReadBit();
        }

        internal void Restart(int index, CancellationToken token)
        {
            var marker = End();
            do
            {
                if (marker % 16_384 == 0)
                    token.ThrowIfCancellationRequested();
                marker++;
            } while (marker < _data.Length && _data[marker] == 0xff);
            if (marker == _data.Length || _data[marker] != 0xd0 + index)
                throw Invalid(_path);
            _offset = marker + 1;
        }

        internal int End()
        {
            var mask = (1 << _left) - 1;
            if ((_value & mask) != mask || _offset == _data.Length || _data[_offset] != 0xff)
                throw Invalid(_path);
            _left = 0;
            return _offset;
        }
    }
}
