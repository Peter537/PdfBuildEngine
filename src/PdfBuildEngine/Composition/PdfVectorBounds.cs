using System.Numerics;

namespace PdfBuildEngine;

internal sealed partial class PdfFixedLayout
{
    private bool VectorMayCover(PdfPathPaint path, FlowInk ink, PdfTextPaint text)
    {
        if (Emitted(path.Alpha) == 0 || path.PlacementClip is { } placement && !IntersectClip(placement, null, ref ink) ||
            path.Clip is { } clip && !IntersectClip(clip, path.Transform, ref ink))
            return false;
        if (!_vectorInk.TryGetValue(path, out var bounds))
            _vectorInk.Add(path, bounds = VectorInk(path));
        if (SeparateInk(bounds, ink))
            return false;
        ink = IntersectInk(bounds, ink);
        var baseline = PhysicalBaseline(text.Baseline);
        var size = Emitted(text.Size);
        foreach (var glyph in text.Text.Glyphs)
        {
            token.ThrowIfCancellationRequested();
            if (GlyphCovers(glyph, ink, Emitted(text.X + glyph.X), baseline, size / glyph.Font.UnitsPerEm))
                return true;
        }
        return false;
    }

    private static PaintMatrix EmittedMatrix(PaintMatrix? transform)
    {
        var m = transform ?? new PaintMatrix(1, 0, 0, 1, 0, 0);
        return new(Emitted(m.A), Emitted(m.B), Emitted(m.C), Emitted(m.D), Emitted(m.X), Emitted(m.Y));
    }

    private static double Emitted(double value) => PdfNumber.EmittedValue(value);

    private static VectorPoint MapPoint(PaintMatrix m, double x, double y) =>
        new(m.A * x + m.C * y + m.X, m.B * x + m.D * y + m.Y);

    private static bool IntersectClip(PaintBounds clip, PaintMatrix? transform, ref FlowInk ink)
    {
        var m = EmittedMatrix(transform);
        var origin = MapPoint(m, Emitted(clip.X), Emitted(clip.Y));
        var width = Emitted(clip.Width);
        var height = Emitted(clip.Height);
        var edgeX = new VectorPoint(m.A * width, m.B * width);
        var edgeY = new VectorPoint(m.C * height, m.D * height);

        var box = new FlowInk(origin.Y + Math.Min(0, edgeX.Y) + Math.Min(0, edgeY.Y),
            origin.Y + Math.Max(0, edgeX.Y) + Math.Max(0, edgeY.Y),
            origin.X + Math.Min(0, edgeX.X) + Math.Min(0, edgeY.X),
            origin.X + Math.Max(0, edgeX.X) + Math.Max(0, edgeY.X));
        if (SeparateInk(ink, box))
            return false;
        var target = ink;
        // The other two separating axes are the normals of the clip's transformed edges.
        if (!Overlaps(-m.B, m.A) || !Overlaps(-m.D, m.C))
            return false;
        ink = IntersectInk(ink, box);
        return true;

        bool Overlaps(double x, double y)
        {
            var start = origin.X * x + origin.Y * y;
            var u = edgeX.X * x + edgeX.Y * y;
            var v = edgeY.X * x + edgeY.Y * y;
            var first = start + Math.Min(0, u) + Math.Min(0, v);
            var last = start + Math.Max(0, u) + Math.Max(0, v);
            var inkFirst = (x >= 0 ? target.Left : target.Right) * x + (y >= 0 ? target.Top : target.Bottom) * y;
            var inkLast = (x >= 0 ? target.Right : target.Left) * x + (y >= 0 ? target.Bottom : target.Top) * y;
            // Err towards retaining a mask when roundoff could change a separating-axis comparison.
            var error = 1e-14 * Math.Max(1, Math.Abs(start) + Math.Abs(u) + Math.Abs(v) + Math.Abs(inkFirst) + Math.Abs(inkLast));
            return first <= inkLast + error && inkFirst <= last + error;
        }
    }

    private FlowInk VectorInk(PdfPathPaint path)
    {
        var m = EmittedMatrix(path.Transform);
        var bounds = FlowInk.Empty;
        foreach (var step in path.Steps)
        {
            token.ThrowIfCancellationRequested();
            if (step.Kind is PathStepKind.Close)
                continue;
            Include(step.X, step.Y);
            if (step.Kind is PathStepKind.Cubic)
            {
                Include(step.X2, step.Y2);
                Include(step.X3, step.Y3);
            }
        }
        if (path.Stroke is null || bounds == FlowInk.Empty)
            return bounds;

        // A cubic stays within its control hull. The default miter cannot reach beyond ten half-widths.
        var radius = 5 * Emitted(path.StrokeWidth);
        var dx = radius * Math.Sqrt(m.A * m.A + m.C * m.C);
        var dy = radius * Math.Sqrt(m.B * m.B + m.D * m.D);
        return new(bounds.Top - dy, bounds.Bottom + dy, bounds.Left - dx, bounds.Right + dx);

        void Include(double x, double y)
        {
            var point = MapPoint(m, Emitted(x), Emitted(y));
            bounds = bounds.Union(new(point.Y, point.Y, point.X, point.X));
        }
    }

    private double VectorHeight(PdfVectorPath vector, string path)
    {
        if (vector is null || vector.Steps.IsDefaultOrEmpty)
            throw Error("DEF001", "A drawing requires path commands.", path);
        if (vector.Steps.Length + (vector.Dashes.IsDefault ? 0L : vector.Dashes.Length) > options.Limits.MaxVectorTerms)
            throw Error("VEC002", "The document exceeds the configured vector path limit.", path);
        var matrix = vector.Transform ?? PdfTransform.Identity;
        if (!Valid(matrix.B, matrix.D) || !Valid(0, matrix.Y))
            throw Error("VEC001", "The vector path is invalid.", path);
        foreach (var step in vector.Steps)
        {
            token.ThrowIfCancellationRequested();
            if (!Enum.IsDefined(step.Operator))
                throw Error("DEF001", "The vector drawing contains an unknown operator.", path);
            if (step.Operator != PdfVectorOperator.Close &&
                (!Valid(step.X, step.Y) || step.Operator == PdfVectorOperator.Cubic &&
                    (!Valid(step.X2, step.Y2) || !Valid(step.X3, step.Y3))))
                throw Overflow(path);
        }

        var b = PdfNumber.EmittedValue(matrix.B);
        var d = PdfNumber.EmittedValue(matrix.D);
        var translation = PdfNumber.EmittedValue(matrix.Y);
        var radius = vector.Stroke is null ? 0 : PdfNumber.EmittedValue(vector.StrokeWidth) / 2;
        if (vector.Stroke is not null && (!(vector.StrokeWidth is > 0 and <= PdfReal.MaxMagnitude) || radius <= 0))
            throw Error("VEC001", "The vector path is invalid.", path);
        var dash = vector.Stroke is not null && !vector.Dashes.IsDefaultOrEmpty
            ? new PdfDashPattern(vector.Dashes, token) : null;
        var extent = 1.0;
        var phase = 0.0;
        VectorPoint start = default, current = default, firstTangent = default, previousTangent = default;
        var firstPainted = false;
        foreach (var step in vector.Steps)
        {
            token.ThrowIfCancellationRequested();
            if (step.Operator == PdfVectorOperator.Move)
            {
                start = current = EmittedPoint(step.X, step.Y);
                Reset();
                continue;
            }

            var end = step.Operator switch
            {
                PdfVectorOperator.Close => start,
                PdfVectorOperator.Cubic => EmittedPoint(step.X3, step.Y3),
                _ => EmittedPoint(step.X, step.Y)
            };
            if (vector.Stroke is null)
            {
                var height = step.Operator == PdfVectorOperator.Cubic
                    ? new PdfStrokeCurve(current, EmittedPoint(step.X, step.Y), EmittedPoint(step.X2, step.Y2), end, token)
                        .Height(b, d, translation, 0, true, null, 0, out _)
                    : current == end ? extent : Math.Max(Y(current), Y(end));
                extent = Math.Max(extent, height);
                current = end;
                continue;
            }
            var line = end.MicroPoints - current.MicroPoints;
            var direction = line.Unit;
            var outgoing = line * 0.000001;
            var incoming = outgoing;
            var length = 0.0;
            if (step.Operator == PdfVectorOperator.Cubic)
            {
                var curve = new PdfStrokeCurve(current, EmittedPoint(step.X, step.Y), EmittedPoint(step.X2, step.Y2), end, token);
                outgoing = curve.StartTangent;
                incoming = curve.EndTangent;
                extent = Math.Max(extent, curve.Height(b, d, translation, radius, vector.Fill is not null, dash, phase, out length));
            }
            else if (direction != default)
            {
                if (vector.Fill is not null)
                    extent = Math.Max(extent, Math.Max(Y(current), Y(end)));
                if (dash is null)
                    IncludeLine(0, 1);
                else
                {
                    length = line.Length;
                    var first = dash.ToNextInk(phase);
                    var last = length - dash.ToPreviousInk(dash.Advance(phase, length));
                    if (first < last)
                        IncludeLine(first / length, last / length);
                }
            }

            if (outgoing != default)
            {
                if (dash is null || dash.WithinInk(phase))
                    Join(current, previousTangent, outgoing);
                if (firstTangent == default)
                {
                    firstTangent = outgoing;
                    firstPainted = dash is null || dash.ToNextInk(phase) == 0;
                }
                previousTangent = incoming;
            }
            if (dash is not null)
                phase = dash.Advance(phase, length);
            current = end;
            if (step.Operator == PdfVectorOperator.Close)
            {
                // Preserve the closing join for a dash that remains painted across the seam.
                if (firstPainted && (dash is null || dash.WithinInk(phase)))
                    Join(current, previousTangent, firstTangent);
                Reset();
            }

            void IncludeLine(double first, double last)
            {
                var edge = Math.Abs(NormalY(direction)) * radius;
                extent = Math.Max(extent, Math.Max(Y(VectorPoint.Lerp(current, end, first)),
                    Y(VectorPoint.Lerp(current, end, last))) + edge);
            }
        }

        if (vector.Clip is not { } clip)
            return extent;
        var x = PdfNumber.EmittedValue(clip.X);
        var y = PdfNumber.EmittedValue(clip.Y);
        var farClipX = b >= 0 ? x + PdfNumber.EmittedValue(clip.Width) : x;
        var farClipY = d >= 0 ? y + PdfNumber.EmittedValue(clip.Height) : y;
        return Math.Min(extent, Math.Max(1, Y(new VectorPoint(farClipX, farClipY))));

        void Reset()
        {
            phase = 0;
            firstPainted = false;
            firstTangent = previousTangent = default;
        }

        void Join(VectorPoint at, VectorPoint previous, VectorPoint next)
        {
            if (previous == default || next == default)
                return;
            var before = previous.Unit;
            var after = next.Unit;
            // PDF's default miter limit is ten times the half-width.
            var denominator = 1 + before.X * after.X + before.Y * after.Y;
            if (!WithinMiterLimit(denominator, previous, next))
                return;
            var outside = -(NormalY(before) + NormalY(after)) * Math.Sign(VectorPoint.Cross(before, after));
            extent = Math.Max(extent, Y(at) + radius * outside / denominator);
        }

        double Y(VectorPoint point) => b * point.X + d * point.Y + translation;
        double NormalY(VectorPoint direction) => d * direction.X - b * direction.Y;
        static bool Valid(double x, double y) => Math.Abs(x) <= PdfReal.MaxMagnitude && Math.Abs(y) <= PdfReal.MaxMagnitude;
        static VectorPoint EmittedPoint(double x, double y) => new(PdfNumber.EmittedValue(x), PdfNumber.EmittedValue(y));
    }

    private static bool WithinMiterLimit(double denominator, VectorPoint previous, VectorPoint next)
    {
        const double limit = 0.02;
        if (Math.Abs(denominator - limit) > 1e-14)
            return denominator > limit;

        // Near the threshold, compare the emitted tangents without normalizing or taking a square root.
        // For a negative dot product, cos(angle) >= -49/50 is equivalent to 99 dot² <= 2401 cross².
        var a = previous.MicroPoints;
        var b = next.MicroPoints;
        var dot = (BigInteger)(long)a.X * (long)b.X + (BigInteger)(long)a.Y * (long)b.Y;
        var cross = (BigInteger)(long)a.X * (long)b.Y - (BigInteger)(long)a.Y * (long)b.X;
        return 99 * dot * dot <= 2401 * cross * cross;
    }
}
