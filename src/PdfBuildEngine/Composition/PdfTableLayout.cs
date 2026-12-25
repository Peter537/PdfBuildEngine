using System.Collections.Immutable;
using System.Globalization;

namespace PdfBuildEngine;

internal sealed partial class PdfFixedLayout
{
    private sealed record MeasuredRow(ImmutableArray<ImmutableArray<ShapedLine>> Cells, double Height, double Shift,
        double InkTop, double InkBottom);
    private sealed record AtomicTable(ImmutableArray<double> Widths, ImmutableArray<MeasuredRow> Rows);
    private readonly record struct TableGrid(string Path, double X, double Right, LayoutCoordinate Origin, long Start, long Width);
    private readonly record struct TableEdges(long? Left = null, long? Right = null, double? Bottom = null,
        LayoutCoordinate? XOrigin = null, LayoutCoordinate? YOrigin = null, LayoutCoordinate? BottomOrigin = null,
        TableGrid? Grid = null);
    private readonly record struct LayoutCoordinate(double High, double Low = 0)
    {
        internal double Value => High + Low;

        public static LayoutCoordinate operator +(LayoutCoordinate coordinate, double offset)
        {
            // Recover the low part of each translation before rounding the final page coordinate.
            var high = coordinate.High + offset;
            var added = high - coordinate.High;
            var low = (coordinate.High - (high - added)) + (offset - added);
            return new(high, coordinate.Low + low);
        }

        public static LayoutCoordinate operator +(LayoutCoordinate coordinate, LayoutSum offset) =>
            coordinate + offset.Value + offset.Correction;

        public static LayoutCoordinate operator -(LayoutCoordinate coordinate, LayoutCoordinate offset) =>
            coordinate + -offset.High + -offset.Low;
    }
    private readonly record struct TablePaintSpan(long Left, long Right, double Lower, double Upper,
        long BorrowedLeftEnd, long BorrowedRightStart, string Path);
    private readonly Dictionary<(PdfTable Table, double Width), AtomicTable> _atomicTables = [];
    private readonly Dictionary<PdfTable, (MeasuredRow Header, MeasuredRow? Body)> _flowTableStarts = new(ReferenceEqualityComparer.Instance);
    private readonly List<TablePaintSpan> _tablePaintSpans = [];
    private bool _hasTableEdgeShift;
    private string? _tablePaintCollision;
    private long _tableClearanceChecks;
    private int _projectedTableGlyphs;
    private int _projectedTableLines;

    private ImmutableArray<double> ColumnWidths(PdfTable table, double width, string path)
    {
        if (table.Headers.IsDefaultOrEmpty || table.Rows.IsDefault ||
            table.Headers.Length > options.Limits.MaxOperations || table.Rows.Length >= options.Limits.MaxOperations ||
            (!table.Columns.IsDefault && table.Columns.Length != table.Headers.Length))
            throw Error("DEF001", "A table requires matching columns, headers and rows within the configured limits.", path);
        if ((table.Rows.Length + 1L) * table.Headers.Length > options.Limits.MaxOperations)
            throw DrawingLimit(path);
        if (table.Columns.IsDefault)
            return [.. Enumerable.Repeat(width / table.Headers.Length, table.Headers.Length)];
        if (table.Columns.Any(column => column.Alignment is { } alignment && !Enum.IsDefined(alignment)))
            throw Error("STY002", "A table column alignment is outside the supported range.", path);
        return Allocate(table.Columns, width, path);
    }

    private Dictionary<(int Row, int Column), string>? TableLanguages(PdfTable table, string path)
    {
        if (table.CellLanguages.IsDefaultOrEmpty)
            return null;
        if (table.CellLanguages.Length > (table.Rows.Length + 1L) * table.Headers.Length)
            throw Error("DEF001", "A table has too many cell language overrides.", path);

        var languages = new Dictionary<(int Row, int Column), string>(table.CellLanguages.Length);
        var validated = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cell in table.CellLanguages)
        {
            token.ThrowIfCancellationRequested();
            if ((uint)cell.Row > (uint)table.Rows.Length || (uint)cell.Column >= (uint)table.Headers.Length)
                throw Error("DEF001", "A table cell language override addresses a missing cell.", path);
            if (cell.Language is not { Length: > 0 and <= LanguageTag.MaxLength } language ||
                (validated.Add(language) && !LanguageTag.IsWellFormed(language)))
                throw Error("DEF009", "A table cell language tag is invalid.", path);
            if (!languages.TryAdd((cell.Row, cell.Column), language))
                throw Error("DEF001", "A table cell can have only one language override.", path);
        }
        return languages;
    }

    private static ImmutableArray<double> Allocate(ImmutableArray<PdfColumn> allocations, double width, string path)
    {
        var fixedWidth = new LayoutSum();
        var weight = new LayoutSum();
        foreach (var allocation in allocations)
        {
            if (!(allocation.Value > 0) || !double.IsFinite(allocation.Value))
                throw Overflow(path);
            if (allocation.IsProportional)
                weight.Add(allocation.Value);
            else
                fixedWidth.Add(allocation.Value);
        }
        var weightScale = 1.0;
        if (!double.IsFinite(weight.Value))
        {
            weightScale = allocations.Where(column => column.IsProportional).Max(column => column.Value);
            weight = default;
            foreach (var column in allocations)
                if (column.IsProportional)
                    weight.Add(column.Value / weightScale);
        }
        var remaining = Math.Max(0, width - fixedWidth.Value);
        if (!Fits(fixedWidth.Value, width) || (weight.Value > 0 && remaining <= 0))
            throw Overflow(path);
        var widths = ImmutableArray.CreateBuilder<double>(allocations.Length);
        var consumed = new LayoutSum();
        foreach (var column in allocations)
        {
            var share = column.IsProportional ? column.Value / weightScale / weight.Value * remaining : column.Value;
            var allocated = Math.Min(share, width - consumed.Value);
            if (allocated <= 0.0000005)
                throw Overflow(path);
            widths.Add(allocated);
            consumed.Add(allocated);
        }
        return widths.MoveToImmutable();
    }

    private MeasuredRow MeasureRow(ImmutableArray<string> content, ImmutableArray<double> widths, PdfStyle style,
        double maximumHeight, string path)
    {
        if (content.IsDefault || content.Length != widths.Length)
            throw Error("DEF001", "A table row must have one value per column.", path);
        var padding = style.Padding!.Value;
        var size = style.FontSize!.Value;
        var leading = Leading(style);
        var maximumLines = TableLines(style, maximumHeight, path);
        var cells = ImmutableArray.CreateBuilder<ImmutableArray<ShapedLine>>(widths.Length);
        var height = 18.0;
        var inkTop = double.PositiveInfinity;
        var inkBottom = double.NegativeInfinity;
        for (var col = 0; col < widths.Length; col++)
        {
            token.ThrowIfCancellationRequested();
            if (content[col] is null)
                throw Error("DEF001", "A table cell value is missing.", path);
            var usableWidth = widths[col] - padding.Left - padding.Right;
            if (!(usableWidth > 0) || widths[col] <= 0.0000005)
                throw Overflow(path);
            var measured = Shape(content[col], size, path, style, maximumLines);
            if (measured.Any(line => !Fits(line.Width, usableWidth)))
                throw Overflow(path);
            height = Math.Max(height, padding.Top + padding.Bottom + measured.Length * leading);
            for (var line = 0; line < measured.Length; line++)
            {
                var baseline = padding.Top + size + line * leading;
                var ink = GlyphInk(measured[line].Glyphs, size);
                inkTop = Math.Min(inkTop, baseline + ink.Top);
                inkBottom = Math.Max(inkBottom, baseline + ink.Bottom);
            }
            cells.Add(measured);
        }
        var shift = Math.Max(0, padding.Top - inkTop);
        return new MeasuredRow(cells.MoveToImmutable(), Math.Max(height, inkBottom) + shift,
            shift, inkTop + shift, inkBottom + shift);
    }

    private static int TableLines(PdfStyle style, double maximumHeight, string path)
    {
        var padding = style.Padding!.Value;
        var capacity = Math.Floor((maximumHeight - (padding.Top + padding.Bottom) + LayoutTolerance) / Leading(style));
        if (!Fits(18, maximumHeight) || capacity < 1)
            throw Overflow(path);
        return (int)Math.Min(capacity, TextShaper.DefaultMaxLines);
    }

    private AtomicTable MeasureAtomicTable(PdfTable table, double width, PdfStyle style, string path)
    {
        if (_atomicTables.TryGetValue((table, width), out var cached))
            return cached;
        var widths = ColumnWidths(table, width, path);
        const double maximumHeight = 14400;
        if ((table.Rows.Length + 1L) * 18 > maximumHeight)
            throw Overflow(path);
        var rows = ImmutableArray.CreateBuilder<MeasuredRow>(table.Rows.Length + 1);
        var height = new LayoutSum();
        for (var index = 0; index <= table.Rows.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var remaining = maximumHeight - height.Value;
            var content = index == 0 ? table.Headers : table.Rows[index - 1];
            CountTableRowLines(content, widths, style, remaining, path);
            var row = MeasureRow(content, widths, style, remaining, path);
            if (!Fits(row.Height, remaining))
                throw Overflow(path);
            height.Add(row.Height);
            rows.Add(row);
        }
        var measured = new AtomicTable(widths, rows.MoveToImmutable());
        _atomicTables.Add((table, width), measured);
        return measured;
    }

    private int CountTableRowLines(ImmutableArray<string> content, ImmutableArray<double> widths, PdfStyle style,
        double maximumHeight, string path)
    {
        if (content.IsDefault || content.Length != widths.Length)
            throw Error("DEF001", "A table row must have one value per column.", path);
        var capacity = TableLines(style, maximumHeight, path);
        var maximumLines = 1;
        foreach (var text in content)
        {
            token.ThrowIfCancellationRequested();
            if (text is null)
                throw Error("DEF001", "A table cell value is missing.", path);
            maximumLines = Math.Max(maximumLines, CountLines(text, path, capacity));
        }
        return maximumLines;
    }

    private double ProjectedTableHeight(PdfTable table, double width, PdfStyle style, string path)
    {
        var widths = ColumnWidths(table, width, path);
        const double maximumHeight = 14400;
        if ((table.Rows.Length + 1L) * 18 > maximumHeight)
            throw Overflow(path);
        var height = new LayoutSum();
        for (var index = 0; index <= table.Rows.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var content = index == 0 ? table.Headers : table.Rows[index - 1];
            height.Add(ProjectedRowHeight(content, widths, style, maximumHeight - height.Value, path));
        }
        return height.Value;
    }

    private double ProjectedRowHeight(ImmutableArray<string> content, ImmutableArray<double> widths, PdfStyle style,
        double maximumHeight, string path)
    {
        var maximumLines = CountTableRowLines(content, widths, style, maximumHeight, path);
        var padding = style.Padding!.Value;
        var leading = Leading(style);
        var height = Math.Max(18, padding.Top + padding.Bottom + maximumLines * leading);
        var lastBaseline = padding.Top + style.FontSize!.Value + (maximumLines - 1) * leading;
        var size = PdfNumber.EmittedValue(style.FontSize.Value);
        var faces = fonts[style.Font!];
        if (Fits(faces.Max(font => font.OutlineYMax * size / font.UnitsPerEm), style.FontSize.Value) &&
            Fits(lastBaseline + faces.Max(font => -font.OutlineYMin * size / font.UnitsPerEm), height))
            return height;

        // A chart projects its data table before checking the graph. Bound that speculative work separately.
        var (savedGlyphs, savedLines) = (_glyphs, _lines);
        var startingGlyphs = Math.Max(savedGlyphs, _projectedTableGlyphs);
        var startingLines = Math.Max(savedLines, _projectedTableLines);
        (_glyphs, _lines) = (startingGlyphs, startingLines);
        try
        {
            return MeasureRow(content, widths, style, maximumHeight, path).Height;
        }
        finally
        {
            _projectedTableGlyphs += _glyphs - startingGlyphs;
            _projectedTableLines += _lines - startingLines;
            (_glyphs, _lines) = (savedGlyphs, savedLines);
        }
    }

    private (MeasuredRow Header, MeasuredRow? Body) FlowTableStart(PdfTable table, ImmutableArray<double> widths,
        PdfStyle style, double maximumHeight, string path)
    {
        if (_flowTableStarts.TryGetValue(table, out var cached))
            return cached;

        var header = MeasureRow(table.Headers, widths, style, maximumHeight, path);
        var body = table.Rows.IsEmpty ? null : MeasureRow(table.Rows[0], widths, style, maximumHeight - header.Height, path);
        _flowTableStarts.Add(table, (header, body));
        return (header, body);
    }

    private double RowTopShift(MeasuredRow row, double y, PdfStyle style, double top)
    {
        if (y + row.InkTop >= top + PdfOperand)
            return 0;
        var shift = 0.0;
        foreach (var (baseline, inkTop, _) in RowVerticalInk(row, y, style))
            shift = Math.Max(shift, ShiftToClearInkTop(baseline, inkTop, top));
        return shift;
    }

    private MeasuredRow PositionTableRow(MeasuredRow row, double y, PdfStyle style, double precedingRowBottom)
    {
        var shift = RowTopShift(row, y, style, precedingRowBottom);
        return shift > 0 ? row with { Height = row.Height + shift, Shift = row.Shift + shift,
            InkTop = row.InkTop + shift, InkBottom = row.InkBottom + shift } : row;
    }

    private double TableRowEdge(double y, LayoutCoordinate? yOrigin = null)
    {
        var pageTop = PdfNumber.EmittedValue(_pageHeight);
        if (y <= 0)
            return pageTop;
        var edge = TablePaintUnits(new LayoutCoordinate(_pageHeight) - (yOrigin ?? new LayoutCoordinate(y))) * PdfOperand;
        return Math.Clamp(edge, 0, pageTop);
    }

    private double EmittedRowBottom(double bottom) => PdfNumber.EmittedValue(_pageHeight) - TableRowEdge(bottom);

    private IEnumerable<MeasuredRow> PositionTableRows(IEnumerable<MeasuredRow> rows, double pageY, PdfStyle style)
    {
        var offset = new LayoutSum();
        var precedingBottom = double.NegativeInfinity;
        foreach (var measured in rows)
        {
            var y = pageY + offset.Value;
            var row = PositionTableRow(measured, y, style, precedingBottom);
            yield return row;
            offset.Add(row.Height);
            precedingBottom = EmittedRowBottom(pageY + offset.Value);
        }
    }

    private double AtomicTableHeight(PdfTable table, double width, PdfStyle style, double pageY, string path)
    {
        var measured = MeasureAtomicTable(table, width, style, path);
        var height = new LayoutSum();
        foreach (var row in PositionTableRows(measured.Rows, pageY, style))
            height.Add(row.Height);
        return height.Value;
    }

    private bool RowFitsBody(MeasuredRow row, double y, PdfStyle style, double top, double bottom)
    {
        if (y + row.InkTop >= top + PdfOperand && y + row.InkBottom <= bottom - PdfOperand)
            return true;
        foreach (var (baseline, inkTop, inkBottom) in RowVerticalInk(row, y, style))
            if (!InkFitsBetween(baseline, inkTop, inkBottom, top, bottom))
                return false;
        return true;
    }

    private IEnumerable<(double Baseline, double Top, double Bottom)> RowVerticalInk(MeasuredRow row, double y, PdfStyle style)
    {
        var size = style.FontSize!.Value;
        var leading = Leading(style);
        var padding = style.Padding!.Value.Top;
        foreach (var cell in row.Cells)
        {
            token.ThrowIfCancellationRequested();
            for (var index = 0; index < cell.Length; index++)
            {
                var ink = GlyphInk(cell[index].Glyphs, size);
                var baseline = y + padding + row.Shift + size + index * leading;
                yield return (baseline, ink.Top, ink.Bottom);
            }
        }
    }

    private FlowFragment TableFragment(PdfTable table, IEnumerable<MeasuredRow> rows, ImmutableArray<double> widths,
        PdfStyle style, double pageX, double pageY, string path, double boxWidth = 0, TableEdges edges = default)
    {
        var y = new LayoutSum();
        var bounds = FlowInk.Empty;
        var parts = ImmutableArray.CreateBuilder<FlowInkPart>();
        var size = style.FontSize!.Value;
        var padding = style.Padding!.Value;
        var leading = Leading(style);
        var surfaceTop = 0d;
        foreach (var row in PositionTableRows(rows, pageY, style))
        {
            var x = new LayoutSum();
            for (var index = 0; index < row.Cells.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var width = widths[index];
                var alignment = (table.Columns.IsDefault ? null : table.Columns[index].Alignment) ?? style.Alignment!.Value;
                var cell = row.Cells[index];
                for (var line = 0; line < cell.Length; line++)
                {
                    var shaped = cell[line];
                    var ink = GlyphInk(shaped.Glyphs, size);
                    if (double.IsPositiveInfinity(ink.Top))
                        continue;
                    var baseline = y.Value + padding.Top + row.Shift + size + line * leading;
                    var preferred = x.Value + padding.Left + Alignment(alignment, width - padding.Left - padding.Right, shaped.Width);
                    var origin = TextX(ink.Left, ink.Right, pageX + preferred, size, path, flowing: true, glyphs: shaped.Glyphs) - pageX;
                    var part = new FlowInk(baseline + ink.Top, baseline + ink.Bottom, origin + ink.Left, origin + ink.Right);
                    bounds = bounds.Union(part);
                    parts.Add(new(part, origin, baseline, size, shaped.Glyphs));
                }
                x.Add(width);
            }
            surfaceTop = y.Value;
            y.Add(row.Height);
        }
        var (left, _, cells, _, _, _, _, _, _) = EmittedTableColumns(widths, pageX, path, boxWidth, edges);
        var end = pageY + y.Value;
        var bottom = TableBottom(edges, end);
        var yOrigin = edges.YOrigin ?? new LayoutCoordinate(pageY);
        var topEdge = TableRowEdge(pageY + surfaceTop, yOrigin + surfaceTop);
        var bottomEdge = TableRowEdge(bottom, TableBottomOrigin(edges, end, yOrigin, y));
        var surfaces = TableSurfaces(cells, left * PdfOperand, topEdge, bottomEdge, style.BorderWidth!.Value);
        return new(y.Value, bounds, bottom == end ? y.Value : bottom - pageY,
            [.. surfaces.Select(surface => surface.Bounds.Translate(-pageX, -pageY))], parts.ToImmutable());
    }

    // A shared endpoint removes rounding differences at contact, without filling unused space.
    private static double TableBottom(TableEdges edges, double end) =>
        edges.Bottom is { } bottom && Math.Abs(bottom - end) <= LayoutTolerance ? bottom : end;

    private static LayoutCoordinate TableBottomOrigin(TableEdges edges, double end, LayoutCoordinate yOrigin, LayoutSum offset) =>
        edges.Bottom is { } bottom && Math.Abs(bottom - end) <= LayoutTolerance && edges.BottomOrigin is { } bottomOrigin
            ? bottomOrigin : yOrigin + offset;

    private (long Left, long Right, ImmutableArray<double> Cells, double LayoutRight, long AuthoredLeft,
        long AuthoredRight, bool ExactWidth, bool LeftTracksGrid, bool RightTracksGrid) EmittedTableColumns(
        ImmutableArray<double> widths, double x, string path, double boxWidth, TableEdges edges)
    {
        var sum = new LayoutSum();
        foreach (var width in widths)
            sum.Add(width);
        var pageWidth = MicroPoints(_pageWidth);
        var leftLimit = edges.Left ?? 0;
        var limit = edges.Right ?? pageWidth;
        var xOrigin = edges.XOrigin ?? new LayoutCoordinate(x);
        var authoredLeft = TablePaintUnits(xOrigin);
        var slotLeft = edges.Left ?? Math.Clamp(authoredLeft, 0, pageWidth);
        var layoutRight = x + sum.Value;
        var rightOrigin = xOrigin + sum;
        var authoredRight = TablePaintUnits(rightOrigin);
        var usesSlotWidth = edges.Right.HasValue && Fits(boxWidth, sum.Value);
        var standalone = edges.Left is null && edges.Right is null;
        var independentSlot = edges.Grid is null && edges.Left.HasValue &&
            NearPaintMidpoint(xOrigin.Value, out _) && NearPaintMidpoint(rightOrigin.Value, out _);
        if ((standalone || independentSlot) && HasMinimumPaintWidth(xOrigin, sum, widths.Length))
        {
            // These cells have exactly one operand each. A shared edge can move the group without resizing a cell.
            var origin = TablePaintUnits(xOrigin, integralSlot: true);
            if (origin >= 0 && origin <= pageWidth - widths.Length)
            {
                // In a mixed row, keep the reserved slot until a painted neighbor calls for an adjustment.
                var preferred = independentSlot ? FitTableSlot(slotLeft, limit, widths.Length, leftLimit, limit,
                    sum.Value, path).Left : origin;
                var end = SharedTableBoundary(path, TableSide.Right, layoutRight, preferred + widths.Length);
                var start = SharedTableBoundary(path, TableSide.Left, x, end - widths.Length);
                if (start < 0 || start > pageWidth - widths.Length)
                    throw Overflow(path);
                return (start, start + widths.Length, [.. Enumerable.Repeat(PdfOperand, widths.Length)],
                    layoutRight, independentSlot ? authoredLeft : origin,
                    independentSlot ? authoredRight : TablePaintUnits(rightOrigin, integralSlot: true),
                    true, false, false);
            }
        }
        var paintRight = edges.Grid is null ? authoredRight : GridPaintUnits(rightOrigin, edges.Grid);
        var slotRight = usesSlotWidth || Fits(_authoredPageWidth, layoutRight) ? limit
            : Math.Clamp(paintRight, slotLeft, limit);
        var (left, right) = FitTableSlot(slotLeft, slotRight, widths.Length, leftLimit, limit, sum.Value, path);
        var emitted = ImmutableArray.CreateBuilder<double>(widths.Length);
        var current = left;
        sum = new LayoutSum();
        for (var index = 0; index < widths.Length - 1; index++)
        {
            token.ThrowIfCancellationRequested();
            sum.Add(widths[index]);
            var next = Math.Clamp(GridPaintUnits(xOrigin + sum, edges.Grid), current + 1, right - (widths.Length - index - 1));
            emitted.Add((next - current) * PdfOperand);
            current = next;
        }
        emitted.Add((right - current) * PdfOperand);
        var sharedLeft = SharedTableBoundary(path, TableSide.Left, x, left);
        var sharedRight = SharedTableBoundary(path, TableSide.Right, layoutRight, right);
        emitted[0] += (left - sharedLeft) * PdfOperand;
        emitted[^1] += (sharedRight - right) * PdfOperand;
        if (emitted[0] < PdfOperand / 2 || emitted[^1] < PdfOperand / 2)
            throw Overflow(path);
        return (sharedLeft, sharedRight, emitted.MoveToImmutable(), layoutRight, authoredLeft, authoredRight, false,
            edges.Grid.HasValue && IsGridMidpoint(xOrigin), edges.Grid.HasValue && IsGridMidpoint(rightOrigin));
    }

    private static long MicroPoints(double points) => (long)Math.Round(PdfNumber.EmittedValue(points) / PdfOperand);

    private static long GridPaintUnits(LayoutCoordinate coordinate, TableGrid? grid) =>
        grid is { } span && IsGridMidpoint(coordinate)
            ? span.Start + TablePaintUnits(coordinate - span.Origin, integralSlot: true)
            : TablePaintUnits(coordinate);

    private static bool IsGridMidpoint(LayoutCoordinate coordinate) => NearPaintMidpoint(coordinate.Value, out _);

    private static bool HasMinimumPaintWidth(LayoutCoordinate start, LayoutSum widths, long minimum)
    {
        var nominal = minimum * PdfOperand;
        var end = (start + widths).Value;
        return widths.Value == nominal || end == (start + nominal).Value ||
            end == (start + nominal + Math.FusedMultiplyAdd(minimum, PdfOperand, -nominal)).Value ||
            NearPaintMidpoint(start.Value, out var first) && NearPaintMidpoint(end, out var last) && last - first == minimum;
    }

    private static long TablePaintUnits(LayoutCoordinate coordinate, bool integralSlot = false)
    {
        var value = coordinate.Value;
        if (value == Math.Truncate(value))
            return (long)value * 1_000_000;
        // Keep the side of the midpoint distinguishable at the full supported page width.
        Span<char> text = stackalloc char[32];
        value.TryFormat(text, out var length, "R", CultureInfo.InvariantCulture);
        var units = decimal.Parse(text[..length], NumberStyles.Float, CultureInfo.InvariantCulture) * 1_000_000;
        if (integralSlot)
            return (long)decimal.Floor(units + 0.5m);
        var midpoint = decimal.Floor(units) + 0.5m;
        return (long)decimal.Round(decimal.Abs(units - midpoint) <= 0.00001m ? midpoint : units);
    }

    private void RecordTablePaint(long left, long right, long authoredLeft, long authoredRight, double upper, double lower,
        string path)
    {
        if (lower >= upper)
            return;
        var leftEnd = Math.Min(right, authoredLeft);
        var rightStart = Math.Max(left, authoredRight);
        _hasTableEdgeShift |= leftEnd > left || rightStart < right;
        _tablePaintSpans.Add(new(left, right, lower, upper, leftEnd, rightStart, path));
    }

    private void CheckTablePaintClearance()
    {
        if (_hasTableEdgeShift && _tablePaintCollision is null)
            _tablePaintCollision = FindTablePaintCollision();
        _tablePaintSpans.Clear();
        _hasTableEdgeShift = false;
    }

    internal void EnsureTablePaintClearance()
    {
        if (_tablePaintCollision is { } path)
            throw Overflow(path);
    }

    private string? FindTablePaintCollision()
    {
        // Sweep the axis with fewer intersecting ranges and expire spans before comparing candidates.
        var (horizontal, horizontalPairs) = Project(span => span.Left, span => span.Right);
        var (vertical, verticalPairs) = Project(span => span.Lower, span => span.Upper);
        var sweepX = horizontalPairs < verticalPairs;
        var active = new HashSet<int>();
        var borrowers = new HashSet<int>();
        var ends = new PriorityQueue<int, double>();
        foreach (var index in sweepX ? horizontal : vertical)
        {
            token.ThrowIfCancellationRequested();
            var span = _tablePaintSpans[index];
            var start = sweepX ? span.Left : span.Lower;
            while (ends.TryPeek(out var expired, out var end) && end <= start)
            {
                token.ThrowIfCancellationRequested();
                ends.Dequeue();
                active.Remove(expired);
                borrowers.Remove(expired);
            }
            var borrows = span.BorrowedLeftEnd > span.Left || span.BorrowedRightStart < span.Right;
            foreach (var other in borrows ? active : borrowers)
            {
                token.ThrowIfCancellationRequested();
                var neighbor = _tablePaintSpans[other];
                if (++_tableClearanceChecks > options.Limits.MaxOperations)
                    throw DrawingLimit(borrows ? span.Path : neighbor.Path);
                if (neighbor.Upper <= span.Lower || neighbor.Lower >= span.Upper)
                    continue;
                if (CoversBorrowedPaint(span, neighbor))
                    return span.Path;
                if (CoversBorrowedPaint(neighbor, span))
                    return neighbor.Path;
            }
            active.Add(index);
            if (borrows)
                borrowers.Add(index);
            ends.Enqueue(index, sweepX ? span.Right : span.Upper);
        }
        return null;

        (int[] Order, long Pairs) Project(Func<TablePaintSpan, double> start, Func<TablePaintSpan, double> end)
        {
            var order = Enumerable.Range(0, _tablePaintSpans.Count)
                .OrderBy(index => start(_tablePaintSpans[index])).ToArray();
            var endings = _tablePaintSpans.Select(end).Order().ToArray();
            var expired = 0;
            long pairs = 0;
            for (var index = 0; index < order.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var next = start(_tablePaintSpans[order[index]]);
                while (expired < index && endings[expired] <= next)
                    expired++;
                pairs += index - expired;
            }
            return (order, pairs);
        }

        static bool CoversBorrowedPaint(TablePaintSpan owner, TablePaintSpan other) =>
            owner.BorrowedLeftEnd > owner.Left && other.Right > owner.Left && other.Left < owner.BorrowedLeftEnd ||
            owner.BorrowedRightStart < owner.Right && other.Right > owner.BorrowedRightStart && other.Left < owner.Right;
    }

    private IEnumerable<(FlowSurface Bounds, bool IsBorder)> TableSurfaces(ImmutableArray<double> widths,
        double x, double topEdge, double bottomEdge, double thickness)
    {
        var y = _pageHeight - topEdge;
        var height = topEdge - bottomEdge;
        thickness = Math.Min(height, PdfNumber.EmittedValue(thickness));
        var offset = new LayoutSum();
        foreach (var width in widths)
        {
            var left = x + offset.Value;
            yield return (new(left, y, width, height), false);
            if (thickness > 0)
            {
                var verticalBorder = Math.Min(width, thickness);
                yield return (new(left, y, width, thickness), true);
                yield return (new(left, y + height - thickness, width, thickness), true);
                yield return (new(left, y, verticalBorder, height), true);
                yield return (new(left + width - verticalBorder, y, verticalBorder, height), true);
            }
            offset.Add(width);
        }
    }

    private PdfSemanticNode? DrawRow(MeasuredRow row, ImmutableArray<double> widths, ImmutableArray<PdfColumn> columns,
        PdfStyle style, PdfBox box, double bottom, int rowIndex, bool repeat, Dictionary<(int Row, int Column), string>? languages,
        string path, ImmutableArray<PdfPaint>.Builder paint, TableInkProtection? protection = null,
        bool flowing = false, TableEdges edges = default, LayoutCoordinate? topOrigin = null, LayoutCoordinate? bottomOrigin = null)
    {
        var cells = ImmutableArray.CreateBuilder<PdfSemanticNode>();
        var color = style.TextColor!.Value;
        var fill = (rowIndex == 0 ? style.TableHeaderFill : style.TableFill)!.Value;
        var border = style.BorderColor!.Value;
        var thickness = style.BorderWidth!.Value;
        var padding = style.Padding!.Value;
        var size = style.FontSize!.Value;
        var leading = Leading(style);
        // A cell's fill or border must never mask glyphs from another cell in the same row.
        if (thickness > 0 && (!Fits(thickness, box.Height) || widths.Any(width => !Fits(thickness, width))))
            throw Overflow(path);
        var (left, right, cellsToPaint, layoutRight, authoredLeft, authoredRight, exactWidth, leftTracksGrid, rightTracksGrid) =
            EmittedTableColumns(widths, box.X, path, box.Width, edges);
        var layoutTop = _pageHeight - box.Y;
        var layoutBottom = _pageHeight - bottom;
        var top = (long)Math.Round(TableRowEdge(box.Y, topOrigin) / PdfOperand);
        var low = (long)Math.Round(TableRowEdge(bottom, bottomOrigin) / PdfOperand);
        var topUnit = SharedTableBoundary(path, TableSide.Top, layoutTop, top);
        var bottomUnit = SharedTableBoundary(path, TableSide.Bottom, layoutBottom, low);
        if (topUnit > bottomUnit)
        {
            if (edges.Grid is { } grid)
            {
                RecordTableGridBoundary(grid, path, TableSide.Left, box.X, layoutBottom, layoutTop, left, leftTracksGrid);
                RecordTableGridBoundary(grid, path, TableSide.Right, layoutRight, layoutBottom, layoutTop, right, rightTracksGrid);
            }
            else
            {
                if (exactWidth)
                    RecordExactTableSlot(path, box.X, layoutRight, left, widths.Length);
                RecordTableBoundary(path, TableSide.Left, box.X, layoutBottom, layoutTop,
                    left, 0, left + (long)Math.Round(cellsToPaint[0] / PdfOperand) - 1);
                RecordTableBoundary(path, TableSide.Right, layoutRight, layoutBottom, layoutTop,
                    right, right - (long)Math.Round(cellsToPaint[^1] / PdfOperand) + 1, MicroPoints(_pageWidth));
            }
            RecordTableBoundary(path, TableSide.Bottom, layoutBottom, box.X, layoutRight, bottomUnit, 0, topUnit - 1);
            RecordTableBoundary(path, TableSide.Top, layoutTop, box.X, layoutRight, topUnit, bottomUnit + 1, MicroPoints(_pageHeight));
        }
        else if (topUnit != top || bottomUnit != low)
            throw Overflow(path);
        var topEdge = topUnit * PdfOperand;
        var bottomEdge = bottomUnit * PdfOperand;
        RecordTablePaint(left, right, authoredLeft, authoredRight, topEdge, bottomEdge, path);
        foreach (var (surface, isBorder) in TableSurfaces(cellsToPaint, left * PdfOperand, topEdge, bottomEdge, thickness))
        {
            token.ThrowIfCancellationRequested();
            var rectangle = TableSurfacePaint(surface, isBorder ? border : fill);
            paint.Add(new PdfArtifactPaint(protection?.Protect(rectangle) ?? rectangle));
        }
        var offset = new LayoutSum();
        for (var index = 0; index < widths.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var width = widths[index];
            var x = box.X + offset.Value;
            var key = repeat ? 0 : NewKey(path);
            var lines = row.Cells[index];
            var alignment = (!columns.IsDefault ? columns[index].Alignment : null) ?? style.Alignment!.Value;
            for (var line = 0; line < lines.Length; line++)
            {
                var shaped = lines[line];
                if (shaped.Glyphs.IsEmpty)
                    continue;
                var displayX = x + padding.Left + Alignment(alignment, width - padding.Left - padding.Right, shaped.Width);
                var ink = GlyphInk(shaped.Glyphs, size);
                displayX = TextX(ink.Left, ink.Right, displayX, size, path, flowing, glyphs: shaped.Glyphs);
                var baseline = box.Y + padding.Top + row.Shift + size + line * leading;
                if (!InkFitsPage(baseline, ink.Top, ink.Bottom))
                    throw Overflow(path);
                var text = new PdfTextPaint(shaped, displayX, baseline, size,
                    color.Red, color.Green, color.Blue);
                paint.Add(repeat ? new PdfArtifactPaint(text) : new PdfSemanticPaint(key, text));
            }
            if (!repeat)
                cells.Add(new PdfSemanticNode(key, rowIndex == 0 ? "TH" : "TD", [],
                    Language: languages?.GetValueOrDefault((rowIndex, index))));
            offset.Add(width);
        }
        return repeat ? null : new PdfSemanticNode(NewKey(path), "TR", cells.ToImmutable());

    }

    private PdfRectanglePaint TableSurfacePaint(FlowSurface surface, PdfColor color)
    {
        var left = PdfNumber.EmittedValue(surface.Left);
        var pageHeight = PdfNumber.EmittedValue(_pageHeight);
        var width = Math.Min(_pageWidth, PdfNumber.EmittedValue(surface.Width));
        var height = Math.Min(pageHeight, PdfNumber.EmittedValue(surface.Height));
        var bottom = PdfNumber.EmittedValue(PdfRectanglePaint.BottomY(_pageHeight, surface.Top, surface.Height));
        // The size and origin are serialized independently. Keep a rounded fill or border inside the emitted page.
        var x = Math.Clamp(left, 0, Math.Max(0, _pageWidth - width));
        var y = Math.Clamp(bottom, 0, Math.Max(0, pageHeight - height));
        return new(x, _pageHeight - y - height, width, height, color.Red, color.Green, color.Blue);
    }

    private struct LayoutSum
    {
        private double _error;
        internal double Value { get; private set; }
        internal double Correction => -_error;

        internal void Add(double amount)
        {
            var adjusted = amount - _error;
            var sum = Value + adjusted;
            _error = (sum - Value) - adjusted;
            Value = sum;
        }
    }

    private FlowInk EmittedRectangleInk(double x, double y, double width, double height)
    {
        var bottom = PdfNumber.EmittedValue(_pageHeight) - PdfNumber.EmittedValue(PdfRectanglePaint.BottomY(_pageHeight, y, height));
        var left = PdfNumber.EmittedValue(x);
        return new(bottom - PdfNumber.EmittedValue(height), bottom, left, left + PdfNumber.EmittedValue(width));
    }

    private ImmutableArray<PdfSemanticNode> StyledTableRows(PdfTable table, PdfBox box, string path,
        ImmutableArray<PdfPaint>.Builder paint, TableInkProtection? protection = null, bool flowing = false, TableEdges edges = default)
    {
        _atomicTables.Remove((table, box.Width), out var measured);
        var widths = measured?.Widths ?? ColumnWidths(table, box.Width, path);
        var languages = TableLanguages(table, path);
        var rows = ImmutableArray.CreateBuilder<PdfSemanticNode>();
        var offset = new LayoutSum();
        var precedingStart = -1;
        var precedingBottom = double.NegativeInfinity;
        var precedingRowBottom = double.NegativeInfinity;
        var yOrigin = edges.YOrigin ?? new LayoutCoordinate(box.Y);
        for (var index = 0; index <= table.Rows.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var remaining = box.Height - offset.Value;
            var row = measured is null
                ? MeasureRow(index == 0 ? table.Headers : table.Rows[index - 1], widths, _activeStyle, remaining, path)
                : measured.Rows[index];
            var y = box.Y + offset.Value;
            var topOrigin = yOrigin + offset;
            row = PositionTableRow(row, y, _activeStyle, precedingRowBottom);
            if (!Fits(row.Height, remaining))
                throw Overflow(path);
            var bounds = box with { Y = y, Height = row.Height };
            var rowProtection = precedingStart >= 0 && !Fits(precedingBottom + 2 * PdfOperand, bounds.Y)
                ? new TableInkProtection(this, paint, precedingStart, protection) : protection;
            var paintStart = paint.Count;
            offset.Add(row.Height);
            var end = box.Y + offset.Value;
            var bottom = index == table.Rows.Length ? TableBottom(edges, end) : end;
            var bottomOrigin = index == table.Rows.Length ? TableBottomOrigin(edges, end, yOrigin, offset)
                : yOrigin + offset;
            rows.Add(DrawRow(row, widths, table.Columns, _activeStyle, bounds, bottom, index, false, languages, path, paint,
                rowProtection, flowing, edges, topOrigin, bottomOrigin)!);
            RememberEarlierText(paint, paintStart, ref precedingStart, ref precedingBottom);
            precedingRowBottom = PdfNumber.EmittedValue(_pageHeight) - TableRowEdge(bottom, bottomOrigin);
        }
        return rows.ToImmutable();
    }
}
