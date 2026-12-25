using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace PdfBuildEngine;

internal sealed class TrueTypeFont
{
    private readonly ushort[] _advances;
    private readonly ReadOnlyMemory<byte> _cmap;
    private readonly int _cmapFormat;
    private readonly Dictionary<uint, short> _kerning;
    private readonly Dictionary<string, ReadOnlyMemory<byte>> _tables;
    private readonly int[] _glyphOffsets;
    private readonly List<Component>?[] _components;
    private readonly bool[] _hasContours;
    private readonly Dictionary<ushort, InkBounds?> _inkBounds = [];
    private readonly bool _allowSubsetting;
    private readonly int _longMetrics;

    private TrueTypeFont(ReadOnlyMemory<byte> bytes)
    {
        Identity = Convert.ToHexString(SHA256.HashData(bytes.Span));
        _tables = ReadTables(bytes);
        var tables = _tables;
        if (tables.ContainsKey("fvar") || tables.ContainsKey("COLR") || tables.ContainsKey("CFF ") ||
            tables.ContainsKey("CFF2") || tables.ContainsKey("CBDT") || tables.ContainsKey("sbix") ||
            tables.ContainsKey("SVG "))
            throw Invalid("FNT002", "The font uses an unsupported outline format.");

        var head = Required(tables, "head", 54).Span;
        var hhea = Required(tables, "hhea", 36).Span;
        var maxp = Required(tables, "maxp", 32).Span;
        var os2 = Required(tables, "OS/2", 10).Span;
        var post = Required(tables, "post", 32).Span;
        var osVersion = U16(os2, 0);
        var osMinimum = osVersion switch { 0 => 68, 1 => 86, 2 or 3 or 4 => 96, 5 => 100, _ => throw Invalid() };
        if (os2.Length < osMinimum || (osVersion == 0 && os2.Length is > 68 and < 78))
            throw Invalid();
        var permissions = U16(os2, 8);
        // Bitmap strikes and vertical phantom-point metrics can affect glyph rendering.
        HasBitmapStrikes = tables.ContainsKey("EBDT") || tables.ContainsKey("bdat");
        _allowSubsetting = (permissions & 0x0100) == 0 && !HasBitmapStrikes &&
            !tables.ContainsKey("vhea") && !tables.ContainsKey("vmtx");
        var use = permissions & 0x000e;
        if (osVersion >= 3 && ((permissions & 1) != 0 || use is not (0 or 2 or 4 or 8)))
            throw Invalid();
        if (((use & 8) == 0 && (use & 6) != 0) || (osVersion >= 2 && (permissions & 0x0200) != 0))
            throw Invalid("FNT003", "The font does not permit this outline embedding mode.");

        UnitsPerEm = U16(head, 18);
        var glyphCount = U16(maxp, 4);
        var metricCount = U16(hhea, 34);
        _longMetrics = metricCount;
        if (U32(head, 0) != 0x00010000 || U32(head, 12) != 0x5F0F3CF5 ||
            U32(maxp, 0) != 0x00010000 || UnitsPerEm is < 16 or > 16384 ||
            glyphCount < 2 || metricCount == 0 || metricCount > glyphCount)
            throw Invalid();

        var glyf = Required(tables, "glyf", 0);
        var locaKind = I16(head, 50);
        if (locaKind is not (0 or 1))
            throw Invalid();
        var offsetSize = locaKind == 0 ? 2 : 4;
        var loca = Required(tables, "loca", (glyphCount + 1) * offsetSize).Span;
        var hmtx = Required(tables, "hmtx", metricCount * 4 + (glyphCount - metricCount) * 2).Span;
        var components = new List<Component>?[glyphCount];
        _components = components;
        _glyphOffsets = new int[glyphCount + 1];
        var outlines = new OutlineExtent[glyphCount];
        uint previousOffset = 0;
        for (var i = 0; i <= glyphCount; i++)
        {
            var offset = locaKind == 0 ? (uint)U16(loca, i * 2) * 2 : U32(loca, i * 4);
            if (offset < previousOffset || offset > glyf.Length || (i == 0 && offset != 0))
                throw Invalid();
            if (i != 0 && offset > previousOffset)
            {
                var outline = glyf.Span.Slice((int)previousOffset, (int)(offset - previousOffset));
                components[i - 1] = CheckGlyph(outline, glyphCount, maxp, out outlines[i - 1]);
                OutlineYMin = Math.Min(OutlineYMin, I16(outline, 4));
                OutlineYMax = Math.Max(OutlineYMax, I16(outline, 8));
            }
            _glyphOffsets[i] = (int)offset;
            previousOffset = offset;
        }
        CheckComponentGraph(components, outlines, maxp);
        _hasContours = outlines.Select(outline => outline.Contours > 0).ToArray();

        _advances = new ushort[glyphCount];
        for (var i = 0; i < _advances.Length; i++)
            _advances[i] = U16(hmtx, Math.Min(i, metricCount - 1) * 4);

        (_cmap, _cmapFormat) = SelectCmap(Required(tables, "cmap", 4), glyphCount);
        _kerning = ReadKerning(tables.GetValueOrDefault("kern"), glyphCount);
        PostScriptName = ReadName(Required(tables, "name", 6).Span);
        XMin = I16(head, 36);
        YMin = I16(head, 38);
        XMax = I16(head, 40);
        YMax = I16(head, 42);
        Ascent = I16(hhea, 4);
        Descent = I16(hhea, 6);
        var cap = osVersion < 2 ? 0 : I16(os2, 88);
        if (cap <= 0)
        {
            var capital = Glyph('H');
            if (capital != 0)
            {
                var offset = locaKind == 0 ? U16(loca, capital * 2) * 2 : (int)U32(loca, capital * 4);
                var next = locaKind == 0 ? U16(loca, (capital + 1) * 2) * 2 : (int)U32(loca, (capital + 1) * 4);
                if (next > offset)
                    cap = I16(glyf.Span, offset + 8);
            }
        }
        CapHeight = cap > 0 ? cap : Ascent;
        ItalicAngle = unchecked((int)U32(post, 4)) / 65536.0;
        IsMonospace = U32(post, 12) != 0;
        if (XMax < XMin || YMax < YMin || Ascent <= 0 || Descent > 0)
            throw Invalid();
    }

    internal string Identity { get; }
    internal string PostScriptName { get; }
    internal int UnitsPerEm { get; }
    internal int XMin { get; }
    internal int YMin { get; }
    internal int XMax { get; }
    internal int YMax { get; }
    internal int OutlineYMin { get; }
    internal int OutlineYMax { get; }
    internal int Ascent { get; }
    internal int Descent { get; }
    internal int CapHeight { get; }
    internal double ItalicAngle { get; }
    internal bool IsMonospace { get; }

    internal static TrueTypeFont Parse(ReadOnlyMemory<byte> bytes, string? path = null, int maxBytes = 32 * 1024 * 1024)
    {
        if (bytes.Length > maxBytes)
            throw PdfValidationException.Error("FNT005", PdfDiagnosticStage.Typography,
                "The font exceeds the configured asset limit.", path);
        try
        {
            return new TrueTypeFont(bytes);
        }
        catch (PdfValidationException ex)
        {
            throw PdfValidationException.Error(ex.Diagnostic.Id, PdfDiagnosticStage.Typography, ex.Diagnostic.Message, path);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException or DecoderFallbackException)
        {
            throw PdfValidationException.Error("FNT001", PdfDiagnosticStage.Typography, "The TrueType font is malformed.", path);
        }
    }

    internal ushort Glyph(int scalar)
    {
        var map = _cmap.Span;
        if (_cmapFormat == 12)
        {
            var count = (int)U32(map, 12);
            var low = 0;
            var high = count - 1;
            while (low <= high)
            {
                var middle = low + (high - low) / 2;
                var index = 16 + middle * 12;
                var start = U32(map, index);
                var end = U32(map, index + 4);
                if (scalar < start)
                    high = middle - 1;
                else if (scalar > end)
                    low = middle + 1;
                else
                    return (ushort)(U32(map, index + 8) + scalar - start);
            }
            return 0;
        }

        if (scalar > ushort.MaxValue)
            return 0;
        var segments = U16(map, 6) / 2;
        var lowSegment = 0;
        var highSegment = segments - 1;
        while (lowSegment < highSegment)
        {
            var middle = lowSegment + (highSegment - lowSegment) / 2;
            if (scalar > U16(map, 14 + middle * 2))
                lowSegment = middle + 1;
            else
                highSegment = middle;
        }

        var startCode = U16(map, 16 + segments * 2 + lowSegment * 2);
        if (scalar < startCode || scalar > U16(map, 14 + lowSegment * 2))
            return 0;
        return SegmentGlyph(map, segments, lowSegment, startCode, scalar);
    }

    internal int Advance(ushort glyph) => _advances[glyph];
    internal bool HasBitmapStrikes { get; }
    internal int Kerning(ushort left, ushort right) => _kerning.GetValueOrDefault(((uint)left << 16) | right);
    internal double PdfUnits(int fontUnits) => fontUnits * 1000.0 / UnitsPerEm;

    internal readonly record struct Bounds(int XMin, int YMin, int XMax, int YMax);

    internal readonly record struct InkBounds(double XMin, double YMin, double XMax, double YMax);

    internal InkBounds? GlyphBounds(ushort glyph)
    {
        if (!_hasContours[glyph])
            return null;
        if (_inkBounds.TryGetValue(glyph, out var cached))
            return cached;
        var outline = ReadBounds(_tables["glyf"].Span, _glyphOffsets[glyph] + 2);
        var left = I16(_tables["hmtx"].Span, BearingOffset(glyph, _longMetrics));
        InkBounds? bounds = new InkBounds(left, outline.YMin, left + outline.XMax - outline.XMin, outline.YMax);
        if (!HasBitmapStrikes && UnhintedOutline(glyph) is { } segments)
        {
            var minX = double.PositiveInfinity;
            var minY = double.PositiveInfinity;
            var maxX = double.NegativeInfinity;
            var maxY = double.NegativeInfinity;
            foreach (var (segment, start, end) in FilledOutlineEdges(segments))
                Include(segment, start, end);

            var shift = left - outline.XMin;
            bounds = double.IsFinite(minX) ? new InkBounds(minX + shift, minY, maxX + shift, maxY) : null;

            void Include(OutlineSegment segment, double start, double end)
            {
                var a = segment.Quadratic;
                var b = segment.Linear;
                var (xMin, xMax) = Extent(new(a.X, b.X, segment.Start.X), start, end);
                var (yMin, yMax) = Extent(new(a.Y, b.Y, segment.Start.Y), start, end);
                minX = Math.Min(minX, xMin);
                maxX = Math.Max(maxX, xMax);
                minY = Math.Min(minY, yMin);
                maxY = Math.Max(maxY, yMax);
            }
        }
        _inkBounds.Add(glyph, bounds);
        return bounds;

        static (double Min, double Max) Extent(OutlineCoordinate curve, double start, double end)
        {
            var first = curve.At(start);
            var last = curve.At(end);
            var min = Math.Min(first, last);
            var max = Math.Max(first, last);
            if (curve.Quadratic == 0)
                return (min, max);
            var t = -curve.Linear / (2 * curve.Quadratic);
            if (t <= start || t >= end)
                return (min, max);
            var extremum = curve.At(t);
            return (Math.Min(min, extremum), Math.Max(max, extremum));
        }
    }

    internal double GlyphHighestInStrip(ushort glyph, double left, double right)
    {
        if (GlyphBounds(glyph) is not { } bounds || right <= bounds.XMin || left >= bounds.XMax)
            return double.NegativeInfinity;
        if (left <= bounds.XMin && right >= bounds.XMax || HasBitmapStrikes || UnhintedOutline(glyph) is not { } segments)
            return bounds.YMax;
        var glyphXMin = I16(_tables["glyf"].Span, _glyphOffsets[glyph] + 2);
        var bearing = I16(_tables["hmtx"].Span, BearingOffset(glyph, _longMetrics));
        left -= bearing - glyphXMin;
        right -= bearing - glyphXMin;

        var highest = double.NegativeInfinity;
        Span<double> cuts = stackalloc double[6];
        Span<double> roots = stackalloc double[2];
        foreach (var (segment, start, end) in FilledOutlineEdges(segments))
        {
            var a = segment.Quadratic;
            var b = segment.Linear;
            var x = new OutlineCoordinate(a.X, b.X, segment.Start.X);
            var y = new OutlineCoordinate(a.Y, b.Y, segment.Start.Y);
            cuts[0] = start;
            cuts[1] = end;
            var length = 2;
            var count = x.Roots(left, roots);
            for (var index = 0; index < count; index++)
                if (start < roots[index] && roots[index] < end)
                    cuts[length++] = roots[index];
            count = x.Roots(right, roots);
            for (var index = 0; index < count; index++)
                if (start < roots[index] && roots[index] < end)
                    cuts[length++] = roots[index];
            cuts[..length].Sort();
            for (var index = 1; index < length; index++)
            {
                var low = cuts[index - 1];
                var high = cuts[index];
                var midpoint = x.At((low + high) / 2);
                if (high <= low || midpoint <= left || midpoint >= right)
                    continue;
                highest = Math.Max(highest, Math.Max(y.At(low), y.At(high)));
                if (y.Quadratic != 0)
                {
                    var extremum = -y.Linear / (2 * y.Quadratic);
                    if (low < extremum && extremum < high)
                        highest = Math.Max(highest, y.At(extremum));
                }
            }
        }
        return highest;
    }

    private static IEnumerable<(OutlineSegment Segment, double Start, double End)> FilledOutlineEdges(List<OutlineSegment> segments)
    {
        if (segments.Count <= MaxFillSegments)
        {
            foreach (var segment in segments)
                foreach (var (start, end) in FilledIntervals(segment, segments, 0, 1))
                    yield return (segment, start, end);
            yield break;
        }

        // Sweep coincident boundaries on a shared parameter axis instead of comparing every pair.
        foreach (var group in segments.GroupBy(OutlineKey.From))
        {
            var reference = group.MaxBy(segment => segment.SpanSquared);
            var events = new List<(double Parameter, int Change)>();
            foreach (var edge in group)
            {
                if (!reference.TryOverlap(edge, out var from, out var to))
                    throw Invalid();
                var direction = to > from ? 1 : -1;
                events.Add((Math.Min(from, to), direction));
                events.Add((Math.Max(from, to), -direction));
            }
            foreach (var (start, end) in NonzeroIntervals(events, events[0].Parameter, 0))
                yield return (reference, start, end);
        }
    }

    private const int MaxFillSegments = 256;

    private List<OutlineSegment>? UnhintedOutline(ushort glyph)
    {
        var segments = new List<OutlineSegment>();
        var componentsLeft = MaxFillSegments;
        return AppendOutline(glyph, default, segments, ref componentsLeft) ? segments : null;
    }

    private bool AppendOutline(ushort glyph, OutlinePoint translation, List<OutlineSegment> segments, ref int componentsLeft)
    {
        if (!_hasContours[glyph])
            return true;
        var data = _tables["glyf"].Span[_glyphOffsets[glyph].._glyphOffsets[glyph + 1]];
        var contours = I16(data, 0);
        if (contours < 0)
        {
            var component = 10;
            ushort componentFlags;
            do
            {
                componentFlags = U16(data, component);
                // Point attachments, transforms, rounding and substituted metrics require conservative bounds.
                if (--componentsLeft < 0 || (componentFlags & 2) == 0 || (componentFlags & 0x3cc) != 0)
                    return false;
                var words = (componentFlags & 1) != 0;
                var xOffset = words ? I16(data, component + 4) : (sbyte)data[component + 4];
                var yOffset = words ? I16(data, component + 6) : (sbyte)data[component + 5];
                if (!AppendOutline(U16(data, component + 2), new OutlinePoint(translation.X + xOffset, translation.Y + yOffset),
                    segments, ref componentsLeft))
                    return false;
                component += words ? 8 : 6;
            } while ((componentFlags & 0x20) != 0);
            return true;
        }
        var count = U16(data, 8 + 2 * contours) + 1;
        var offset = 10 + 2 * contours;
        if (U16(data, offset) != 0)
            return false;
        offset += 2;
        Span<byte> flags = count <= 256 ? stackalloc byte[count] : new byte[count];
        for (var index = 0; index < count;)
        {
            var flag = data[offset++];
            var length = (flag & 8) == 0 ? 1 : data[offset++] + 1;
            flags.Slice(index, length).Fill(flag);
            index += length;
        }
        Span<OutlinePoint> points = count <= 256 ? stackalloc OutlinePoint[count] : new OutlinePoint[count];
        var x = 0;
        var y = 0;
        for (var i = 0; i < count; i++)
        {
            x += ReadDelta(data, ref offset, flags[i], 2, 0x10);
            points[i] = new OutlinePoint(x + translation.X, 0);
        }
        for (var i = 0; i < count; i++)
        {
            y += ReadDelta(data, ref offset, flags[i], 4, 0x20);
            points[i] = points[i] with { Y = y + translation.Y };
        }

        var firstSegment = segments.Count;
        var first = 0;
        for (var contour = 0; contour < contours; contour++)
        {
            firstSegment = segments.Count;
            var last = U16(data, 10 + 2 * contour);
            var start = (flags[first] & 1) != 0 ? points[first] : (flags[last] & 1) != 0 ? points[last]
                : OutlinePoint.Midpoint(points[last], points[first]);
            var previous = start;
            for (var i = first; i <= last; i++)
            {
                var point = points[i];
                if ((flags[i] & 1) != 0)
                {
                    AddSegment(previous, OutlinePoint.Midpoint(previous, point), point);
                    previous = point;
                }
                else
                {
                    var end = start;
                    if (i < last)
                        end = (flags[i + 1] & 1) != 0 ? points[++i] : OutlinePoint.Midpoint(point, points[i + 1]);
                    AddSegment(previous, point, end);
                    previous = end;
                }
            }
            AddSegment(previous, OutlinePoint.Midpoint(previous, start), start);
            first = last + 1;
        }

        return true;

        void AddSegment(OutlinePoint start, OutlinePoint control, OutlinePoint end)
        {
            if (start == end)
                return;
            var edge = new OutlineSegment(start, control, end);
            if (edge.IsStraight)
            {
                if (segments.Count > firstSegment && segments[^1].CanJoinLine(start, end))
                {
                    start = segments[^1].Start;
                    segments[^1] = new OutlineSegment(start, OutlinePoint.Midpoint(start, end), end);
                    return;
                }
                edge = edge with { Control = OutlinePoint.Midpoint(start, end) };
            }
            segments.Add(edge);
        }

        static int ReadDelta(ReadOnlySpan<byte> data, ref int offset, byte flags, int isShort, int sameOrPositive)
        {
            if ((flags & isShort) != 0)
            {
                var delta = data[offset++];
                return (flags & sameOrPositive) != 0 ? delta : -delta;
            }
            if ((flags & sameOrPositive) != 0)
                return 0;
            var value = I16(data, offset);
            offset += 2;
            return value;
        }
    }

    internal bool GlyphMayIntersect(ushort glyph, double left, double bottom, double right, double top)
    {
        if (HasBitmapStrikes || UnhintedOutline(glyph) is not { } segments)
            return true;
        var glyphXMin = I16(_tables["glyf"].Span, _glyphOffsets[glyph] + 2);
        var bearing = I16(_tables["hmtx"].Span, BearingOffset(glyph, _longMetrics));
        var shift = bearing - glyphXMin;
        left -= shift;
        right -= shift;
        var centerX = (left + right) / 2;
        var centerY = (bottom + top) / 2;
        foreach (var (segment, start, end) in FilledOutlineEdges(segments))
            if (Intersects(segment, start, end))
                return true;

        // With no boundary in the rectangle interior, its center determines the fill.
        var winding = 0;
        Span<double> crossings = stackalloc double[2];
        foreach (var segment in segments)
        {
            var xCurve = new OutlineCoordinate(segment.Quadratic.X, segment.Linear.X, segment.Start.X);
            var yCurve = new OutlineCoordinate(segment.Quadratic.Y, segment.Linear.Y, segment.Start.Y);
            var rootCount = yCurve.Roots(centerY, crossings);
            foreach (var t in crossings[..rootCount])
            {
                var direction = 2 * yCurve.Quadratic * t + yCurve.Linear;
                // Include the lower endpoint of a crossing, even when the curve starts or ends flat.
                var rises = direction > 0 || direction == 0 && t == 0 && yCurve.Quadratic > 0;
                var falls = direction < 0 || direction == 0 && t == 1 && yCurve.Quadratic > 0;
                if ((rises && t is >= 0 and < 1 || falls && t is > 0 and <= 1) && xCurve.At(t) > centerX)
                    winding += rises ? 1 : -1;
            }
        }
        return winding != 0;

        bool Intersects(OutlineSegment segment, double start, double end)
        {
            var xCurve = new OutlineCoordinate(segment.Quadratic.X, segment.Linear.X, segment.Start.X);
            var yCurve = new OutlineCoordinate(segment.Quadratic.Y, segment.Linear.Y, segment.Start.Y);
            Span<double> intervals = stackalloc double[10];
            intervals[0] = start;
            intervals[1] = end;
            var length = 2;
            AddInteriorRoots(xCurve, left, intervals, ref length);
            AddInteriorRoots(xCurve, right, intervals, ref length);
            AddInteriorRoots(yCurve, bottom, intervals, ref length);
            AddInteriorRoots(yCurve, top, intervals, ref length);
            intervals[..length].Sort();
            // Coordinate inequalities can change only at an edge crossing.
            for (var i = 1; i < length; i++)
            {
                if (intervals[i] <= intervals[i - 1])
                    continue;
                var midpoint = (intervals[i] + intervals[i - 1]) / 2;
                var testX = xCurve.At(midpoint);
                var testY = yCurve.At(midpoint);
                if (left < testX && testX < right && bottom < testY && testY < top)
                    return true;
            }
            return false;
        }

        static void AddInteriorRoots(OutlineCoordinate curve, double edge, Span<double> intervals, ref int length)
        {
            Span<double> crossings = stackalloc double[2];
            var count = curve.Roots(edge, crossings);
            foreach (var t in crossings[..count])
                if (t > intervals[0] && t < intervals[1])
                    intervals[length++] = t;
        }
    }

    private static IEnumerable<(double Start, double End)> FilledIntervals(OutlineSegment segment,
        List<OutlineSegment> segments, double start, double end)
    {
        List<(double Parameter, int Change)>? events = null;
        foreach (var other in segments)
        {
            if (other == segment || !segment.TryOverlap(other, out var from, out var to))
                continue;
            var low = Math.Max(start, Math.Min(from, to));
            var high = Math.Min(end, Math.Max(from, to));
            if (low >= high)
                continue;
            var change = to > from ? 1 : -1;
            events ??= [];
            events.Add((low, change));
            events.Add((high, -change));
        }
        if (events is null)
        {
            yield return (start, end);
            yield break;
        }

        // A coincident outline changes the fill only where the directed crossings do not cancel.
        foreach (var interval in NonzeroIntervals(events, start, segments.Count(other => other == segment), end))
            yield return interval;
    }

    private static IEnumerable<(double Start, double End)> NonzeroIntervals(List<(double Parameter, int Change)> events,
        double start, int crossings, double end = double.NegativeInfinity)
    {
        events.Sort(static (a, b) => a.Parameter.CompareTo(b.Parameter));
        var parameter = start;
        foreach (var (next, change) in events)
        {
            if (next > parameter && crossings != 0)
                yield return (parameter, next);
            parameter = next;
            crossings += change;
        }
        if (end > parameter && crossings != 0)
            yield return (parameter, end);
    }

    private readonly record struct OutlinePoint(double X, double Y)
    {
        internal static OutlinePoint Midpoint(OutlinePoint first, OutlinePoint second)
            => new((first.X + second.X) / 2, (first.Y + second.Y) / 2);

        public static OutlinePoint operator -(OutlinePoint first, OutlinePoint second)
            => new(first.X - second.X, first.Y - second.Y);
    }

    private readonly record struct OutlineSegment(OutlinePoint Start, OutlinePoint Control, OutlinePoint End)
    {
        internal OutlinePoint Linear => new(2 * (Control.X - Start.X), 2 * (Control.Y - Start.Y));
        internal OutlinePoint Quadratic => new(Start.X - 2 * Control.X + End.X, Start.Y - 2 * Control.Y + End.Y);
        internal bool IsStraight => Cross(Linear, Quadratic) == 0;
        internal double SpanSquared => Squared(Control - Start) + Squared(End - Start);

        private static double Squared(OutlinePoint point) => point.X * point.X + point.Y * point.Y;

        internal bool CanJoinLine(OutlinePoint start, OutlinePoint end)
        {
            if (End != start || !IsStraight)
                return false;
            var before = End - Start;
            var after = end - start;
            return Cross(before, after) == 0 && before.X * after.X + before.Y * after.Y > 0;
        }

        internal bool TryOverlap(OutlineSegment other, out double from, out double to)
        {
            from = to = 0;
            var a = Quadratic;
            var b = Linear;
            var otherA = other.Quadratic;
            var offset = other.Start - Start;
            var last = other.End - Start;
            var determinant = Cross(b, a);
            if (determinant == 0)
            {
                if (otherA != default || Cross(b, offset) != 0 || Cross(b, last) != 0)
                    return false;
                from = Math.Abs(b.X) >= Math.Abs(b.Y) ? offset.X / b.X : offset.Y / b.Y;
                to = Math.Abs(b.X) >= Math.Abs(b.Y) ? last.X / b.X : last.Y / b.Y;
                return true;
            }

            var otherB = other.Linear;
            var origin = Cross(offset, a);
            var scale = Cross(otherB, a);
            // In the basis (b, a), points on our parabola have coordinates (t, t²).
            // A coincident segment has t = (origin + scale * s) / determinant.
            if (scale == 0 || Cross(otherA, a) != 0 ||
                Cross(b, offset) * determinant != origin * origin ||
                Cross(b, otherB) * determinant != 2 * origin * scale ||
                Cross(b, otherA) * determinant != scale * scale)
                return false;
            from = (double)origin / (double)determinant;
            to = (double)Cross(last, a) / (double)determinant;
            return true;
        }

        // Font coordinates and implied midpoints are exact at half-unit precision.
        private static Int128 Cross(OutlinePoint first, OutlinePoint second)
            => (Int128)(first.X * 2) * (Int128)(second.Y * 2) - (Int128)(first.Y * 2) * (Int128)(second.X * 2);
    }

    private readonly record struct OutlineKey(Int128 XX, Int128 XY, Int128 YY, Int128 X, Int128 Y, Int128 Constant)
    {
        internal static OutlineKey From(OutlineSegment segment)
        {
            var px = (Int128)(segment.Start.X * 2);
            var py = (Int128)(segment.Start.Y * 2);
            var bx = (Int128)(segment.Linear.X * 2);
            var by = (Int128)(segment.Linear.Y * 2);
            var ax = (Int128)(segment.Quadratic.X * 2);
            var ay = (Int128)(segment.Quadratic.Y * 2);
            var determinant = bx * ay - by * ax;
            Span<Int128> coefficients = stackalloc Int128[6];
            if (determinant == 0)
            {
                coefficients[..3].Clear();
                coefficients[3] = by;
                coefficients[4] = -bx;
                coefficients[5] = bx * py - by * px;
            }
            else
            {
                // D × cross(b, point − start) − cross(point − start, a)² is zero along the parabola.
                var w = ax * py - ay * px;
                var u = by * px - bx * py;
                coefficients[0] = -ay * ay;
                coefficients[1] = 2 * ax * ay;
                coefficients[2] = -ax * ax;
                coefficients[3] = -determinant * by - 2 * ay * w;
                coefficients[4] = determinant * bx + 2 * ax * w;
                coefficients[5] = determinant * u - w * w;
            }
            Int128 divisor = 0;
            var sign = 0;
            foreach (var value in coefficients)
            {
                if (value == 0)
                    continue;
                if (sign == 0)
                    sign = Int128.Sign(value);
                divisor = GreatestCommonDivisor(divisor, Int128.Abs(value));
            }
            divisor *= sign;
            return new(coefficients[0] / divisor, coefficients[1] / divisor, coefficients[2] / divisor,
                coefficients[3] / divisor, coefficients[4] / divisor, coefficients[5] / divisor);
        }

        private static Int128 GreatestCommonDivisor(Int128 left, Int128 right)
        {
            while (right != 0)
                (left, right) = (right, left % right);
            return left;
        }
    }

    private readonly record struct OutlineCoordinate(double Quadratic, double Linear, double Constant)
    {
        internal double At(double t) => (Quadratic * t + Linear) * t + Constant;

        internal int Roots(double value, Span<double> roots)
        {
            var difference = Constant - value;
            if (Quadratic == 0)
            {
                if (Linear == 0)
                    return 0;
                roots[0] = -difference / Linear;
                return 1;
            }
            var discriminant = Linear * Linear - 4 * Quadratic * difference;
            if (discriminant < 0)
                return 0;
            if (discriminant == 0)
            {
                roots[0] = -Linear / (2 * Quadratic);
                return 1;
            }
            var numerator = -(Linear + Math.CopySign(Math.Sqrt(discriminant), Linear)) / 2;
            roots[0] = numerator / Quadratic;
            roots[1] = difference / numerator;
            return 2;
        }
    }

    private static int BearingOffset(int glyph, int longMetrics)
        => glyph < longMetrics ? glyph * 4 + 2 : longMetrics * 4 + (glyph - longMetrics) * 2;

    internal (string Name, byte[] Bytes, Bounds Bounds) BuildCidProgram(IEnumerable<ushort> glyphs, PdfFile file,
        CancellationToken token)
    {
        // The CIDToGIDMap supplies the character mapping for an embedded native TrueType CIDFont.
        var name = PostScriptName;
        var tables = _tables.Where(table => table.Key is not ("cmap" or "DSIG")).ToArray();
        if (_allowSubsetting && TrySubset(glyphs, file, token, out var subsetName, out var subset))
        {
            name = subsetName;
            tables = subset;
        }
        Array.Sort(tables, (left, right) => StringComparer.Ordinal.Compare(left.Key, right.Key));
        var headerSize = 12 + tables.Length * 16;
        var length = checked(headerSize + tables.Sum(table => Pad(table.Value.Length)));
        token.ThrowIfCancellationRequested();
        file.EnsureStreamPayloadCapacity(length);
        var program = new byte[length];
        var exponent = BitOperations.Log2((uint)tables.Length);
        var searchRange = 16 << exponent;
        Put32(program, 0, 0x00010000);
        Put16(program, 4, tables.Length);
        Put16(program, 6, searchRange);
        Put16(program, 8, exponent);
        Put16(program, 10, tables.Length * 16 - searchRange);

        var position = headerSize;
        var headOffset = 0;
        var bounds = default(Bounds);
        for (var i = 0; i < tables.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var (tableName, table) = tables[i];
            var record = 12 + i * 16;
            var tableData = program.AsSpan(position, Pad(table.Length));
            table.Span.CopyTo(tableData);
            if (tableName == "head")
            {
                headOffset = position;
                tableData.Slice(8, 4).Clear();
                bounds = ReadBounds(tableData, 36);
            }
            Encoding.ASCII.GetBytes(tableName, program.AsSpan(record, 4));
            Put32(program, record + 4, Checksum(tableData));
            Put32(program, record + 8, (uint)position);
            Put32(program, record + 12, (uint)table.Length);
            position += tableData.Length;
        }
        Put32(program, headOffset + 8, unchecked(0xB1B0AFBAu - Checksum(program)));
        return (name, program, bounds);
    }

    private bool TrySubset(IEnumerable<ushort> glyphs, PdfFile file, CancellationToken token, out string name,
        out KeyValuePair<string, ReadOnlyMemory<byte>>[] subset)
    {
        name = PostScriptName;
        subset = [];
        var retained = new byte[_components.Length];
        var pending = new Stack<ushort>();
        Include(0);
        foreach (var glyph in glyphs)
            Include(glyph);
        while (pending.TryPop(out var next))
        {
            token.ThrowIfCancellationRequested();
            if (_components[next] is { } components)
                foreach (var component in components)
                    Include(component.Glyph);
        }

        var retainedBytes = 0;
        var removedOutline = false;
        for (var glyph = 0; glyph < retained.Length; glyph++)
        {
            var length = _glyphOffsets[glyph + 1] - _glyphOffsets[glyph];
            if (retained[glyph] != 0)
                retainedBytes += length;
            else if (length != 0)
                removedOutline = true;
        }
        if (!removedOutline)
            return false;

        var sourceNames = _tables["name"].Span;
        var stringOffset = U16(sourceNames, 4);
        if (sourceNames.Length - stringOffset > ushort.MaxValue - 126 ||
            !TrySubsetMetrics(retained, token, out var head, out var hhea, out var hmtx))
            return false;
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        digest.AppendData(Convert.FromHexString(Identity));
        digest.AppendData(retained);
        name = file.ReserveFontSubsetTag(digest.GetHashAndReset()) + "+" + PostScriptName[..Math.Min(56, PostScriptName.Length)];

        // Preserve glyph IDs and metrics. Empty locations remove the unused outlines without
        // renumbering glyph references in composites, the CID map or the hinting programs.
        var source = _tables["glyf"].Span;
        var shortLocations = I16(_tables["head"].Span, 50) == 0;
        // Some readers reject a zero-length glyf table, even when no glyph has contours.
        var glyf = new byte[Math.Max(1, retainedBytes)];
        var loca = new byte[_glyphOffsets.Length * (shortLocations ? 2 : 4)];
        var offset = 0;
        for (var glyph = 0; glyph < _glyphOffsets.Length; glyph++)
        {
            token.ThrowIfCancellationRequested();
            if (shortLocations)
                Put16(loca, glyph * 2, offset / 2);
            else
                Put32(loca, glyph * 4, (uint)offset);
            if (glyph == retained.Length || retained[glyph] == 0)
                continue;
            var data = source[_glyphOffsets[glyph].._glyphOffsets[glyph + 1]];
            data.CopyTo(glyf.AsSpan(offset));
            offset += data.Length;
        }

        subset = _tables.Where(table => table.Key is "maxp" or "OS/2" or "post"
                or "cvt " or "fpgm" or "prep" or "gasp" or "hdmx" or "LTSH" or "VDMX")
            .Concat([new("head", head), new("hhea", hhea), new("hmtx", hmtx), new("loca", loca), new("glyf", glyf),
                new("name", SubsetNames(sourceNames, stringOffset, name))])
            .ToArray();
        return true;

        void Include(ushort glyph)
        {
            if (retained[glyph] != 0)
                return;
            retained[glyph] = 1;
            pending.Push(glyph);
        }
    }

    private bool TrySubsetMetrics(byte[] retained, CancellationToken token, out byte[] head, out byte[] hhea, out byte[] metrics)
    {
        head = _tables["head"].ToArray();
        hhea = _tables["hhea"].ToArray();
        var outlines = _tables["glyf"].Span;
        metrics = _tables["hmtx"].ToArray();
        var longMetrics = U16(hhea, 34);
        var bounds = default(Bounds);
        var minimumLeft = int.MaxValue;
        var minimumRight = int.MaxValue;
        var maximumExtent = int.MinValue;
        for (var glyph = 0; glyph < retained.Length; glyph++)
        {
            token.ThrowIfCancellationRequested();
            var bearing = BearingOffset(glyph, longMetrics);
            if (retained[glyph] == 0 || !_hasContours[glyph])
            {
                Put16(metrics, bearing, 0);
                continue;
            }
            var outline = ReadBounds(outlines, _glyphOffsets[glyph] + 2);
            bounds = minimumLeft == int.MaxValue ? outline :
                new Bounds(Math.Min(bounds.XMin, outline.XMin), Math.Min(bounds.YMin, outline.YMin),
                    Math.Max(bounds.XMax, outline.XMax), Math.Max(bounds.YMax, outline.YMax));
            var left = I16(metrics, bearing);
            var extent = left + outline.XMax - outline.XMin;
            minimumLeft = Math.Min(minimumLeft, left);
            minimumRight = Math.Min(minimumRight, _advances[glyph] - extent);
            maximumExtent = Math.Max(maximumExtent, extent);
        }

        if (minimumLeft == int.MaxValue)
            minimumLeft = minimumRight = maximumExtent = 0;
        if (minimumRight is < short.MinValue or > short.MaxValue || maximumExtent is < short.MinValue or > short.MaxValue)
            return false;
        Put16(head, 36, bounds.XMin);
        Put16(head, 38, bounds.YMin);
        Put16(head, 40, bounds.XMax);
        Put16(head, 42, bounds.YMax);
        Put16(hhea, 12, minimumLeft);
        Put16(hhea, 14, minimumRight);
        Put16(hhea, 16, maximumExtent);
        return true;
    }

    private static Bounds ReadBounds(ReadOnlySpan<byte> data, int offset) =>
        new(I16(data, offset), I16(data, offset + 2), I16(data, offset + 4), I16(data, offset + 6));

    private static byte[] SubsetNames(ReadOnlySpan<byte> source, int stringOffset, string name)
    {
        var unicode = Encoding.BigEndianUnicode.GetBytes(name);
        var ascii = Encoding.ASCII.GetBytes(name);
        var names = new byte[source.Length + unicode.Length + ascii.Length];
        source.CopyTo(names);
        unicode.CopyTo(names, source.Length);
        ascii.CopyTo(names, source.Length + unicode.Length);
        var count = U16(source, 2);
        for (var i = 0; i < count; i++)
        {
            var record = 6 + i * 12;
            if (U16(source, record + 6) != 6)
                continue;
            var platform = U16(source, record);
            if (platform is not (0 or 1 or 3))
                continue;
            var mac = platform == 1;
            Put16(names, record + 8, mac ? ascii.Length : unicode.Length);
            Put16(names, record + 10, source.Length - stringOffset + (mac ? unicode.Length : 0));
        }
        return names;
    }

    private static Dictionary<string, ReadOnlyMemory<byte>> ReadTables(ReadOnlyMemory<byte> bytes)
    {
        var input = bytes.Span;
        if (input.Length < 12)
            throw Invalid();
        if (U32(input, 0) != 0x00010000)
            throw Invalid("FNT002", "A static TrueType outline font is required.");
        var count = U16(input, 4);
        if (count is 0 or > 128 || 12 + count * 16 > input.Length)
            throw Invalid();
        var tables = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
        var extents = new List<(uint Start, uint End)>();
        for (var i = 0; i < count; i++)
        {
            var position = 12 + i * 16;
            var tagBytes = input.Slice(position, 4);
            foreach (var b in tagBytes)
                if (b is < 0x20 or > 0x7e)
                    throw Invalid();
            var tag = Encoding.ASCII.GetString(tagBytes);
            var offset = U32(input, position + 8);
            var size = U32(input, position + 12);
            if (offset < 12 + count * 16 || offset % 4 != 0 || offset > bytes.Length || size > bytes.Length - offset ||
                !tables.TryAdd(tag, bytes.Slice((int)offset, (int)size)))
                throw Invalid();
            if (size != 0)
                extents.Add((offset, offset + size));
        }
        extents.Sort((left, right) => left.Start.CompareTo(right.Start));
        for (var i = 1; i < extents.Count; i++)
            if (extents[i - 1].End > extents[i].Start)
                throw Invalid();
        return tables;
    }

    private static int Pad(int length) => checked(length + 3) & ~3;

    private static uint Checksum(ReadOnlySpan<byte> data)
    {
        uint result = 0;
        for (var offset = 0; offset < data.Length; offset += 4)
            result = unchecked(result + U32(data, offset));
        return result;
    }

    private static void Put16(Span<byte> output, int index, int value)
        => BinaryPrimitives.WriteUInt16BigEndian(output[index..], (ushort)value);

    private static void Put32(Span<byte> output, int index, uint value)
        => BinaryPrimitives.WriteUInt32BigEndian(output[index..], value);

    private static ReadOnlyMemory<byte> Required(Dictionary<string, ReadOnlyMemory<byte>> tables, string tag, int length)
        => tables.TryGetValue(tag, out var table) && table.Length >= length ? table : throw Invalid();

    private readonly record struct Component(ushort Glyph, int ParentPoint, int ChildPoint);

    private readonly record struct OutlineExtent(int Points, int Contours, int Depth, int Components);

    private static List<Component>? CheckGlyph(ReadOnlySpan<byte> glyph, int glyphCount,
        ReadOnlySpan<byte> maxp, out OutlineExtent extent)
    {
        if (glyph.Length < 10 || I16(glyph, 2) > I16(glyph, 6) || I16(glyph, 4) > I16(glyph, 8))
            throw Invalid();
        var contours = I16(glyph, 0);
        if (contours >= 0)
        {
            var points = CheckSimpleGlyph(glyph, contours);
            if (points > U16(maxp, 6) || contours > U16(maxp, 8))
                throw Invalid();
            extent = new OutlineExtent(points, contours, 0, 0);
            return null;
        }

        if (contours != -1)
            throw Invalid();
        extent = default;
        var references = new List<Component>();
        var maxComponents = U16(maxp, 28);
        var offset = 10;
        ushort flags;
        var hasInstructions = false;
        do
        {
            flags = U16(glyph, offset);
            var child = U16(glyph, offset + 2);
            var positionByOffset = (flags & 2) != 0;
            var words = (flags & 1) != 0;
            var componentSize = (words ? 8 : 6) + ((flags & 0xc8) switch
            {
                0 => 0, 8 => 2, 0x40 => 4, 0x80 => 8, _ => throw Invalid()
            });
            if (child >= glyphCount || references.Count >= maxComponents ||
                (references.Count == 0 && !positionByOffset) || (flags & 0x1800) == 0x1800 ||
                componentSize > glyph.Length - offset)
                throw Invalid();
            var parentPoint = positionByOffset ? -1 : words ? U16(glyph, offset + 4) : glyph[offset + 4];
            var childPoint = positionByOffset ? -1 : words ? U16(glyph, offset + 6) : glyph[offset + 5];
            references.Add(new Component(child, parentPoint, childPoint));
            hasInstructions |= (flags & 0x100) != 0;
            offset += componentSize;
        } while ((flags & 0x20) != 0);
        if (hasInstructions && (offset + 2 + U16(glyph, offset) > glyph.Length))
            throw Invalid();
        return references;
    }

    private static int CheckSimpleGlyph(ReadOnlySpan<byte> glyph, int contours)
    {
        if (contours == 0 && glyph.Length == 10)
            return 0;
        var end = -1;
        var offset = 10;
        for (var i = 0; i < contours; i++)
        {
            var point = U16(glyph, offset);
            if (point <= end)
                throw Invalid();
            end = point;
            offset += 2;
        }
        offset += 2 + U16(glyph, offset);
        var remaining = end + 1;
        var coordinateBytes = 0;
        while (remaining > 0)
        {
            if (offset >= glyph.Length)
                throw Invalid();
            var flags = glyph[offset++];
            var repetitions = 1;
            if ((flags & 8) != 0)
            {
                if (offset >= glyph.Length)
                    throw Invalid();
                repetitions += glyph[offset++];
            }
            if (repetitions > remaining)
                throw Invalid();
            var x = (flags & 2) != 0 ? 1 : (flags & 0x10) == 0 ? 2 : 0;
            var y = (flags & 4) != 0 ? 1 : (flags & 0x20) == 0 ? 2 : 0;
            coordinateBytes += repetitions * (x + y);
            remaining -= repetitions;
        }
        if (coordinateBytes > glyph.Length - offset)
            throw Invalid();
        return end + 1;
    }

    private static void CheckComponentGraph(List<Component>?[] components, OutlineExtent[] outlines, ReadOnlySpan<byte> maxp)
    {
        var maxPoints = U16(maxp, 10);
        var maxContours = U16(maxp, 12);
        var maxDepth = Math.Min(64, (int)U16(maxp, 30));
        var visited = new byte[components.Length];
        var stack = new Stack<(int Glyph, int NextChild)>();
        for (var glyph = 0; glyph < components.Length; glyph++)
        {
            if (visited[glyph] != 0 || components[glyph] is null)
                continue;
            stack.Push((glyph, 0));
            while (stack.TryPop(out var edge))
            {
                var children = components[edge.Glyph];
                if (children is null)
                {
                    visited[edge.Glyph] = 2;
                    continue;
                }
                if (edge.NextChild == children.Count)
                {
                    var points = 0;
                    var contours = 0;
                    var depth = 0;
                    var expanded = 0;
                    foreach (var component in children)
                    {
                        var childOutline = outlines[component.Glyph];
                        // Point alignment may include four phantom points on either side.
                        if (component.ParentPoint >= points + 4 || component.ChildPoint >= childOutline.Points + 4)
                            throw Invalid();
                        points += childOutline.Points;
                        contours += childOutline.Contours;
                        depth = Math.Max(depth, childOutline.Depth + 1);
                        expanded += childOutline.Components + 1;
                        if (points > maxPoints || contours > maxContours || depth > maxDepth || expanded > ushort.MaxValue)
                            throw Invalid();
                    }
                    outlines[edge.Glyph] = new OutlineExtent(points, contours, depth, expanded);
                    visited[edge.Glyph] = 2;
                    continue;
                }
                visited[edge.Glyph] = 1;
                var child = children[edge.NextChild].Glyph;
                if (visited[child] == 1)
                    throw Invalid();
                stack.Push((edge.Glyph, edge.NextChild + 1));
                if (visited[child] == 0)
                    stack.Push((child, 0));
            }
        }
    }

    private static (ReadOnlyMemory<byte> Map, int Format) SelectCmap(ReadOnlyMemory<byte> cmap, int glyphCount)
    {
        var count = U16(cmap.Span, 2);
        var best = 0;
        ReadOnlyMemory<byte> result = default;
        for (var i = 0; i < count; i++)
        {
            var address = 4 + i * 8;
            var platform = U16(cmap.Span, address);
            var encoding = U16(cmap.Span, address + 2);
            if (platform != 0 && (platform != 3 || encoding is not (1 or 10)))
                continue;
            var offset = checked((int)U32(cmap.Span, address + 4));
            var candidate = cmap[offset..];
            var format = U16(candidate.Span, 0);
            if (format == 12 && best < 12)
            {
                var length = checked((int)U32(candidate.Span, 4));
                var map = candidate[..length];
                var groups = U32(map.Span, 12);
                if (groups > (map.Length - 16) / 12)
                    throw Invalid();
                uint previous = 0;
                for (var j = 0; j < groups; j++)
                {
                    var group = 16 + 12 * j;
                    var start = U32(map.Span, group);
                    var end = U32(map.Span, group + 4);
                    var glyph = U32(map.Span, group + 8);
                    if ((j != 0 && start <= previous) || end < start || end > 0x10FFFF ||
                        glyph >= glyphCount || end - start >= glyphCount - glyph)
                        throw Invalid();
                    previous = end;
                }
                best = 12;
                result = map;
            }
            else if (format == 4 && best < 4)
            {
                var map = candidate[..U16(candidate.Span, 2)];
                var segments = U16(map.Span, 6) / 2;
                if (segments == 0 || U16(map.Span, 6) % 2 != 0 || map.Length < 16 + segments * 8)
                    throw Invalid();
                var previous = -1;
                for (var j = 0; j < segments; j++)
                {
                    var start = U16(map.Span, 16 + segments * 2 + j * 2);
                    var end = U16(map.Span, 14 + j * 2);
                    var rangeAddress = 16 + segments * 6 + j * 2;
                    var range = U16(map.Span, rangeAddress);
                    if (end < start || start <= previous ||
                        (range != 0 && (range % 2 != 0 || rangeAddress + range < 16 + segments * 8 ||
                            rangeAddress + range + (end - start) * 2 > map.Length - 2)))
                        throw Invalid();
                    for (var c = (int)start; c <= end; c++)
                    {
                        if (SegmentGlyph(map.Span, segments, j, start, c) >= glyphCount)
                            throw Invalid();
                    }
                    previous = end;
                }
                if (previous != 0xffff)
                    throw Invalid();
                best = 4;
                result = map;
            }
        }
        if (best == 0)
            throw Invalid("FNT002", "The font has no supported Unicode character map.");
        return (result, best);
    }

    private static ushort SegmentGlyph(ReadOnlySpan<byte> map, int segments, int index, int start, int scalar)
    {
        var delta = I16(map, 16 + segments * 4 + index * 2);
        var rangeAddress = 16 + segments * 6 + index * 2;
        var offset = U16(map, rangeAddress);
        if (offset == 0)
            return unchecked((ushort)(scalar + delta));
        var glyph = U16(map, rangeAddress + offset + (scalar - start) * 2);
        return glyph == 0 ? glyph : unchecked((ushort)(glyph + delta));
    }

    private static Dictionary<uint, short> ReadKerning(ReadOnlyMemory<byte> data, int glyphCount)
    {
        var pairs = new Dictionary<uint, short>();
        if (data.IsEmpty || U16(data.Span, 0) != 0)
            return pairs;
        var input = data.Span;
        var count = U16(input, 2);
        if (count > 128)
            throw Invalid();
        var offset = 4;
        for (var i = 0; i < count; i++)
        {
            var length = U16(input, offset + 2);
            var table = input.Slice(offset, length);
            var coverage = U16(table, 4);
            if (length < 6)
                throw Invalid();
            offset += length;
            if ((coverage & ~8) != 1)
                continue;
            if (table.Length < 14)
                throw Invalid();
            var entries = U16(table, 6);
            if (entries > (table.Length - 14) / 6)
                throw Invalid();
            for (var j = 0; j < entries; j++)
            {
                var position = 14 + j * 6;
                var key = U32(table, position);
                var value = I16(table, position + 4);
                if (key >> 16 >= glyphCount || (key & 0xffff) >= glyphCount)
                    throw Invalid();
                pairs[key] = (coverage & 8) == 0
                    ? checked((short)(pairs.GetValueOrDefault(key) + value)) : value;
            }
        }
        return pairs;
    }

    private static string ReadName(ReadOnlySpan<byte> names)
    {
        var count = U16(names, 2);
        var start = U16(names, 4);
        var encoding = new UnicodeEncoding(true, false, true);
        if (start < 6 + 12 * count || start > names.Length)
            throw Invalid();
        for (var i = 0; i < count; i++)
        {
            var record = 6 + i * 12;
            if (U16(names, record + 6) != 6)
                continue;
            var platform = U16(names, record);
            if (platform is not (0 or 3))
                continue;
            var length = U16(names, record + 8);
            var offset = U16(names, record + 10);
            if (start + offset > names.Length || length > names.Length - start - offset)
                throw Invalid();
            if (length is < 2 or > 126 || length % 2 != 0)
                continue;
            var value = encoding.GetString(names.Slice(start + offset, length));
            if (value.Length is > 0 and <= 63 &&
                value.All(c => c is >= '!' and <= '~' && !"[](){}<>/%".Contains(c, StringComparison.Ordinal)))
                return value;
        }
        throw Invalid("FNT002", "The font has no supported PostScript name.");
    }

    private static ushort U16(ReadOnlySpan<byte> source, int index) => BinaryPrimitives.ReadUInt16BigEndian(source[index..]);
    private static short I16(ReadOnlySpan<byte> source, int index) => BinaryPrimitives.ReadInt16BigEndian(source[index..]);
    private static uint U32(ReadOnlySpan<byte> source, int index) => BinaryPrimitives.ReadUInt32BigEndian(source[index..]);

    private static PdfValidationException Invalid(string code = "FNT001", string message = "The TrueType font is malformed.")
        => PdfValidationException.Error(code, PdfDiagnosticStage.Typography, message);
}
