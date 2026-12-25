using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace PdfBuildEngine;

internal sealed partial class PdfFixedLayout
{
    private readonly Dictionary<(PdfRow Row, double Width, double X, double Y, TableEdges Edges), ImmutableArray<PdfPlacement>> _rows = [];
    private sealed record StackLayout(ImmutableArray<PdfPlacement> Children, FlowFragment Fragment);
    private readonly Dictionary<(PdfStack Stack, double Width, double X, double Y, TableEdges Edges), StackLayout> _stacks = [];
    // Automatic placements own their paint edges. Keep the logical box for text and destinations.
    private readonly Dictionary<PdfPlacement, TableEdges> _tableEdges = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PdfBlock, long> _requiredPaintColumns = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PdfBlock, ImmutableArray<ShapedLine>> _flowText = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PdfList, ImmutableArray<(ImmutableArray<ShapedLine> Label, ImmutableArray<ShapedLine> Body)>>
        _flowLists = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, int> _projectedLineCounts = new(ReferenceEqualityComparer.Instance);
    private long _projectedCodeUnits;

    private MeasuredParagraph GetParagraph(PdfParagraph paragraph, PdfStyle style, double width, string path)
    {
        if (!_paragraphs.TryGetValue((paragraph.Id, width), out var measured))
        {
            measured = MeasureParagraph(paragraph, style, width, path, true);
            _paragraphs.Add((paragraph.Id, width), measured);
        }
        return measured;
    }

    private ImmutableArray<PdfSemanticNode> PlaceParagraph(int key, PdfParagraph paragraph, PdfBox box, string path,
        ImmutableArray<PdfPaint>.Builder paint, bool flowing)
    {
        var content = GetParagraph(paragraph, _activeStyle, box.Width, path);
        var leading = Leading(_activeStyle);
        if (!Fits(content.Lines.Length * leading, box.Height))
            throw Overflow(path);
        var spans = new Dictionary<int, PdfSemanticNode>();
        var order = 0;
        for (var row = 0; row < content.Lines.Length; row++)
            PaintParagraphLine(key, content.Lines[row], content.Languages, box with { Y = box.Y + row * leading },
                _activeStyle, path, paint, spans, ref order, flowing);
        return [.. spans.Values];
    }

    private ImmutableArray<PdfPlacement> RowPlacements(PdfRow row, double width, double pageX, double pageY, int depth, string path,
        TableEdges edges = default)
    {
        var key = (row, width, pageX, pageY, edges);
        if (_rows.TryGetValue(key, out var cached))
            return cached;
        if (row.Cells.IsDefaultOrEmpty || row.Cells.Length > options.Limits.MaxOperations ||
            row.Cells.Any(cell => cell?.Content is null))
            throw Error("DEF001", "A row requires content in every cell.", path);
        var widths = Allocate([.. row.Cells.Select(cell => cell.Width)], width, path);
        var minima = row.Cells.Select(cell => RequiredPaintColumns(cell.Content, path)).ToArray();
        TableGrid? grid = null;
        // A single cell with no inherited horizontal bounds has no sibling that needs a reserved interval.
        var tableSlots = row.Cells.Length == 1 && edges.Left is null && edges.Right is null
            ? default : RowTableEdges(row, minima, widths, width, pageX, path, edges, out grid);
        var result = ImmutableArray.CreateBuilder<PdfPlacement>(row.Cells.Length);
        var offset = new LayoutSum();
        for (var index = 0; index < row.Cells.Length; index++)
        {
            var child = row.Cells[index].Content;
            var childPath = FormattableString.Invariant($"{path}.cells[{index}]");
            var childEdges = minima[index] == 0 ? default : new TableEdges(
                tableSlots.IsDefault ? null : tableSlots[index], tableSlots.IsDefault ? null : tableSlots[index + 1],
                XOrigin: (edges.XOrigin ?? new LayoutCoordinate(pageX)) + offset,
                YOrigin: edges.YOrigin ?? new LayoutCoordinate(pageY), Grid: grid ?? edges.Grid);
            var height = MeasureBlock(child, Style(child, childPath), widths[index], pageX + offset.Value, pageY, childPath,
                depth + 1, childEdges);
            var placement = new PdfPlacement(child, new PdfBox(offset.Value, 0, widths[index], height));
            result.Add(placement);
            if (childEdges != default)
                _tableEdges.Add(placement, childEdges);
            offset.Add(widths[index]);
        }
        var placements = result.MoveToImmutable();
        if (edges.Bottom.HasValue)
        {
            var tallest = placements.Max(placement => placement.Box.Height);
            for (var index = 0; index < placements.Length; index++)
            {
                var placement = placements[index];
                if (minima[index] > 0 && placement.Box.Height == tallest)
                    _tableEdges[placement] = _tableEdges[placement] with { Bottom = edges.Bottom, BottomOrigin = edges.BottomOrigin };
            }
        }
        _rows.Add(key, placements);
        return placements;
    }

    private long RequiredPaintColumns(PdfBlock? block, string path)
    {
        if (block is PdfTable table)
            return table.Headers.IsDefaultOrEmpty ? 0 : table.Headers.Length;
        if (block is not (PdfRow or PdfStack or PdfSection))
            return 0;
        if (_requiredPaintColumns.TryGetValue(block, out var cached))
            return cached;

        token.ThrowIfCancellationRequested();
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw Error("DEF008", "The composition exceeds the supported nesting depth.", path);
        var count = block switch
        {
            PdfRow row when !row.Cells.IsDefaultOrEmpty => row.Cells.Sum(cell => RequiredPaintColumns(cell?.Content, path)),
            PdfStack stack when !stack.Content.IsDefaultOrEmpty => stack.Content.Max(child => RequiredPaintColumns(child, path)),
            PdfSection section when !section.Children.IsDefaultOrEmpty =>
                section.Children.Max(child => RequiredPaintColumns(child?.Block, path)),
            _ => 0
        };
        _requiredPaintColumns.Add(block, count);
        return count;
    }

    private ImmutableArray<long> RowTableEdges(PdfRow row, long[] minima, ImmutableArray<double> widths, double width,
        double pageX, string path, TableEdges outer, out TableGrid? grid)
    {
        grid = null;
        var remaining = minima.Sum();
        if (remaining == 0)
            return default;
        var total = new LayoutSum();
        foreach (var cellWidth in widths)
            total.Add(cellWidth);
        var pageWidth = MicroPoints(_pageWidth);
        var leftLimit = outer.Left ?? 0;
        var x = outer.XOrigin ?? new LayoutCoordinate(pageX);
        var end = x + total;
        var integralSlot = HasMinimumPaintWidth(x, total, remaining);
        var span = MicroPoints(total.Value);
        var canShare = outer.Left is null && outer.Right is null;
        var integralSpan = canShare && span > remaining &&
            NearPaintMidpoint(x.Value, out var first) && NearPaintMidpoint(end.Value, out var last) &&
            last - first == span && !FullWidthTableCells() && HasIntegralPaintCells();
        var reserved = integralSpan ? span : remaining;
        var left = outer.Left ?? Math.Clamp(TablePaintUnits(x, integralSlot || integralSpan), 0, pageWidth);
        var rightLimit = outer.Right ?? pageWidth;
        var fillsSlot = outer.Right.HasValue && Fits(width, total.Value);
        var reachesPageEdge = Fits(_authoredPageWidth, pageX + total.Value);
        var rightUnit = integralSpan || integralSlot ? left + reserved : TablePaintUnits(end);
        var right = fillsSlot || reachesPageEdge ? rightLimit
            : Math.Clamp(rightUnit, left, rightLimit);
        (left, right) = FitTableSlot(left, right, remaining, leftLimit, rightLimit, total.Value, path);
        if (canShare && right - left == reserved && (integralSpan || integralSlot && FullWidthTableCells()))
        {
            // An integral span uses one rounding origin for painted cells and the spaces between them.
            var layoutRight = pageX + total.Value;
            var sharedRight = SharedTableBoundary(path, TableSide.Right, layoutRight, right);
            left = SharedTableBoundary(path, TableSide.Left, pageX, sharedRight - reserved);
            right = left + reserved;
            if (left < leftLimit || right > rightLimit)
                throw Overflow(path);
            grid = new(path, pageX, layoutRight, x, left, reserved);
        }

        var edges = ImmutableArray.CreateBuilder<long>(widths.Length + 1);
        edges.Add(left);
        var offset = new LayoutSum();
        for (var index = 0; index < widths.Length - 1; index++)
        {
            token.ThrowIfCancellationRequested();
            offset.Add(widths[index]);
            remaining -= minima[index];
            left = Math.Clamp(GridPaintUnits(x + offset, grid ?? outer.Grid),
                left + minima[index], right - remaining);
            edges.Add(left);
        }
        edges.Add(right);
        return edges.MoveToImmutable();

        bool HasIntegralPaintCells()
        {
            for (var index = 0; index < widths.Length; index++)
            {
                if (!IsIntegralPaintLength(widths[index]) || minima[index] > 0 &&
                    !HasIntegralPaintEdges(row.Cells[index].Content, widths[index], default,
                        FormattableString.Invariant($"{path}.cells[{index}]")))
                    return false;
            }
            return true;
        }

        bool FullWidthTableCells()
        {
            for (var index = 0; index < row.Cells.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                if (!FullWidthTable(row.Cells[index].Content, widths[index],
                    FormattableString.Invariant($"{path}.cells[{index}]")))
                    return false;
            }
            return true;
        }
    }

    private bool HasIntegralPaintEdges(PdfBlock block, double width, LayoutCoordinate origin, string path)
    {
        token.ThrowIfCancellationRequested();
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw Error("DEF008", "The composition exceeds the supported nesting depth.", path);
        if (block is PdfTable table)
        {
            if (!IsIntegralPaintLength(origin.Value))
                return false;
            foreach (var column in ColumnWidths(table, width, path))
            {
                token.ThrowIfCancellationRequested();
                origin += column;
                if (!IsIntegralPaintLength(origin.Value))
                    return false;
            }
            return true;
        }

        var padding = Style(block, path).Padding!.Value;
        var inner = width - padding.Left - padding.Right;
        if (inner <= 0)
            return false;
        var start = origin + padding.Left;

        // Only painted edges determine whether the tables share a grid. A fixed table may leave part of its box unused.
        switch (block)
        {
            case PdfRow row:
                var widths = Allocate([.. row.Cells.Select(cell => cell.Width)], inner, path);
                var offset = new LayoutSum();
                for (var index = 0; index < widths.Length; index++)
                {
                    if (!ChildIsIntegral(row.Cells[index].Content, widths[index], start + offset, index))
                        return false;
                    offset.Add(widths[index]);
                }
                return true;
            case PdfStack stack:
                for (var index = 0; index < stack.Content.Length; index++)
                    if (!ChildIsIntegral(stack.Content[index], inner, start, index))
                        return false;
                return true;
            case PdfSection section:
                for (var index = 0; index < section.Children.Length; index++)
                {
                    if (section.Children[index] is not { } child || RequiredPaintColumns(child.Block, path) == 0)
                        continue;
                    if (!ChildIsIntegral(child.Block, child.Box.Width, start + child.Box.X, index))
                        return false;
                }
                return true;
            default:
                return false;
        }

        bool ChildIsIntegral(PdfBlock child, double childWidth, LayoutCoordinate start, int index) =>
            RequiredPaintColumns(child, path) == 0 || HasIntegralPaintEdges(child, childWidth, start,
                FormattableString.Invariant($"{path}.content[{index}]"));
    }

    private bool IsIntegralPaintLength(double width) =>
        Math.Abs(width - MicroPoints(width) * PdfOperand) <= 4 * (Math.BitIncrement(_pageWidth) - _pageWidth);

    private bool FullWidthTable(PdfBlock block, double width, string path)
    {
        token.ThrowIfCancellationRequested();
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw Error("DEF008", "The composition exceeds the supported nesting depth.", path);
        if (block is PdfTable table)
            return table.Columns.IsDefault || AllocationsSpanWidth(ColumnWidths(table, width, path), width);
        if (block is not (PdfRow or PdfStack or PdfSection))
            return false;
        var padding = Style(block, path).Padding!.Value;
        if (padding.Left != 0 || padding.Right != 0)
            return false;

        // Every table that paints at a cell edge must use the same parent slot, including at different heights.
        switch (block)
        {
            case PdfStack stack when !stack.Content.IsDefaultOrEmpty:
                for (var index = 0; index < stack.Content.Length; index++)
                    if (stack.Content[index] is { } child && RequiredPaintColumns(child, path) > 0 && !ChildFits(child, index))
                        return false;
                return true;
            case PdfSection section when !section.Children.IsDefaultOrEmpty:
                for (var index = 0; index < section.Children.Length; index++)
                    if (section.Children[index] is { } placement && RequiredPaintColumns(placement.Block, path) > 0 &&
                        (!SpansWidth(placement.Box, width) || !ChildFits(placement.Block, index)))
                        return false;
                return true;
            case PdfRow row when !row.Cells.IsDefaultOrEmpty && row.Cells.All(cell => RequiredPaintColumns(cell?.Content, path) > 0):
                var widths = Allocate([.. row.Cells.Select(cell => cell.Width)], width, path);
                if (!AllocationsSpanWidth(widths, width))
                    return false;
                for (var index = 0; index < widths.Length; index++)
                    if (!FullWidthTable(row.Cells[index].Content, widths[index], FormattableString.Invariant($"{path}.cells[{index}]")))
                        return false;
                return true;
            default:
                return false;
        }

        bool ChildFits(PdfBlock? child, int index) => child is not null &&
            FullWidthTable(child, width, FormattableString.Invariant($"{path}.content[{index}]"));
    }

    private static bool SpansWidth(PdfBox box, double width) =>
        box.X == 0 && Fits(box.Width, width) && Fits(width, box.Width);

    private static bool AllocationsSpanWidth(ImmutableArray<double> widths, double width)
    {
        var total = new LayoutSum();
        foreach (var column in widths)
            total.Add(column);
        return Fits(total.Value, width) && Fits(width, total.Value);
    }

    private StackLayout MeasureStack(PdfStack stack, double width, double pageX, double pageY, int depth, string path,
        TableEdges edges = default)
    {
        var key = (stack, width, pageX, pageY, edges);
        if (_stacks.TryGetValue(key, out var cached))
            return cached;
        if (stack.Content.IsDefaultOrEmpty || stack.Content.Length > options.Limits.MaxOperations)
            throw Error("DEF001", "A stack requires child content.", path);
        var result = ImmutableArray.CreateBuilder<PdfPlacement>(stack.Content.Length);
        var offset = new LayoutSum();
        var ink = FlowInk.Empty;
        var inkParts = new List<FlowInkPart>();
        var surfaces = new List<FlowSurface>();
        var surfaceBottom = double.NegativeInfinity;
        var precedingInkBottom = double.NegativeInfinity;
        foreach (var child in stack.Content)
        {
            if (child is null)
                throw Error("DEF001", "A stack child is missing.", path);
            var childPath = FormattableString.Invariant($"{path}.content[{result.Count}]");
            var style = Style(child, childPath);
            var paintsTable = RequiredPaintColumns(child, childPath) != 0;
            var yOrigin = paintsTable ? edges.YOrigin ?? new LayoutCoordinate(pageY) : default;
            var childEdges = paintsTable ? edges with { Bottom = null, BottomOrigin = null,
                XOrigin = edges.XOrigin ?? new LayoutCoordinate(pageX), YOrigin = yOrigin + offset } : default;
            var fragment = MeasureFragment(child, style, width, pageX, pageY + offset.Value, childPath, depth + 1, childEdges);
            var nominal = offset.Value;
            var shift = PlaceAfter(fragment, nominal, pageX, pageY, precedingInkBottom, surfaces,
                PositionedGroup(child) ? y => MeasureFragment(child, style, width, pageX, y, childPath, depth + 1,
                    paintsTable ? childEdges with { YOrigin = yOrigin + (y - pageY) } : default) : null,
                out fragment);
            if (shift > 0)
                offset.Add(shift);
            var height = fragment.Height;
            var start = offset.Value;
            var placement = new PdfPlacement(child, new PdfBox(0, start, width, height));
            result.Add(placement);
            offset.Add(height + (child is PdfParagraph ? style.ParagraphSpacing!.Value : 0));
            var origin = pageY + start;
            if (paintsTable)
            {
                childEdges = childEdges with { YOrigin = yOrigin + start };
                var end = pageY + offset.Value;
                var isLast = result.Count == stack.Content.Length;
                var bottom = isLast ? TableBottom(edges, end) : end;
                var bottomOrigin = isLast ? TableBottomOrigin(edges, end, yOrigin, offset) : yOrigin + offset;
                if (TableRowEdge(origin + height, childEdges.YOrigin + height) != TableRowEdge(bottom, bottomOrigin))
                {
                    childEdges = childEdges with { Bottom = bottom, BottomOrigin = bottomOrigin };
                    fragment = FlowBlockFragment(child, style, width, height, pageX, origin, childPath, depth + 1, childEdges);
                }
                if (childEdges != default)
                    _tableEdges.Add(placement, childEdges);
            }
            ink = ink.Union(fragment.Ink.Translate(0, start));
            precedingInkBottom = Math.Max(precedingInkBottom, FragmentEmittedBottom(fragment, origin));
            AddInkParts(inkParts, fragment, 0, start);
            surfaceBottom = Math.Max(surfaceBottom, start + fragment.SurfaceBottom);
            AddSurfaces(surfaces, fragment.Surfaces, 0, start);
        }
        var children = result.MoveToImmutable();
        var last = children[^1].Box;
        var layout = new StackLayout(children, new FlowFragment(last.Y + last.Height, ink, surfaceBottom, [.. surfaces], [.. inkParts]));
        _stacks.Add(key, layout);
        return layout;
    }

    private TableEdges InsetTableEdges(TableEdges edges, PdfBlock block, PdfInsets padding, double x, double y,
        double width, string path)
    {
        var minimum = RequiredPaintColumns(block, path);
        var bottom = padding.Bottom == 0 ? edges.Bottom : null;
        var bottomOrigin = padding.Bottom == 0 ? edges.BottomOrigin : null;
        var outerX = edges.XOrigin ?? new LayoutCoordinate(x);
        var xOrigin = outerX + padding.Left;
        var yOrigin = (edges.YOrigin ?? new LayoutCoordinate(y)) + padding.Top;
        if (minimum == 0 || edges.Left is not { } left || edges.Right is not { } right)
            return new TableEdges(Bottom: bottom, XOrigin: xOrigin, YOrigin: yOrigin, BottomOrigin: bottomOrigin);

        var inner = ConstrainTableEdges(left, right, padding.Left == 0 ? left : GridPaintUnits(xOrigin, edges.Grid),
            padding.Right == 0 ? right : GridPaintUnits(outerX + width + -padding.Right, edges.Grid),
            minimum, path);
        return inner with { Bottom = bottom, XOrigin = xOrigin, YOrigin = yOrigin, BottomOrigin = bottomOrigin,
            Grid = edges.Grid };
    }

    private TableEdges SectionChildEdges(TableEdges edges, PdfBox frame, PdfPlacement placement, string path)
    {
        var minimum = RequiredPaintColumns(placement.Block, path);
        if (minimum == 0)
            return default;
        var bounds = placement.Box;
        var xOrigin = (edges.XOrigin ?? new LayoutCoordinate(frame.X)) + bounds.X;
        var yOrigin = (edges.YOrigin ?? new LayoutCoordinate(frame.Y)) + bounds.Y;
        var localBottom = bounds.Y + bounds.Height;
        var takesFrameBottom = Fits(frame.Height, localBottom) && edges.Bottom.HasValue;
        var bottom = takesFrameBottom ? edges.Bottom!.Value : frame.Y + localBottom;
        var bottomOrigin = takesFrameBottom ? edges.BottomOrigin : yOrigin + bounds.Height;
        var positioned = new TableEdges(Bottom: bottom, XOrigin: xOrigin, YOrigin: yOrigin, BottomOrigin: bottomOrigin);
        if (edges.Left is not { } left || edges.Right is not { } right)
            return positioned;
        var authoredLeft = bounds.X == 0 ? left : GridPaintUnits(xOrigin, edges.Grid);
        var localRight = bounds.X + bounds.Width;
        var authoredRight = Fits(frame.Width, localRight) ? right
            : Math.Min(right, GridPaintUnits(xOrigin + bounds.Width, edges.Grid));
        var (slotLeft, slotRight) = FitTableSlot(authoredLeft, authoredRight, minimum, left, right, bounds.Width, path);
        return positioned with { Left = slotLeft, Right = slotRight, Grid = edges.Grid };
    }

    private (long Left, long Right) FitTableSlot(long left, long right, long minimum, long leftLimit, long rightLimit,
        double width, string path)
    {
        if (left < leftLimit)
            throw Overflow(path);
        if (minimum <= right - left)
            return (left, right);
        if (minimum > MicroPoints(width))
            throw Overflow(path);
        // A rounded interval may borrow room from its containing box. Check painted overlaps once the page is laid out.
        if (right == MicroPoints(_pageWidth) && right - minimum >= leftLimit)
            return (right - minimum, right);
        if (minimum <= rightLimit - left)
            return (left, left + minimum);
        throw Overflow(path);
    }

    private static TableEdges ConstrainTableEdges(long left, long right, long innerLeft, long innerRight, long minimum, string path)
    {
        if (minimum > right - left)
            throw Overflow(path);
        innerLeft = Math.Clamp(innerLeft, left, right - minimum);
        innerRight = Math.Clamp(innerRight, innerLeft + minimum, right);
        return new TableEdges(innerLeft, innerRight);
    }

    private readonly record struct FlowInk(double Top, double Bottom, double Left, double Right)
    {
        internal static FlowInk Empty => new(double.PositiveInfinity, double.NegativeInfinity, double.PositiveInfinity, double.NegativeInfinity);

        internal FlowInk Union(FlowInk other) => new(Math.Min(Top, other.Top), Math.Max(Bottom, other.Bottom),
            Math.Min(Left, other.Left), Math.Max(Right, other.Right));

        internal FlowInk Translate(double x, double y) => new(Top + y, Bottom + y, Left + x, Right + x);
    }

    private readonly record struct FlowSurface(double Left, double Top, double Width, double Height)
    {
        internal double Right => Left + Width;
        internal double Bottom => Top + Height;
        internal FlowSurface Translate(double x, double y) => new(Left + x, Top + y, Width, Height);
    }

    private readonly record struct FlowInkPart(FlowInk Bounds, double X = 0, double Baseline = 0, double Size = 0,
        ImmutableArray<ShapedGlyph> Glyphs = default, ImmutableArray<RunGlyph> Run = default)
    {
        internal FlowInkPart Translate(double x, double y) => this with { Bounds = Bounds.Translate(x, y), X = X + x, Baseline = Baseline + y };
    }

    private double FragmentTopShift(FlowFragment fragment, double y, double top)
    {
        if (fragment.InkParts.IsDefaultOrEmpty)
            return Math.Max(0, top - (y + fragment.InkTop));
        if (y + fragment.InkTop >= top + PdfOperand)
            return 0;
        var shift = 0.0;
        foreach (var part in fragment.InkParts)
            shift = Math.Max(shift, part.Run.IsDefaultOrEmpty && part.Glyphs.IsDefaultOrEmpty
                ? top - (y + part.Bounds.Top)
                : ShiftToClearInkTop(y + part.Baseline, part.Bounds.Top - part.Baseline, top));
        return shift;
    }

    private double FragmentEmittedBottom(FlowFragment fragment, double y)
    {
        if (fragment.InkParts.IsDefaultOrEmpty)
            return y + fragment.InkBottom;
        var bottom = double.NegativeInfinity;
        foreach (var part in fragment.InkParts)
            bottom = Math.Max(bottom, part.Run.IsDefaultOrEmpty && part.Glyphs.IsDefaultOrEmpty
                ? y + part.Bounds.Bottom
                : PhysicalBaseline(y + part.Baseline) + (part.Bounds.Bottom - part.Baseline));
        return bottom;
    }

    private static double SurfaceLimit(IEnumerable<FlowSurface> surfaces, double left, double right, double inkTop, double tolerance)
    {
        var bottom = double.NegativeInfinity;
        foreach (var surface in surfaces)
            if (!Fits(surface.Bottom + tolerance, inkTop) && !Fits(surface.Right + tolerance, left) && !Fits(right + tolerance, surface.Left))
                bottom = Math.Max(bottom, surface.Bottom);
        return bottom;
    }

    private static void AddSurfaces(List<FlowSurface> parent, ImmutableArray<FlowSurface> children, double x, double y)
    {
        if (!children.IsDefaultOrEmpty)
            foreach (var child in children)
                parent.Add(child.Translate(x, y));
    }

    private static void AddInkParts(List<FlowInkPart> parent, FlowFragment child, double x, double y)
    {
        if (child.InkParts.IsDefaultOrEmpty)
        {
            if (child.Ink.Left < child.Ink.Right)
                parent.Add(new FlowInkPart(child.Ink.Translate(x, y)));
            return;
        }
        foreach (var part in child.InkParts)
            parent.Add(part.Translate(x, y));
    }

    private double SurfaceShift(IEnumerable<FlowSurface> surfaces, FlowFragment fragment, double y, double pageX, double pageY)
    {
        var top = y + fragment.InkTop;
        if (fragment.InkParts.IsDefaultOrEmpty)
            return Math.Max(0, SurfaceLimit(surfaces, fragment.Ink.Left, fragment.Ink.Right, top, 0) - top);
        if (!surfaces.Any(surface => !Fits(surface.Bottom + 2 * PdfOperand, top)))
            return 0;
        var shift = 0.0;
        foreach (var part in fragment.InkParts)
            shift = Math.Max(shift, SurfacePartShift(surfaces, part, y, pageX, pageY));
        return shift;
    }

    private double SurfacePartShift(IEnumerable<FlowSurface> surfaces, FlowInkPart part, double y, double pageX, double pageY)
    {
        var top = y + part.Bounds.Top;
        if (part.Run.IsDefaultOrEmpty && part.Glyphs.IsDefaultOrEmpty)
            return Math.Max(0, SurfaceLimit(surfaces, part.Bounds.Left, part.Bounds.Right, top, 0) - top);
        if (!surfaces.Any(surface => !Fits(surface.Bottom + 2 * PdfOperand, top)))
            return 0;
        var shift = 0.0;
        var size = PdfNumber.EmittedValue(part.Size);
        var nominalBaseline = pageY + y + part.Baseline;
        var baseline = PhysicalBaseline(nominalBaseline);
        foreach (var glyph in part.Run.IsDefault ? ImmutableArray<RunGlyph>.Empty : part.Run)
            Include(glyph.Glyph);
        foreach (var glyph in part.Glyphs.IsDefault ? ImmutableArray<ShapedGlyph>.Empty : part.Glyphs)
            Include(glyph);
        return shift;

        void Include(ShapedGlyph glyph)
        {
            if (glyph.Font.GlyphBounds(glyph.Index) is not { } ink)
                return;
            var scale = size / glyph.Font.UnitsPerEm;
            var x = PdfNumber.EmittedValue(pageX + part.X + glyph.X);
            var glyphTop = baseline - ink.YMax * scale;
            var left = x + ink.XMin * scale;
            var right = x + ink.XMax * scale;
            foreach (var surface in surfaces)
            {
                var emitted = EmittedRectangleInk(pageX + surface.Left, pageY + surface.Top, surface.Width, surface.Height);
                if (Fits(emitted.Bottom, glyphTop) || Fits(emitted.Right, left) || Fits(right, emitted.Left))
                    continue;
                var highest = glyph.Font.GlyphHighestInStrip(glyph.Index, (emitted.Left - x) / scale, (emitted.Right - x) / scale);
                shift = Math.Max(shift, ShiftToClearInkTop(nominalBaseline, -highest * scale, emitted.Bottom));
            }
        }
    }

    private readonly record struct FlowFragment(double Height, FlowInk Ink, double SurfaceBottom = double.NegativeInfinity,
        ImmutableArray<FlowSurface> Surfaces = default, ImmutableArray<FlowInkPart> InkParts = default)
    {
        internal double InkTop => Ink.Top;
        internal double InkBottom => Ink.Bottom;

    }

    private FlowFragment FollowedBy(FlowFragment first, FlowFragment next, double pageX, double pageY,
        Func<double, FlowFragment>? measureNext = null)
    {
        IEnumerable<FlowSurface> priorSurfaces = first.Surfaces.IsDefault ? [] : first.Surfaces;
        var start = first.Height + PlaceAfter(next, first.Height, pageX, pageY, FragmentEmittedBottom(first, pageY),
            priorSurfaces, measureNext, out next);
        List<FlowSurface> surfaces = [];
        List<FlowInkPart> parts = [];
        AddSurfaces(surfaces, first.Surfaces, 0, 0);
        AddSurfaces(surfaces, next.Surfaces, 0, start);
        AddInkParts(parts, first, 0, 0);
        AddInkParts(parts, next, 0, start);
        return new(start + next.Height, first.Ink.Union(next.Ink.Translate(0, start)),
            Math.Max(first.SurfaceBottom, start + next.SurfaceBottom), [.. surfaces], [.. parts]);
    }

    private double PlaceAfter(FlowFragment initial, double offset, double pageX, double pageY, double priorInk,
        IEnumerable<FlowSurface> surfaces, Func<double, FlowFragment>? measure, out FlowFragment fragment)
    {
        fragment = initial;
        var shift = 0.0;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var required = Math.Max(FragmentTopShift(fragment, pageY + offset, priorInk), SurfaceShift(surfaces, fragment, offset, pageX, pageY));
            if (Fits(required, shift))
                return shift;
            shift = required;
            if (measure is null)
                return shift;
            fragment = measure(pageY + offset + shift);
        }
        return double.PositiveInfinity;
    }

    private FlowFragment ParagraphFragment(ImmutableArray<ParagraphLine> lines, int start, int count, PdfStyle style,
        double width, double pageX, string path)
    {
        var padding = style.Padding!.Value;
        var leading = Leading(style);
        var size = style.FontSize!.Value;
        var ink = FlowInk.Empty;
        var parts = ImmutableArray.CreateBuilder<FlowInkPart>(count);
        for (var index = 0; index < count; index++)
        {
            var part = ParagraphInkPart(lines[start + index], style, width, pageX, padding.Left, index * leading + size, path).Translate(0, padding.Top);
            ink = ink.Union(part.Bounds);
            parts.Add(part);
        }
        return new(count * leading + padding.Top + padding.Bottom, ink, InkParts: parts.MoveToImmutable());
    }

    private FlowInkPart ParagraphInkPart(ParagraphLine line, PdfStyle style, double width, double pageX,
        double left, double baseline, string path)
    {
        var preferred = left + Alignment(style, width, line.Width);
        var x = TextX(line.InkLeft, line.InkRight, pageX + preferred, style.FontSize!.Value, path, flowing: true, run: line.Glyphs) - pageX;
        return new(new(baseline + line.InkTop, baseline + line.InkBottom, x + line.InkLeft, x + line.InkRight),
            x, baseline, style.FontSize!.Value, Run: line.Glyphs);
    }

    private (FlowFragment Minimum, FlowFragment Preferred) FirstFragment(PdfBlock block, PdfStyle style, double width,
        double height, double pageX, double pageY, string path)
    {
        if (block is PdfParagraph paragraph)
        {
            var padding = style.Padding!.Value;
            var innerWidth = width - (padding.Left + padding.Right);
            if (innerWidth <= 0)
                throw Overflow(path);
            var lines = GetParagraph(paragraph, style, innerWidth, path).Lines;
            var minimum = ParagraphFragment(lines, 0, 1, style, innerWidth, pageX, path);
            return (minimum, preferParagraphFragments
                ? ParagraphFragment(lines, 0, PreferredParagraphFragment(lines.Length), style, innerWidth, pageX, path) : minimum);
        }
        if (block is PdfTable table)
        {
            var columns = ColumnWidths(table, width, path);
            var (header, row) = FlowTableStart(table, columns, style, height, path);
            var fragment = TableFragment(table, row is null ? [header] : [header, row], columns, style, pageX, pageY, path);
            return (fragment, fragment);
        }
        var whole = MeasureFragment(block, style, width, pageX, pageY, path, 1);
        return (whole, whole);
    }

    private static bool PositionedGroup(PdfBlock block) => block is PdfStack or PdfRow or PdfSection or PdfTable;

    private FlowFragment MeasureFragment(PdfBlock block, PdfStyle style, double width, double pageX, double pageY, string path, int depth,
        TableEdges edges = default)
        => FlowBlockFragment(block, style, width, MeasureBlock(block, style, width, pageX, pageY, path, depth, edges),
            pageX, pageY, path, depth, edges);

    private FlowFragment FlowBlockFragment(PdfBlock block, PdfStyle style, double width, double height, double pageX, double pageY,
        string path, int depth, TableEdges edges = default)
    {
        EnsureCompositionDepth(depth, path);
        var padding = style.Padding!.Value;
        var innerWidth = width - (padding.Left + padding.Right);
        if (block is PdfParagraph paragraph)
        {
            var lines = GetParagraph(paragraph, style, innerWidth, path).Lines;
            return ParagraphFragment(lines, 0, lines.Length, style, innerWidth, pageX, path);
        }
        if (block is PdfList list)
            return FlowListFragment(list, style, innerWidth, height, pageX, path);
        if (block is PdfTable table)
        {
            var measured = MeasureAtomicTable(table, width, style, path);
            return TableFragment(table, measured.Rows, measured.Widths, style, pageX, pageY, path, width, edges);
        }
        if (block is PdfStack stack)
        {
            var layout = MeasureStack(stack, innerWidth, pageX + padding.Left, pageY + padding.Top, depth, path,
                InsetTableEdges(edges, stack, padding, pageX, pageY, width, path)).Fragment;
            List<FlowSurface> surfaces = [];
            List<FlowInkPart> parts = [];
            AddSurfaces(surfaces, layout.Surfaces, padding.Left, padding.Top);
            AddInkParts(parts, layout, padding.Left, padding.Top);
            return new(height, layout.Ink.Translate(padding.Left, padding.Top), padding.Top + layout.SurfaceBottom, [.. surfaces], [.. parts]);
        }
        if (block is PdfHeading or PdfLink)
        {
            var text = block is PdfHeading heading ? heading.Text : ((PdfLink)block).Text;
            if (block is PdfLink && string.IsNullOrWhiteSpace(text))
                throw Error("DEF007", "A link requires visible text.", path);
            if (text is null)
                throw Error("DEF001", "A text value is missing.", path);
            if (!_flowText.TryGetValue(block, out var lines))
            {
                lines = Shape(text, style.FontSize!.Value, path, style);
                _flowText.Add(block, lines);
            }
            var inkBounds = FlowInk.Empty;
            var inkParts = new List<FlowInkPart>();
            var size = style.FontSize!.Value;
            var leading = Leading(style);
            var (offset, thickness) = block is PdfLink ? LinkUnderline(size, leading) : (0.0, 0.0);
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index];
                var ink = GlyphInk(line.Glyphs, size);
                var baseline = padding.Top + size + index * leading;
                var x = padding.Left + Alignment(style, innerWidth, line.Width);
                if (block is PdfHeading)
                    x = TextX(ink.Left, ink.Right, pageX + x, size, path, flowing: true, glyphs: line.Glyphs) - pageX;
                var part = new FlowInk(baseline + ink.Top, baseline + ink.Bottom, x + ink.Left, x + ink.Right);
                inkBounds = inkBounds.Union(part);
                inkParts.Add(new(part, x, baseline, size, line.Glyphs));
                var underline = UnderlineSpan(line, padding.Left, innerWidth, x);
                if (thickness > 0.0000005 && underline.Width > 0.0000005)
                {
                    var underlineInk = new FlowInk(baseline + offset, baseline + offset + thickness,
                        underline.Start, underline.Start + underline.Width);
                    inkBounds = inkBounds.Union(underlineInk);
                    inkParts.Add(new(underlineInk));
                }
            }
            return new(height, inkBounds, InkParts: [.. inkParts]);
        }
        var placements = block switch
        {
            PdfRow row => RowPlacements(row, innerWidth, pageX + padding.Left, pageY + padding.Top, depth, path,
                InsetTableEdges(edges, row, padding, pageX, pageY, width, path)),
            PdfSection section => section.Children,
            _ => []
        };
        if (placements.IsDefaultOrEmpty)
            return new(height, new(0, height, 0, width));
        var frame = new PdfBox(pageX + padding.Left, pageY + padding.Top, innerWidth,
            height - padding.Top - padding.Bottom);
        var sectionEdges = block is PdfSection ? InsetTableEdges(edges, block, padding, pageX, pageY, width, path) : default;
        var groupInk = FlowInk.Empty;
        var surfaceBottom = double.NegativeInfinity;
        List<FlowSurface> groupSurfaces = [];
        List<FlowInkPart> groupParts = [];
        for (var index = 0; index < placements.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var placement = placements[index];
            var childPath = block switch
            {
                PdfRow => FormattableString.Invariant($"{path}.cells[{index}]"),
                _ => FormattableString.Invariant($"{path}[{index}]")
            };
            if (placement?.Block is not { } child)
                throw Error("DEF001", "A placement is missing content.", childPath);
            if (block is PdfSection)
                _ = InFrame(placement.Box, frame, childPath);
            var x = padding.Left + placement.Box.X;
            var y = padding.Top + placement.Box.Y;
            var childEdges = block is PdfSection
                ? SectionChildEdges(sectionEdges, frame, placement, childPath)
                : _tableEdges.GetValueOrDefault(placement);
            var childInk = FlowBlockFragment(child, Style(child, childPath), placement.Box.Width,
                placement.Box.Height, frame.X + placement.Box.X, frame.Y + placement.Box.Y, childPath, depth + 1, childEdges);
            groupInk = groupInk.Union(childInk.Ink.Translate(x, y));
            surfaceBottom = Math.Max(surfaceBottom, y + childInk.SurfaceBottom);
            AddSurfaces(groupSurfaces, childInk.Surfaces, x, y);
            AddInkParts(groupParts, childInk, x, y);
        }
        return new(height, groupInk, surfaceBottom, [.. groupSurfaces], [.. groupParts]);
    }

    private static int PreferredParagraphFragment(int remainingLines) => remainingLines < 4 ? remainingLines : 2;

    private FlowFragment FlowListFragment(PdfList list, PdfStyle style, double width, double height, double pageX, string path)
    {
        if (list.Items.IsDefaultOrEmpty || width <= 24)
            throw Error("DEF001", "A list has no items or adequate label space.", path);
        var size = style.FontSize!.Value;
        if (!_flowLists.TryGetValue(list, out var shaped))
        {
            var items = ImmutableArray.CreateBuilder<(ImmutableArray<ShapedLine>, ImmutableArray<ShapedLine>)>(list.Items.Length);
            foreach (var item in list.Items)
            {
                token.ThrowIfCancellationRequested();
                ListItemHeight(item, Leading(style), path);
                items.Add((Shape(item.Label, size, path, style), Shape(item.Text, size, path, style)));
            }
            shaped = items.MoveToImmutable();
            _flowLists.Add(list, shaped);
        }

        var leading = Leading(style);
        var offset = new LayoutSum();
        offset.Add(style.Padding!.Value.Top);
        var bounds = FlowInk.Empty;
        var inkParts = new List<FlowInkPart>();
        var left = style.Padding.Value.Left;
        for (var index = 0; index < shaped.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var (label, body) = shaped[index];
            Include(label, left, 24);
            Include(body, left + 24, width - 24);
            offset.Add(ListItemHeight(list.Items[index], leading, path));
        }
        return new(height, bounds, InkParts: [.. inkParts]);

        void Include(ImmutableArray<ShapedLine> lines, double boxX, double boxWidth)
        {
            for (var index = 0; index < lines.Length; index++)
            {
                var ink = GlyphInk(lines[index].Glyphs, size);
                var baseline = offset.Value + size + index * leading;
                var preferred = boxX + Alignment(style, boxWidth, lines[index].Width);
                var x = TextX(ink.Left, ink.Right, pageX + preferred, size, path, flowing: true, glyphs: lines[index].Glyphs) - pageX;
                var part = new FlowInk(baseline + ink.Top, baseline + ink.Bottom, x + ink.Left, x + ink.Right);
                bounds = bounds.Union(part);
                inkParts.Add(new(part, x, baseline, size, lines[index].Glyphs));
            }
        }
    }

    private double MeasureBlock(PdfBlock definition, PdfStyle style, double width, double pageX, double pageY, string path, int depth,
        TableEdges edges = default)
    {
        token.ThrowIfCancellationRequested();
        EnsureCompositionDepth(depth, path);
        var padding = style.Padding!.Value;
        var innerWidth = width - (padding.Left + padding.Right);
        var leading = Leading(style);
        if (!(innerWidth > 0) && definition is not PdfTable)
            throw Overflow(path);
        var height = definition switch
        {
            PdfParagraph paragraph => GetParagraph(paragraph, style, innerWidth, path).Lines.Length * leading,
            PdfHeading heading => CountLines(heading.Text, path) * leading,
            PdfLink link => CountLines(link.Text, path) * leading,
            PdfList list when !list.Items.IsDefaultOrEmpty => ListHeight(list, leading, path),
            PdfRow row => RowPlacements(row, innerWidth, pageX + padding.Left, pageY + padding.Top, depth, path,
                InsetTableEdges(edges, row, padding, pageX, pageY, width, path)).Max(cell => cell.Box.Height),
            PdfStack stack => MeasureStack(stack, innerWidth, pageX + padding.Left, pageY + padding.Top, depth, path,
                InsetTableEdges(edges, stack, padding, pageX, pageY, width, path)).Fragment.Height,
            PdfSection section => SectionHeight(section, path),
            PdfFigure figure => VectorHeight(figure.Path, path) + CaptionHeight(figure.Caption, style, path),
            PdfArtifact artifact => VectorHeight(artifact.Path, path),
            PdfImage image => ImageFlowHeight(image, style, path),
            PdfChart chart => ChartHeight(chart, innerWidth, path),
            PdfTable table => AtomicTableHeight(table, width, style, pageY, path) - padding.Top - padding.Bottom,
            _ => throw Error("DEF001", "This block has no supported flow measurement.", path)
        };
        var total = height + padding.Top + padding.Bottom;
        if (!(total is > 0 and <= 14400))
            throw Overflow(path);
        return total;
    }

    private int CountLines(string? text, string path, int maximum = TextShaper.DefaultMaxLines)
    {
        if (text is null || text.Length > TextShaper.MaxTextCodeUnits)
            throw Error("DEF001", "The text is missing or exceeds its input limit.", path);
        var workLimit = 2L * (options.Limits.MaxOperations - _glyphs + (long)maximum - 1);
        if (text.Length > workLimit)
            throw DrawingLimit(path);
        if (_projectedLineCounts.TryGetValue(text, out var cached))
            return cached <= maximum ? cached : throw Overflow(path);
        var projectionLimit = 4L * options.Limits.MaxOperations + 2L * TextShaper.DefaultMaxLines;
        if (text.Length > projectionLimit - _projectedCodeUnits)
            throw DrawingLimit(path);
        _projectedCodeUnits += text.Length;
        var lines = 1;
        var rest = text.AsSpan();
        while (!rest.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(rest.Length, 16_384);
            lines += rest[..count].Count('\n');
            if (lines > maximum)
                throw Overflow(path);
            rest = rest[count..];
        }
        _projectedLineCounts.Add(text, lines);
        return lines;
    }

    private double ListHeight(PdfList list, double leading, string path)
    {
        var height = new LayoutSum();
        foreach (var item in list.Items)
        {
            token.ThrowIfCancellationRequested();
            height.Add(ListItemHeight(item, leading, path));
            if (height.Value > 14400)
                throw Overflow(path);
        }
        return height.Value;
    }

    private double ListItemHeight(PdfListItem? item, double leading, string path)
    {
        if (item is null)
            throw Overflow(path);
        if (string.IsNullOrWhiteSpace(item.Label))
            throw Error("DEF010", "A list item requires a visible label.", path);
        return Math.Max(16, leading * Math.Max(CountLines(item.Label, path), CountLines(item.Text, path)));
    }

    private static double SectionHeight(PdfSection section, string path)
    {
        if (section.Children.IsDefaultOrEmpty)
            throw Error("DEF001", "A flowing section requires child placements.", path);
        var height = 0.0;
        foreach (var child in section.Children)
        {
            if (child?.Block is null)
                throw Error("DEF001", "A placement is missing content.", path);
            height = Math.Max(height, child.Box.Y + child.Box.Height);
        }
        return height;
    }

}
