using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace PdfBuildEngine;

internal readonly record struct ShapedGlyph(TrueTypeFont Font, ushort Index, string Source, double X, double Advance);
internal sealed record ShapedLine(ImmutableArray<ShapedGlyph> Glyphs, double Width);

internal static class TextShaper
{
    internal const int MaxTextCodeUnits = 16 * 1024 * 1024;
    internal const int DefaultMaxLines = 131_072;

    internal static ImmutableArray<ShapedLine> Shape(
        string text, IReadOnlyList<TrueTypeFont> fallbackOrder, double size,
        int maxGlyphs, CancellationToken cancellationToken = default, int maxLines = DefaultMaxLines)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxGlyphs);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLines);
        if (!(size > 0 && size <= PdfReal.MaxMagnitude) || PdfNumber.Format(size) == "0")
            throw PdfValidationException.Error("TXT001", PdfDiagnosticStage.Typography, "Text size is outside the supported range.");
        if (text.Length > MaxTextCodeUnits)
            throw LineLimitExceeded();

        var lines = ImmutableArray.CreateBuilder<ShapedLine>();
        var glyphs = ImmutableArray.CreateBuilder<ShapedGlyph>();
        double width = 0;
        var glyphCount = 0;
        var characters = StringInfo.GetTextElementEnumerator(text);
        while (characters.MoveNext())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var original = characters.GetTextElement();
            if (original is "\n" or "\r\n")
            {
                if (lines.Count == maxLines - 1)
                    throw LineLimitExceeded();
                lines.Add(new ShapedLine(glyphs.ToImmutable(), width));
                glyphs.Clear();
                width = 0;
                continue;
            }

            string composed;
            if (original.Length > 2 || !Rune.TryGetRuneAt(original, 0, out var inputScalar) ||
                !HasSupportedScalar(inputScalar.Value))
                throw Unsupported();
            try
            {
                composed = original.Normalize(NormalizationForm.FormC);
            }
            catch (ArgumentException)
            {
                throw Unsupported();
            }
            if (!Rune.TryGetRuneAt(composed, 0, out var scalar) || scalar.Utf16SequenceLength != composed.Length ||
                !HasSupportedScalar(scalar.Value))
                throw Unsupported();

            var (font, index) = Locate(fallbackOrder, scalar.Value);
            if (glyphCount == maxGlyphs)
                throw LimitExceeded();
            glyphCount++;
            var factor = size / font.UnitsPerEm;
            if (glyphs.Count != 0)
                width += PairAdjustment(glyphs[^1], font, index, factor);
            var advance = font.Advance(index) * factor;
            glyphs.Add(new ShapedGlyph(font, index, original, width, advance));
            width += advance;
        }
        lines.Add(new ShapedLine(glyphs.ToImmutable(), width));
        return lines.ToImmutable();
    }

    internal static double PairAdjustment(ShapedGlyph left, TrueTypeFont rightFont, ushort right, double factor)
        => left.Font.Identity == rightFont.Identity ? rightFont.Kerning(left.Index, right) * factor : 0;

    internal static bool HasSupportedScalar(int value)
        => value is >= 0x20 and <= 0x7e or >= 0xa0 and <= 0xff and not 0xad or
            0x2013 or 0x2014 or 0x2018 or 0x2019 or 0x201c or 0x201d or
            0x2022 or 0x2026 or 0x202f or 0x20ac or 0x2212;

    private static (TrueTypeFont Font, ushort Index) Locate(IReadOnlyList<TrueTypeFont> fonts, int value)
    {
        foreach (var font in fonts)
        {
            var glyph = font.Glyph(value);
            if (glyph != 0)
                return (font, glyph);
        }

        throw PdfValidationException.Error("TXT003", PdfDiagnosticStage.Typography,
            "The available fonts do not contain a required character.");
    }

    private static PdfValidationException Unsupported() => PdfValidationException.Error(
        "TXT002", PdfDiagnosticStage.Typography, "The text requires unsupported characters or shaping.");

    private static PdfValidationException LimitExceeded() => PdfValidationException.Error(
        "TXT004", PdfDiagnosticStage.Typography, "The text exceeds the configured glyph limit.");

    private static PdfValidationException LineLimitExceeded() => PdfValidationException.Error(
        "TXT005", PdfDiagnosticStage.Typography, "The text exceeds the supported input or line limit.");
}
