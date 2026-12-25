using System.Collections.Immutable;

namespace PdfBuildEngine;

internal sealed partial class PdfFixedLayout
{
    private readonly record struct RunGlyph(ShapedGlyph Glyph, int Run);
    private sealed record ParagraphLine(ImmutableArray<RunGlyph> Glyphs, double Width,
        double InkTop, double InkBottom, double InkLeft, double InkRight);
    private sealed record MeasuredParagraph(ImmutableArray<ParagraphLine> Lines, ImmutableArray<string?> Languages);

    private MeasuredParagraph MeasureParagraph(PdfParagraph source, PdfStyle style, double width, string path, bool wrap,
        int maximumLines = int.MaxValue)
    {
        var runs = source.Runs;
        if (runs.IsDefaultOrEmpty)
            throw Error("DEF001", "A paragraph has no text runs.", path);
        if (runs.Length > options.Limits.MaxOperations - _runs)
            throw Error("DEF008", "The document exceeds the configured text run limit.", path);
        _runs += runs.Length;
        var lines = ImmutableArray.CreateBuilder<ParagraphLine>();
        var languages = ImmutableArray.CreateBuilder<string?>();
        var pending = new List<RunGlyph>();
        var inkSize = PdfNumber.EmittedValue(style.FontSize!.Value);
        double x = 0;
        foreach (var (text, language) in EqualLanguageSegments(runs, path))
        {
            var index = languages.Count;
            languages.Add(language);
            var shaped = Shape(text, style.FontSize!.Value, path, style, maximumLines, continuesLine: index != 0);
            for (var line = 0; line < shaped.Length; line++)
            {
                if (line != 0)
                {
                    FinishLine();
                    x = 0;
                }
                else if (pending.Count != 0 && !shaped[line].Glyphs.IsEmpty)
                {
                    var first = shaped[line].Glyphs[0];
                    x += TextShaper.PairAdjustment(pending[^1].Glyph, first.Font, first.Index,
                        style.FontSize!.Value / first.Font.UnitsPerEm);
                }
                foreach (var glyph in shaped[line].Glyphs)
                    pending.Add(new RunGlyph(glyph with { X = glyph.X + x }, index));
                x += shaped[line].Width;
            }
        }
        FinishLine();
        return new MeasuredParagraph(lines.ToImmutable(), languages.ToImmutable());

        void FinishLine()
        {
            if (Fits(x, width) && !pending.Any(value => VisibleBreakInk(value.Glyph).HasValue))
            {
                lines.Add(CreateParagraphLine([.. pending], x, inkSize));
                pending.Clear();
                return;
            }
            var start = 0;
            while (start < pending.Count)
            {
                token.ThrowIfCancellationRequested();
                var origin = pending[start].Glyph.X;
                var stop = start;
                var breakAfter = -1;
                var inkLeft = 0.0;
                var inkRight = 0.0;
                for (; stop < pending.Count; stop++)
                {
                    var glyph = pending[stop].Glyph;
                    var inRow = glyph.X - origin;
                    var space = IsBreakSpace(glyph.Source);
                    var left = inkLeft;
                    var right = inkRight;
                    var bounds = VisibleBreakInk(glyph);
                    if (bounds is { } ink)
                    {
                        var scale = inkSize / glyph.Font.UnitsPerEm;
                        left = Math.Min(left, inRow + ink.XMin * scale);
                        right = Math.Max(right, inRow + ink.XMax * scale);
                    }
                    if ((!space || bounds.HasValue) && !Fits(Math.Max(inRow + glyph.Advance, right) - left, width))
                        break;
                    (inkLeft, inkRight) = (left, right);
                    if (space)
                        breakAfter = stop + 1;
                }
                if (stop != pending.Count)
                {
                    // A visible space can itself be the first item on the next line.
                    if (!wrap || stop == start || (breakAfter <= start && !IsBreakSpace(pending[stop].Glyph.Source)))
                        throw Overflow(path);
                    if (breakAfter > start)
                        stop = breakAfter;
                }
                var row = ImmutableArray.CreateBuilder<RunGlyph>(stop - start);
                for (var index = start; index < stop; index++)
                {
                    var value = pending[index];
                    row.Add(value with { Glyph = value.Glyph with { X = value.Glyph.X - origin - inkLeft } });
                }
                var last = row[^1].Glyph;
                var measured = IsBreakSpace(last.Source) ? Math.Min(width, last.X + last.Advance) : last.X + last.Advance;
                lines.Add(CreateParagraphLine(row.MoveToImmutable(), Math.Max(measured, inkRight - inkLeft), inkSize));
                start = stop;
            }
            pending.Clear();
        }
    }

    private static bool IsBreakSpace(string text) => text == " ";

    private static TrueTypeFont.InkBounds? VisibleBreakInk(ShapedGlyph glyph) =>
        IsBreakSpace(glyph.Source) ? glyph.Font.GlyphBounds(glyph.Index) : null;

    private static ParagraphLine CreateParagraphLine(ImmutableArray<RunGlyph> glyphs, double width, double size)
    {
        var top = double.PositiveInfinity;
        var bottom = double.NegativeInfinity;
        var left = double.PositiveInfinity;
        var right = double.NegativeInfinity;
        foreach (var value in glyphs)
        {
            var glyph = value.Glyph;
            if (glyph.Font.GlyphBounds(glyph.Index) is not { } ink)
                continue;
            var scale = size / glyph.Font.UnitsPerEm;
            top = Math.Min(top, -ink.YMax * scale);
            bottom = Math.Max(bottom, -ink.YMin * scale);
            left = Math.Min(left, glyph.X + ink.XMin * scale);
            right = Math.Max(right, glyph.X + ink.XMax * scale);
        }
        return new ParagraphLine(glyphs, width, top, bottom, left, right);
    }

    private static (double Top, double Bottom) ParagraphInk(ImmutableArray<ParagraphLine> lines, int start, int count, PdfStyle style)
    {
        var leading = Leading(style);
        var size = style.FontSize!.Value;
        var top = double.PositiveInfinity;
        var bottom = double.NegativeInfinity;
        for (var index = 0; index < count; index++)
        {
            var line = lines[start + index];
            var baseline = index * leading + size;
            top = Math.Min(top, baseline + line.InkTop);
            bottom = Math.Max(bottom, baseline + line.InkBottom);
        }
        return (top, bottom);
    }

    private void PaintParagraphLine(int key, ParagraphLine line, ImmutableArray<string?> languages, PdfBox box, PdfStyle style,
        string path, ImmutableArray<PdfPaint>.Builder paint, Dictionary<int, PdfSemanticNode> spans, ref int order,
        bool flowing = false)
    {
        var size = style.FontSize!.Value;
        var x = TextX(line.InkLeft, line.InkRight, box.X + Alignment(style, box.Width, line.Width), size, path, flowing, run: line.Glyphs);
        var color = style.TextColor!.Value;
        var baseline = box.Y + size;
        if (!InkFitsPage(baseline, line.InkTop, line.InkBottom))
            throw Overflow(path);
        var index = 0;
        while (index < line.Glyphs.Length)
        {
            var run = line.Glyphs[index].Run;
            var glyphs = ImmutableArray.CreateBuilder<ShapedGlyph>();
            do
            {
                glyphs.Add(line.Glyphs[index++].Glyph);
            } while (index < line.Glyphs.Length && line.Glyphs[index].Run == run);

            var owner = key;
            int? logicalOrder = order++;
            if (languages[run] is { } language)
            {
                if (!spans.TryGetValue(run, out var span))
                {
                    span = new PdfSemanticNode(NewKey(path), "Span", [], language, LogicalOrder: logicalOrder);
                    spans.Add(run, span);
                }
                owner = span.Key;
                logicalOrder = null;
            }
            var shaped = new ShapedLine(glyphs.ToImmutable(), line.Width);
            paint.Add(new PdfSemanticPaint(owner, new PdfTextPaint(shaped, x, baseline, size, color.Red, color.Green, color.Blue),
                logicalOrder));
        }
    }

    private const double PdfOperand = 0.000001;

    // The text matrix serializes the difference before rounding, in bottom-left coordinates.
    private double PdfBaseline(double topLeftBaseline) => PdfNumber.EmittedValue(_pageHeight - topLeftBaseline);

    private double PhysicalBaseline(double topLeftBaseline) => PdfNumber.EmittedValue(_pageHeight) - PdfBaseline(topLeftBaseline);

    private double ShiftToClearInkTop(double baseline, double inkTop, double top)
    {
        if (baseline + inkTop >= top + PdfOperand)
            return 0;
        var maximumPdfBaseline = PdfNumber.EmittedValue(_pageHeight) + inkTop - top;
        if (Fits(PdfBaseline(baseline), maximumPdfBaseline))
            return 0;
        var lastSafeOperand = Math.Floor((maximumPdfBaseline + LayoutTolerance) / PdfOperand) * PdfOperand;
        var nominalShift = top - (baseline + inkTop);
        var emittedShift = _pageHeight - (lastSafeOperand + PdfOperand / 2) - baseline + LayoutTolerance;
        return Math.Max(nominalShift, emittedShift);
    }

    private bool InkFitsPage(double topLeftBaseline, double inkTop, double inkBottom)
        => InkFitsBetween(topLeftBaseline, inkTop, inkBottom, 0, PdfNumber.EmittedValue(_pageHeight));

    private bool InkFitsBetween(double topLeftBaseline, double inkTop, double inkBottom, double top, double bottom)
    {
        if (topLeftBaseline + inkTop >= top + PdfOperand && topLeftBaseline + inkBottom <= bottom - PdfOperand)
            return true;
        var physicalBaseline = PhysicalBaseline(topLeftBaseline);
        return Fits(top, physicalBaseline + inkTop) && Fits(physicalBaseline + inkBottom, bottom);
    }

    private double TextX(double leftInk, double rightInk, double preferred, double size, string path, bool flowing,
        ImmutableArray<ShapedGlyph> glyphs = default, ImmutableArray<RunGlyph> run = default)
    {
        var minimum = -leftInk;
        var pageWidth = PdfNumber.EmittedValue(_pageWidth);
        var maximum = pageWidth - rightInk;
        var x = flowing && minimum <= maximum ? Math.Clamp(preferred, minimum, maximum) : preferred;
        const double operand = PdfOperand;
        const double halfOperand = operand / 2;
        if (Fits(minimum + halfOperand, x) && Fits(x, maximum - halfOperand))
            return x;

        var emittedSize = PdfNumber.EmittedValue(size);
        var lower = double.NegativeInfinity;
        var upper = double.PositiveInfinity;
        if (CheckOrigins(x, measure: flowing))
            return x;
        if (!flowing || lower > upper)
            throw Overflow(path);

        // The feasible interval can include a half-unit tie at either end. Round-trip the chosen origin.
        var inset = Math.Min(LayoutTolerance, (upper - lower) / 2);
        var firstSafe = lower + inset;
        var lastSafe = upper - inset;
        x = firstSafe <= lastSafe ? Math.Clamp(preferred, firstSafe, lastSafe) : (lower + upper) / 2;
        return CheckOrigins(x, measure: false) ? x : throw Overflow(path);

        bool CheckOrigins(double origin, bool measure)
        {
            var fits = true;
            if (!run.IsDefault)
                foreach (var item in run)
                    Inspect(item.Glyph);
            if (!glyphs.IsDefault)
                foreach (var glyph in glyphs)
                    Inspect(glyph);
            return fits;

            void Inspect(ShapedGlyph glyph)
            {
                if (glyph.Font.GlyphBounds(glyph.Index) is not { } ink)
                    return;
                var scale = emittedSize / glyph.Font.UnitsPerEm;
                var emitted = PdfNumber.EmittedValue(origin + glyph.X);
                var first = -ink.XMin * scale;
                var last = pageWidth - ink.XMax * scale;
                fits &= Fits(first, emitted) && Fits(emitted, last);
                if (measure)
                {
                    var firstOperand = Math.Ceiling((first - LayoutTolerance) / operand) * operand;
                    var lastOperand = Math.Floor((last + LayoutTolerance) / operand) * operand;
                    if (firstOperand > lastOperand)
                    {
                        lower = double.PositiveInfinity;
                        upper = double.NegativeInfinity;
                    }
                    else
                    {
                        lower = Math.Max(lower, firstOperand - halfOperand - glyph.X);
                        upper = Math.Min(upper, lastOperand + halfOperand - glyph.X);
                    }
                }
            }
        }
    }

    private static double Alignment(PdfStyle style, double available, double used)
        => Alignment(style.Alignment ?? PdfTextAlignment.Left, available, used);

    private static double Alignment(PdfTextAlignment alignment, double available, double used) => alignment switch
    {
        PdfTextAlignment.Center => (available - used) / 2,
        PdfTextAlignment.Right => available - used,
        _ => 0
    };

    private static double Leading(PdfStyle style) => style.FontSize!.Value * style.LineSpacing!.Value;
}
