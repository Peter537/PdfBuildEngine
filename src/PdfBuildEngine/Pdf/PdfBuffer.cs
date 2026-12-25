using System.Security.Cryptography;
using System.Text;

namespace PdfBuildEngine;

internal sealed class PdfBuffer(int limit, CancellationToken cancellationToken) : Stream
{
    private const int BlockSize = 16 * 1024;
    private readonly List<byte[]> _blocks = [];
    private int _length;

    public override long Length => _length;
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Position
    {
        get => _length;
        set => throw new NotSupportedException();
    }

    public override void Write(ReadOnlySpan<byte> source)
    {
        EnsureCapacity(source.Length);

        while (!source.IsEmpty)
        {
            var blockIndex = _length / BlockSize;
            var offset = _length % BlockSize;
            if (blockIndex == _blocks.Count)
                _blocks.Add(new byte[Math.Min(BlockSize, limit - _length)]);

            var block = _blocks[blockIndex];
            var count = Math.Min(source.Length, block.Length - offset);
            source[..count].CopyTo(block.AsSpan(offset));
            _length += count;
            source = source[count..];
        }
    }

    private void EnsureCapacity(int bytes)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (bytes > limit - _length)
            throw PdfValidationException.Error("PDF001", PdfDiagnosticStage.Output,
                "The staged output exceeds the configured byte limit.");
    }

    internal byte[] ToArray()
    {
        var result = new byte[_length];
        var offset = 0;
        foreach (var block in _blocks)
        {
            var count = Math.Min(block.Length, _length - offset);
            block.AsSpan(0, count).CopyTo(result.AsSpan(offset));
            offset += count;
        }

        return result;
    }

    internal byte[] Digest()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var remaining = _length;
        foreach (var block in _blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(block.Length, remaining);
            hash.AppendData(block.AsSpan(0, count));
            remaining -= count;
        }

        return hash.GetHashAndReset();
    }

    internal void EmitTo(Stream destination)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var remaining = _length;
        foreach (var block in _blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(block.Length, remaining);
            destination.Write(block.AsSpan(0, count));
            remaining -= count;
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    internal async ValueTask EmitToAsync(Stream destination)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var remaining = _length;
        foreach (var block in _blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(block.Length, remaining);
            await destination.WriteAsync(block.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
            remaining -= count;
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}

internal static class PdfStreamEncoding
{
    internal static void Ascii(this Stream output, string text)
    {
        Span<byte> buffer = stackalloc byte[512];
        var remaining = text.AsSpan();
        while (!remaining.IsEmpty)
        {
            var count = Math.Min(remaining.Length, buffer.Length);
            var encoded = Encoding.ASCII.GetBytes(remaining[..count], buffer);
            output.Write(buffer[..encoded]);
            remaining = remaining[count..];
        }
    }
}
