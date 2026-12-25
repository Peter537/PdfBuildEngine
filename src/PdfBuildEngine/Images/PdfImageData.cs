using System.Buffers.Binary;
using System.Security.Cryptography;

namespace PdfBuildEngine;

internal readonly record struct PdfImageInput(string Asset, PdfImageFormat Format, int Width, int Height)
{
    internal static PdfImageInput Of(PdfImage image) => new(image.Asset, image.Format, image.Width, image.Height);
}

internal sealed record PdfImageData(int Width, int Height, int Channels, ReadOnlyMemory<byte> Colors,
    ReadOnlyMemory<byte> Alpha, int? JpegTransform, string Identity)
{
    internal static PdfImageData Create(int width, int height, int channels, ReadOnlyMemory<byte> colors,
        ReadOnlyMemory<byte> alpha, int? jpegTransform)
    {
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> fields = stackalloc byte[16];
        BinaryPrimitives.WriteInt32BigEndian(fields, width);
        BinaryPrimitives.WriteInt32BigEndian(fields[4..], height);
        BinaryPrimitives.WriteInt32BigEndian(fields[8..], channels);
        BinaryPrimitives.WriteInt32BigEndian(fields[12..], jpegTransform ?? -1);
        digest.AppendData(fields);
        digest.AppendData(colors.Span);
        digest.AppendData(alpha.Span);
        return new PdfImageData(width, height, channels, colors, alpha, jpegTransform, Convert.ToHexString(digest.GetHashAndReset()));
    }
}

internal sealed partial class PdfImageDecoder
{
    private readonly PdfLimits _limits;
    private readonly CancellationToken _token;
    private int _decoded;

    internal PdfImageDecoder(PdfLimits limits, CancellationToken token)
    {
        _limits = limits;
        _token = token;
    }

    internal PdfImageData Decode(ReadOnlyMemory<byte> input, PdfImageFormat format, int width, int height, string path)
    {
        _token.ThrowIfCancellationRequested();
        try
        {
            return format switch
            {
                PdfImageFormat.Png when width == 0 && height == 0 => Png(input, path),
                PdfImageFormat.Jpeg when width == 0 && height == 0 => Jpeg(input, path),
                PdfImageFormat.RawRgb => Raw(input, width, height, 3, path),
                PdfImageFormat.RawRgba => Raw(input, width, height, 4, path),
                _ => throw Unsupported(path)
            };
        }
        catch (InvalidDataException)
        {
            throw Invalid(path);
        }
        catch (EndOfStreamException)
        {
            throw Invalid(path);
        }
    }

    private int Reserve(int width, int height, int channels, string path)
    {
        var pixels = (long)width * height;
        if (width <= 0 || height <= 0 || pixels > _limits.MaxPixelsPerImage ||
            pixels > (_limits.MaxDecodedImageBytes - _decoded) / channels)
            throw PdfValidationException.Error("IMG003", PdfDiagnosticStage.Assets,
                "An image exceeds the configured pixel or decoded byte limit.", path);
        ReserveBytes((int)(pixels * channels), path);
        return (int)pixels;
    }

    private void ReserveBytes(int bytes, string path)
    {
        if (bytes > _limits.MaxDecodedImageBytes - _decoded)
            throw PdfValidationException.Error("IMG003", PdfDiagnosticStage.Assets,
                "An image exceeds the configured pixel or decoded byte limit.", path);
        _decoded += bytes;
    }

    private PdfImageData Raw(ReadOnlyMemory<byte> input, int width, int height, int channels, string path)
    {
        var pixels = Reserve(width, height, channels, path);
        if (input.Length != pixels * channels)
            throw Invalid(path);
        if (channels == 3)
            return PdfImageData.Create(width, height, 3, input, default, null);
        var colors = new byte[pixels * 3];
        var alpha = new byte[pixels];
        var bytes = input.Span;
        for (var pixel = 0; pixel < pixels; pixel++)
        {
            if (pixel % 4096 == 0)
                _token.ThrowIfCancellationRequested();
            bytes.Slice(pixel * 4, 3).CopyTo(colors.AsSpan(pixel * 3));
            alpha[pixel] = bytes[pixel * 4 + 3];
        }
        return PdfImageData.Create(width, height, 3, colors, alpha, null);
    }

    private static PdfValidationException Invalid(string path) => PdfValidationException.Error(
        "IMG001", PdfDiagnosticStage.Assets, "The image data is malformed or incomplete.", path);

    private static PdfValidationException Unsupported(string path) => PdfValidationException.Error(
        "IMG002", PdfDiagnosticStage.Assets, "The image mode is outside the supported subset.", path);
}
