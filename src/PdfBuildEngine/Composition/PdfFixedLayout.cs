using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace PdfBuildEngine;

internal sealed partial class PdfFixedLayout
{
    private readonly HashSet<string> _identifiers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PdfResolvedDestination> _destinations = new(StringComparer.Ordinal);
    private readonly Dictionary<int, string> _headingPaths = [];
    private readonly Dictionary<int, PdfBookmark> _bookmarks = [];
    private readonly Dictionary<PdfPathPaint, FlowInk> _vectorInk = new(ReferenceEqualityComparer.Instance);
    private int _nextKey = 1;
    private int _page;
    private double _pageWidth;
    private double _authoredPageWidth;
    private double _pageHeight;
    private int _glyphs;
    private long _maskWork;
    private int _commands;
    private int _lines;
    private int _runs;
    private long _vectorTerms;
    private string _language = "";
    private string _font = "";
    private PdfTheme? _theme;
    private readonly ImmutableArray<PdfResolvedPage>.Builder _pages = ImmutableArray.CreateBuilder<PdfResolvedPage>();
    private readonly ImmutableArray<PdfLayoutItem>.Builder _items = ImmutableArray.CreateBuilder<PdfLayoutItem>();
    private readonly Dictionary<(string Id, double Width), MeasuredParagraph> _paragraphs = [];
    private PdfStyle _activeStyle = new();
    private readonly PdfEngineOptions options;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<TrueTypeFont>> fonts;
    private readonly CancellationToken token;
    private readonly int pageCountHint;
    private readonly bool preferParagraphFragments;
    private readonly IReadOnlyDictionary<PdfImageInput, PdfImageData> _images;

    internal PdfFixedLayout(PdfEngineOptions options, IReadOnlyDictionary<string, IReadOnlyList<TrueTypeFont>> fonts,
        CancellationToken token, int pageCountHint, IReadOnlyDictionary<PdfImageInput, PdfImageData>? images = null,
        bool preferParagraphFragments = true, IReadOnlyDictionary<TableBoundary, long>? tableBoundaries = null)
    {
        this.options = options;
        this.fonts = fonts;
        this.token = token;
        this.pageCountHint = pageCountHint;
        this.preferParagraphFragments = preferParagraphFragments;
        _sharedTableBoundaries = tableBoundaries;
        _images = images ?? ImmutableDictionary<PdfImageInput, PdfImageData>.Empty;
    }

    internal bool UsedParagraphPreference { get; private set; }

    internal PdfResolvedDocument Compose(PdfDocument source)
    {
        if (source.Pages.IsDefaultOrEmpty || source.Pages.Length > options.Limits.MaxPages)
            throw Error("DEF001", "The source page count is invalid.", "pages");
        _language = source.Language;
        _font = source.Font;
        _theme = source.Theme;
        var semantic = ImmutableArray.CreateBuilder<PdfSemanticNode>();
        for (var index = 0; index < source.Pages.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var path = FormattableString.Invariant($"pages[{index}]");
            var page = source.Pages[index];
            if (page?.Size is null || page.Content.IsDefault)
                throw Error("DEF001", "A page or its content is missing.", path);
            if (page.Label is { } label && (string.IsNullOrWhiteSpace(label) || label.Any(char.IsControl)))
                throw Error("DEF001", "A page label requires visible text without control characters.", path + ".label");
            var firstPage = _pages.Count;

            var paint = ImmutableArray.CreateBuilder<PdfPaint>();
            var links = ImmutableArray.CreateBuilder<PdfResolvedLink>();
            var frame = page.Size.Frame(path);
            _pageWidth = PdfNumber.EmittedValue(frame.Width);
            _authoredPageWidth = frame.Width;
            _pageHeight = frame.Height;
            var siblings = ImmutableArray.CreateBuilder<PdfSemanticNode>();
            siblings.AddRange(Place(page.Content, default, frame, 1, path, paint, links));
            if (page.Flow is { } flow)
                Flow(flow, page.Size, path, siblings, paint, links);
            else
                FinishPage(page.Size, paint, links);
            if (page.Label is not null)
                _pages[firstPage] = _pages[firstPage] with { Label = page.Label };
            semantic.AddRange(OrderSiblings(siblings.ToImmutable(), page.ReadingOrder, path));
        }

        foreach (var page in _pages)
        foreach (var link in page.Links)
            if (!link.IsExternal && !_destinations.ContainsKey(link.Target))
                throw Error("DEF007", "An internal link target does not exist.", link.Path);

        var children = semantic.ToImmutable();
        if (options.Version == PdfVersion.Pdf17)
            CheckHeadingOrder(children);
        var pages = _pages.ToImmutable();
        return new PdfResolvedDocument(source.Title, pages,
            new PdfSemanticNode(0, "Document", children), source.Language,
            _destinations.ToImmutableDictionary(StringComparer.Ordinal),
            new PdfLayoutResult([.. pages.Select(page => page.Size)], _items.ToImmutable(), []),
            Bookmarks: [.. EnumerateBookmarks(children)]);
    }

    private IEnumerable<PdfBookmark> EnumerateBookmarks(ImmutableArray<PdfSemanticNode> nodes)
    {
        foreach (var node in nodes)
        {
            token.ThrowIfCancellationRequested();
            if (_bookmarks.TryGetValue(node.Key, out var bookmark))
                yield return bookmark;
            foreach (var descendant in EnumerateBookmarks(node.Children))
                yield return descendant;
        }
    }

    private sealed class TableInkProtection(PdfFixedLayout layout, ImmutableArray<PdfPaint>.Builder prior, int start,
        TableInkProtection? enclosing = null)
    {
        private readonly int _stop = prior.Count;

        internal PdfRectanglePaint Protect(PdfRectanglePaint rectangle)
        {
            var bounds = layout.EmittedRectangleInk(rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);
            if (Fits(bounds.Right, bounds.Left) || Fits(bounds.Bottom, bounds.Top))
                return rectangle;
            var text = ImmutableArray.CreateBuilder<PdfProtectedText>();
            Collect(bounds, text);
            return text.Count == 0 ? rectangle : rectangle with { ProtectedText = text.ToImmutable() };
        }

        private void Collect(FlowInk bounds, ImmutableArray<PdfProtectedText>.Builder text)
        {
            enclosing?.Collect(bounds, text);
            layout.CollectProtectedText(prior, start, _stop, bounds, text);
        }
    }

    private ImmutableArray<PdfSemanticNode> Place(ImmutableArray<PdfPlacement> placements, ImmutableArray<string> readingOrder,
        PdfBox frame, int depth, string path, ImmutableArray<PdfPaint>.Builder paint, ImmutableArray<PdfResolvedLink>.Builder links,
        bool autoHeight = false, bool preserveEarlierText = false, TableInkProtection? enclosingProtection = null,
        TableEdges sectionEdges = default)
    {
        if (!placements.IsDefaultOrEmpty)
            EnsureCompositionDepth(depth, path);
        var order = new List<PdfSemanticNode>();
        var precedingBottom = double.NegativeInfinity;
        var precedingStart = -1;
        var frameX = sectionEdges.XOrigin ?? (frame.X == 0 ? (LayoutCoordinate?)null : new LayoutCoordinate(frame.X));
        var frameY = sectionEdges.YOrigin ?? (frame.Y == 0 ? (LayoutCoordinate?)null : new LayoutCoordinate(frame.Y));
        for (var i = 0; i < placements.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var position = FormattableString.Invariant($"{path}.content[{i}]");
            var placement = placements[i];
            if (placement?.Block is not { } block)
                throw Error("DEF001", "A placement is missing content.", position);
            Claim(block, position);
            var box = InFrame(placement.Box, frame, position);
            var edges = autoHeight ? _tableEdges.GetValueOrDefault(placement) : SectionChildEdges(sectionEdges, frame, placement, position);
            var xOrigin = edges.XOrigin ?? (frameX is { } x ? x + placement.Box.X : null);
            var yOrigin = edges.YOrigin ?? (frameY is { } y ? y + placement.Box.Y : null);
            edges = edges with { XOrigin = xOrigin, YOrigin = yOrigin };
            box = AtOrigin(box, edges);
            var protection = preserveEarlierText && precedingStart >= 0 && !Fits(precedingBottom + 2 * PdfOperand, box.Y)
                ? new TableInkProtection(this, paint, precedingStart, enclosingProtection) : enclosingProtection;
            var start = paint.Count;
            var node = PlaceClaimed(block, box, depth, position, paint, links, autoHeight, protection, edges);
            if (preserveEarlierText)
                RememberEarlierText(paint, start, ref precedingStart, ref precedingBottom);
            if (node is null)
                continue;
            order.Add(node);
        }
        return OrderSiblings([.. order], readingOrder, path);
    }

    private void EnsureCompositionDepth(int depth, string path)
    {
        if (depth > options.Limits.DefinitionDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw Error("DEF008", "The composition exceeds the supported nesting depth.", path);
    }

    private ImmutableArray<PdfSemanticNode> OrderSiblings(ImmutableArray<PdfSemanticNode> source,
        ImmutableArray<string> readingOrder, string path)
    {
        if (readingOrder.IsDefault)
            return source;
        var siblings = source.ToDictionary(node => node.Key);
        var selected = ImmutableArray.CreateBuilder<PdfSemanticNode>();
        foreach (var id in readingOrder)
        {
            token.ThrowIfCancellationRequested();
            if (id is null || !_destinations.TryGetValue(id, out var destination) || !siblings.Remove(destination.Key, out var node))
                throw Error("DEF006", "Reading order must list the semantic siblings exactly once.", path);
            selected.Add(node);
        }
        if (siblings.Count != 0)
            throw Error("DEF006", "Reading order must list the semantic siblings exactly once.", path);
        return selected.ToImmutable();
    }

    private void Claim(PdfBlock? block, string path)
    {
        if (block is null || string.IsNullOrWhiteSpace(block.Id) || !_identifiers.Add(block.Id))
            throw Error("DEF003", "An element identifier is missing or duplicated.", path);
        if (_identifiers.Count > options.Limits.MaxOperations)
            throw Error("DEF008", "The document exceeds its configured element limit.", path);
    }

    private void FinishPage(PdfPageSize size, ImmutableArray<PdfPaint>.Builder paint, ImmutableArray<PdfResolvedLink>.Builder links)
    {
        if (_pages.Count >= options.Limits.MaxPages)
            throw PdfValidationException.Error("LAY002", PdfDiagnosticStage.Layout, "The configured page limit was exceeded.");
        if (paint.Count > options.Limits.MaxOperations - _commands)
            throw PdfValidationException.Error("LAY003", PdfDiagnosticStage.Layout,
                "The document exceeds the configured drawing operation limit.");
        CheckTablePaintClearance();
        _commands += paint.Count;
        for (var i = 0; i < links.Count; i++)
        {
            var link = links[i];
            var lines = ImmutableArray.CreateBuilder<PdfBox>();
            foreach (var region in link.Lines)
            {
                var left = Math.Max(0, Enclose(region.X, false));
                var right = Math.Min(PdfNumber.EmittedValue(size.Width.Points), Enclose(region.X + region.Width, true));
                var upper = Math.Min(PdfNumber.EmittedValue(size.Height.Points), Enclose(size.Height.Points - region.Y, true));
                var lower = Math.Max(0, Enclose(size.Height.Points - (region.Y + region.Height), false));
                if (right > left && upper > lower)
                    lines.Add(new PdfBox(left, size.Height.Points - upper, right - left, upper - lower));
            }
            if (lines.Count == 0)
                throw Error("DEF007", "A link requires a visible hit area on its page.", link.Path);
            links[i] = link with { Lines = lines.ToImmutable() };
        }
        _pages.Add(new PdfResolvedPage(size, paint.ToImmutable(), links.ToImmutable()));
        _vectorInk.Clear();
        _page++;

        static double Enclose(double value, bool upper)
        {
            var emitted = PdfNumber.EmittedValue(value);
            const double tolerance = 1e-10;
            return upper && emitted < value - tolerance ? emitted + 0.000001
                : !upper && emitted > value + tolerance ? emitted - 0.000001
                : emitted;
        }
    }

    private PdfSemanticNode? PlaceClaimed(PdfBlock block, PdfBox box, int depth, string path,
        ImmutableArray<PdfPaint>.Builder paint, ImmutableArray<PdfResolvedLink>.Builder links, bool autoHeight = false,
        TableInkProtection? protection = null, TableEdges edges = default)
    {
        var previous = _activeStyle;
        var style = Style(block, path);
        _activeStyle = style;
        Track(block, box, style, paint.Count);
        try
        {
            var padding = style.Padding!.Value;
            var inner = block is PdfTable ? box : Inset(box, padding, path);
            var tableEdges = edges;
            if (block is not PdfTable && (PositionedGroup(block) || edges.XOrigin.HasValue || edges.YOrigin.HasValue))
            {
                tableEdges = InsetTableEdges(edges, block, padding, box.X, box.Y, box.Width, path);
                inner = AtOrigin(inner, tableEdges);
            }
            var node = Add(block, inner, depth, path, paint, links, autoHeight, protection, tableEdges);
            if (node is not null)
                _destinations.Add(block.Id, new PdfResolvedDestination(_page, node.Key, box.X, box.Y));
            return node;
        }
        finally
        {
            _activeStyle = previous;
        }
    }

    private void Track(PdfBlock block, PdfBox box, PdfStyle style, int order)
        => _items.Add(new PdfLayoutItem(_page, box, style, order, block.Id));

    private PdfStyle Style(PdfBlock block, string path) => PdfStyles.Resolve(_font, options, _theme, Role(block), block, path);

    internal static string Role(PdfBlock block) => block switch
    {
        PdfHeading heading => "H" + heading.Level.ToString(CultureInfo.InvariantCulture),
        PdfSection or PdfRow or PdfStack => "Sect",
        PdfList => "L",
        PdfTable => "Table",
        PdfFigure => "Figure",
        PdfImage image => image.IsDecorative ? "Artifact" : "Figure",
        PdfChart => "Figure",
        PdfArtifact => "Artifact",
        PdfLink => "Link",
        _ => "P"
    };

    private static PdfBox Inset(PdfBox box, PdfInsets insets, string path, bool allowEmpty = false)
    {
        var width = box.Width - (insets.Left + insets.Right);
        var height = box.Height - (insets.Top + insets.Bottom);
        if (allowEmpty ? !Fits(0, width) || !Fits(0, height) : !(width > 0) || !(height > 0))
            throw Overflow(path);
        return new PdfBox(box.X + insets.Left, box.Y + insets.Top, Math.Max(0, width), Math.Max(0, height));
    }

    private PdfSemanticNode? Add(PdfBlock block, PdfBox box, int depth, string path,
        ImmutableArray<PdfPaint>.Builder paint, ImmutableArray<PdfResolvedLink>.Builder links, bool autoHeight,
        TableInkProtection? protection, TableEdges edges)
    {
        var key = NewKey(path);
        switch (block)
        {
            case PdfHeading heading:
                if (heading.Level is < 1 or > 6)
                    throw Error("DEF004", "Heading levels must be between 1 and 6.", path);
                _headingPaths.Add(key, path);
                _flowText.Remove(heading, out var headingLines);
                var headingChildren = DrawText(key, heading.Text, box, _activeStyle.FontSize!.Value, path, paint,
                    headingLines, autoHeight, heading.BoundLabelLanguage);
                if (!string.IsNullOrWhiteSpace(heading.Text))
                    _bookmarks.Add(key, new PdfBookmark(string.Join(' ', heading.Text.Split((char[]?)null,
                        StringSplitOptions.RemoveEmptyEntries)), heading.Level, new PdfResolvedDestination(_page, key, box.X, box.Y)));
                return new PdfSemanticNode(key, "H" + heading.Level.ToString(CultureInfo.InvariantCulture), headingChildren);
            case PdfParagraph paragraph:
                return new PdfSemanticNode(key, "P", PlaceParagraph(key, paragraph, box, path, paint, autoHeight));
            case PdfSection section:
                if (section.Children.IsDefault)
                    throw Error("DEF001", "The section's children are missing.", path);
                return new PdfSemanticNode(key, "Sect", Place(section.Children, section.ReadingOrder, box, depth + 1, path, paint, links,
                    enclosingProtection: protection, sectionEdges: edges));
            case PdfRow row:
                return new PdfSemanticNode(key, "Sect", Place(RowPlacements(row, box.Width, box.X, box.Y, depth, path, edges), default, box,
                    depth + 1, path, paint, links, autoHeight: true, preserveEarlierText: true, enclosingProtection: protection, sectionEdges: edges));
            case PdfStack stack:
                return new PdfSemanticNode(key, "Sect", Place(MeasureStack(stack, box.Width, box.X, box.Y, depth, path, edges).Children, stack.ReadingOrder, box,
                    depth + 1, path, paint, links, autoHeight: true, preserveEarlierText: true, enclosingProtection: protection, sectionEdges: edges));
            case PdfList list:
                if (!Enum.IsDefined(list.Numbering))
                    throw Error("DEF010", "The list numbering scheme is unsupported.", path);
                return new PdfSemanticNode(key, "L", ListItems(list, box, path, paint, autoHeight), ListNumbering: list.Numbering);
            case PdfTable table:
                return new PdfSemanticNode(key, "Table", StyledTableRows(table, box, path, paint, protection, autoHeight, edges));
            case PdfFigure figure:
                if (string.IsNullOrWhiteSpace(figure.Alternative))
                    throw Error("DEF005", "A meaningful figure requires a text alternative.", path);
                var captionHeight = CaptionHeight(figure.Caption, _activeStyle, path);
                var graphic = box with { Height = box.Height - captionHeight };
                if (graphic.Height <= 0)
                    throw Overflow(path);
                paint.Add(new PdfSemanticPaint(key, Vector(figure.Path, graphic, path, autoHeight)));
                if (captionHeight == 0)
                    return new PdfSemanticNode(key, "Figure", [], Alternative: figure.Alternative);
                var caption = NewKey(path);
                DrawText(caption, figure.Caption!, box with { Y = box.Y + graphic.Height, Height = captionHeight },
                    _activeStyle.FontSize!.Value, path, paint);
                return new PdfSemanticNode(key, "Figure", [new PdfSemanticNode(caption, "Caption", [])], Alternative: figure.Alternative);
            case PdfImage image:
                return PlaceImage(key, image, box, path, paint);
            case PdfChart chart:
                return PlaceChart(key, chart, box, path, paint);
            case PdfArtifact artifact:
                paint.Add(new PdfArtifactPaint(Vector(artifact.Path, box, path, autoHeight)));
                return null;
            case PdfLink link:
                if (string.IsNullOrWhiteSpace(link.Text))
                    throw Error("DEF007", "A link requires visible text.", path);
                var linkKey = NewKey(path);
                _flowText.Remove(link, out var linkLines);
                var lineBounds = DrawLink(linkKey, link.Text, box, path, paint, linkLines);
                var destination = link.Destination;
                if (string.IsNullOrWhiteSpace(destination))
                    throw Error("DEF007", "A link destination is missing.", path);
                if (link.IsExternal)
                {
                    if (!Uri.TryCreate(destination, UriKind.Absolute, out var uri) ||
                        uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(uri.Host) ||
                        !string.IsNullOrEmpty(uri.UserInfo) || !destination.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        throw Error("DEF007", "An external link requires an absolute HTTPS address.", path);
                    try
                    {
                        destination = new UriBuilder(uri) { Host = uri.IdnHost }.Uri.AbsoluteUri;
                    }
                    catch (UriFormatException)
                    {
                        throw Error("DEF007", "The HTTPS address cannot be represented.", path);
                    }
                }
                links.Add(new PdfResolvedLink(linkKey, lineBounds, link.Text, destination, link.IsExternal, path));
                return new PdfSemanticNode(key, "P", [new PdfSemanticNode(linkKey, "Link", [])]);
            default:
                throw Error("DEF001", "The block kind is unsupported.", path);
        }
    }

    private ImmutableArray<PdfBox> DrawLink(int key, string text, PdfBox box, string path, ImmutableArray<PdfPaint>.Builder paint,
        ImmutableArray<ShapedLine> lines)
    {
        var size = _activeStyle.FontSize!.Value;
        var paintSize = PdfNumber.EmittedValue(size);
        var leading = Leading(_activeStyle);
        var (offset, thickness) = LinkUnderline(size, leading);
        var color = _activeStyle.TextColor!.Value;
        var bounds = ImmutableArray.CreateBuilder<PdfBox>();
        if (lines.IsDefault)
            lines = Shape(text, size, path);
        var pageTop = _pageHeight - PdfNumber.EmittedValue(_pageHeight);
        for (var row = 0; row < lines.Length; row++)
        {
            var line = lines[row];
            PaintLine(key, line, box, size, row, path, paint);
            var x = box.X + Alignment(_activeStyle, box.Width, line.Width);
            var top = box.Y + row * leading;
            var baseline = _pageHeight - PdfNumber.EmittedValue(_pageHeight - (top + size));
            var (start, width) = UnderlineSpan(line, box.X, box.Width, x);
            var inkLeft = double.PositiveInfinity;
            var inkRight = double.NegativeInfinity;
            var inkTop = double.PositiveInfinity;
            var inkBottom = double.NegativeInfinity;
            var hasVisibleInk = false;
            var hasBitmap = false;
            foreach (var glyph in line.Glyphs)
            {
                if (!string.IsNullOrWhiteSpace(glyph.Source))
                    hasBitmap |= glyph.Font.HasBitmapStrikes;
                if (glyph.Font.GlyphBounds(glyph.Index) is { } outline)
                {
                    var scale = paintSize / glyph.Font.UnitsPerEm;
                    var origin = PdfNumber.EmittedValue(x + glyph.X);
                    var glyphLeft = origin + outline.XMin * scale;
                    var glyphRight = origin + outline.XMax * scale;
                    var glyphTop = baseline - outline.YMax * scale;
                    var glyphBottom = baseline - outline.YMin * scale;
                    if (!IntersectsPage(glyphLeft, glyphTop, glyphRight, glyphBottom))
                        continue;
                    var clipped = glyphLeft < 0 || glyphRight > _pageWidth || glyphTop < pageTop || glyphBottom > _pageHeight;
                    if (clipped && !glyph.Font.GlyphMayIntersect(glyph.Index, -origin / scale,
                        (baseline - _pageHeight) / scale, (_pageWidth - origin) / scale, (baseline - pageTop) / scale))
                        continue;
                    hasVisibleInk = true;
                    inkLeft = Math.Min(inkLeft, glyphLeft);
                    inkRight = Math.Max(inkRight, glyphRight);
                    inkTop = Math.Min(inkTop, glyphTop);
                    inkBottom = Math.Max(inkBottom, glyphBottom);
                }
            }
            var hasAdvance = PdfNumber.EmittedValue(width) > 0;
            var y = top + size + offset;
            var underlineLeft = PdfNumber.EmittedValue(start);
            var underlineRight = underlineLeft + PdfNumber.EmittedValue(width);
            var underlineBottom = _pageHeight - PdfNumber.EmittedValue(_pageHeight - y - thickness);
            var underlineTop = underlineBottom - PdfNumber.EmittedValue(thickness);
            var hasUnderline = width > 0.0000005 && thickness > 0.0000005 &&
                IntersectsPage(underlineLeft, underlineTop, underlineRight, underlineBottom);
            if (!hasVisibleInk && !hasUnderline && !(hasAdvance && hasBitmap))
                continue;
            var hitStart = hasAdvance ? Math.Min(start, inkLeft) : inkLeft;
            var hitEnd = hasAdvance ? Math.Max(start + width, inkRight) : inkRight;
            var hitTop = hasAdvance ? Math.Min(top, inkTop) : inkTop;
            var hitBottom = hasAdvance ? Math.Max(top + leading, inkBottom) : inkBottom;
            if (hasUnderline)
            {
                hitStart = Math.Min(hitStart, underlineLeft);
                hitEnd = Math.Max(hitEnd, underlineRight);
                hitTop = Math.Min(hitTop, underlineTop);
                hitBottom = Math.Max(hitBottom, underlineBottom);
                paint.Add(new PdfArtifactPaint(new PdfRectanglePaint(start, y, width,
                    thickness, color.Red, color.Green, color.Blue)));
            }
            bounds.Add(new PdfBox(hitStart, hitTop, hitEnd - hitStart, hitBottom - hitTop));
        }
        if (bounds.Count == 0)
            throw Error("DEF007", "A link requires visible text or an underline on its page.", path);
        return bounds.ToImmutable();

        bool IntersectsPage(double left, double top, double right, double bottom)
            => Math.Min(_pageWidth, right) > Math.Max(0, left) &&
                Math.Min(_pageHeight, bottom) > Math.Max(pageTop, top);
    }

    private static (double Offset, double Thickness) LinkUnderline(double size, double leading)
    {
        var clearance = leading - size;
        var thickness = Math.Min(size * 0.06, clearance / 2);
        return (Math.Min(size * 0.1, clearance - thickness), thickness);
    }

    private static (double Start, double Width) UnderlineSpan(ShapedLine line, double boxX, double boxWidth, double lineX)
    {
        var left = line.Width;
        var right = 0.0;
        foreach (var glyph in line.Glyphs)
        {
            if (string.IsNullOrWhiteSpace(glyph.Source))
                continue;
            left = Math.Min(left, glyph.X);
            right = Math.Max(right, glyph.X + glyph.Advance);
        }
        var start = Math.Max(boxX, lineX + left);
        return (start, Math.Min(boxX + boxWidth, lineX + right) - start);
    }

    private IEnumerable<(string Text, string? Language)> EqualLanguageSegments(ImmutableArray<PdfRun> runs, string path)
    {
        string? language = null;
        string? first = null;
        StringBuilder? combined = null;
        foreach (var run in runs)
        {
            token.ThrowIfCancellationRequested();
            if (run?.Text is null || (run.Language is not null && !LanguageTag.IsWellFormed(run.Language)))
                throw Error("DEF009", "A text run or its language is invalid.", path);
            if (run.Text.Length == 0)
                continue;
            // A final CR can be consumed by an LF in the next language segment.
            var pendingLength = run.Text.Length - (run.Text[^1] == '\r' ? 1 : 0);
            var effective = string.Equals(_language, run.Language, StringComparison.OrdinalIgnoreCase) ? null : run.Language;
            if (first is not null && !string.Equals(language, effective, StringComparison.OrdinalIgnoreCase))
            {
                var length = combined?.Length ?? first.Length;
                var end = combined is null ? first[^1] : combined[length - 1];
                if (end == '\r' && run.Text[0] == '\n')
                    length--;
                if (length != 0)
                    yield return (CompleteSegment(length), language);
                first = null;
                combined = null;
            }
            if (first is null)
            {
                CheckSize(pendingLength);
                first = run.Text;
                language = effective;
                continue;
            }
            CheckSize((long)pendingLength + (combined?.Length ?? first.Length));
            combined ??= new StringBuilder(first);
            combined.Append(run.Text);
        }
        if (first is not null)
            yield return (CompleteSegment(combined?.Length ?? first.Length), language);

        string CompleteSegment(int length)
        {
            CheckSize(length);
            if (combined is not null)
                return combined.ToString(0, length);
            var segment = first!;
            return length == segment.Length ? segment : segment[..length];
        }

        void CheckSize(long codeUnits)
        {
            // Each supported glyph cluster or line break contains at most two UTF-16 code units.
            var breaks = Math.Max(TextShaper.DefaultMaxLines - 1, options.Limits.MaxOperations - _lines);
            var workLimit = 2L * (options.Limits.MaxOperations - _glyphs + (long)breaks);
            if (codeUnits > Math.Min(TextShaper.MaxTextCodeUnits, workLimit))
                throw PdfValidationException.Error("TXT005", PdfDiagnosticStage.Typography,
                    "Text exceeds the supported length for the configured shaping limits.", path);
        }
    }

    private ImmutableArray<PdfSemanticNode> ListItems(PdfList list, PdfBox box, string path,
        ImmutableArray<PdfPaint>.Builder paint, bool flowing)
    {
        if (list.Items.IsDefaultOrEmpty || box.Width <= 24)
            throw Error("DEF001", "A list has no items or adequate label space.", path);
        var items = ImmutableArray.CreateBuilder<PdfSemanticNode>();
        var leading = Leading(_activeStyle);
        var offset = new LayoutSum();
        _flowLists.Remove(list, out var measured);
        for (var index = 0; index < list.Items.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var item = list.Items[index];
            var height = ListItemHeight(item, leading, path);
            var y = box.Y + offset.Value;
            offset.Add(height);
            if (!Fits(offset.Value, box.Height))
                throw Overflow(path);
            var label = NewKey(path);
            var text = NewKey(path);
            var (labelLines, bodyLines) = measured.IsDefault ? (default, default) : measured[index];
            DrawText(label, item.Label, box with { Y = y, Width = 24, Height = height }, _activeStyle.FontSize!.Value,
                path, paint, labelLines, flowing);
            DrawText(text, item.Text, new PdfBox(box.X + 24, y, box.Width - 24, height), _activeStyle.FontSize!.Value,
                path, paint, bodyLines, flowing);
            items.Add(new PdfSemanticNode(NewKey(path), "LI",
                [new PdfSemanticNode(label, "Lbl", []), new PdfSemanticNode(NewKey(path), "LBody", [new PdfSemanticNode(text, "P", [])])]));
        }
        return items.ToImmutable();
    }

    private ImmutableArray<PdfSemanticNode> DrawText(int key, string text, PdfBox box, double size, string path,
        ImmutableArray<PdfPaint>.Builder paint, ImmutableArray<ShapedLine> lines = default, bool flowing = false,
        PdfHeadingLabelLanguage? label = null)
    {
        if (text is null)
            throw Error("DEF001", "A text value is missing.", path);
        if (label is not null)
        {
            if (label.Start < 0 || label.Length <= 0 || label.Start > text.Length - label.Length ||
                label.Language is null || !LanguageTag.IsWellFormed(label.Language))
                throw Error("DEF009", "A heading label range or its language is invalid.", path);
            if (!string.Equals(_language, label.Language, StringComparison.OrdinalIgnoreCase))
                return DrawLocalizedHeading(key, text, label, box, size, path, paint, lines, flowing);
        }
        if (lines.IsDefault)
            lines = Shape(text, size, path);
        for (var line = 0; line < lines.Length; line++)
        {
            var baseline = box.Y + line * Leading(_activeStyle) + size;
            var shaped = lines[line];
            var ink = GlyphInk(shaped.Glyphs, size);
            if (!InkFitsPage(baseline, ink.Top, ink.Bottom))
                throw Overflow(path);
            var x = TextX(ink.Left, ink.Right, box.X + Alignment(_activeStyle, box.Width, shaped.Width), size, path, flowing, glyphs: shaped.Glyphs);
            PaintLine(key, shaped, box, size, line, path, paint, x);
        }
        return [];
    }

    private ImmutableArray<PdfSemanticNode> DrawLocalizedHeading(int key, string text, PdfHeadingLabelLanguage label,
        PdfBox box, double size, string path, ImmutableArray<PdfPaint>.Builder paint, ImmutableArray<ShapedLine> lines,
        bool flowing)
    {
        if (lines.IsDefault)
            lines = Shape(text, size, path);
        var leading = Leading(_activeStyle);
        if (!Fits(lines.Length * leading, box.Height))
            throw Overflow(path);
        var labelEnd = label.Start + label.Length;
        ImmutableArray<string?> languages = [null, label.Language];
        var spans = new Dictionary<int, PdfSemanticNode>();
        var offset = 0;
        var order = 0;
        for (var row = 0; row < lines.Length; row++)
        {
            var line = lines[row];
            if (!Fits(line.Width, box.Width))
                throw Overflow(path);
            // A grapheme spanning the label boundary keeps the language of its base character.
            var glyphs = ImmutableArray.CreateBuilder<RunGlyph>(line.Glyphs.Length);
            foreach (var glyph in line.Glyphs)
            {
                glyphs.Add(new(glyph, offset >= label.Start && offset < labelEnd ? 1 : 0));
                offset += glyph.Source.Length;
            }
            if (row + 1 < lines.Length)
                offset += text[offset] == '\r' ? 2 : 1;
            var measured = CreateParagraphLine(glyphs.MoveToImmutable(), line.Width, PdfNumber.EmittedValue(size));
            PaintParagraphLine(key, measured, languages, box with { Y = box.Y + row * leading },
                _activeStyle, path, paint, spans, ref order, flowing);
        }
        return [.. spans.Values];
    }

    private ImmutableArray<ShapedLine> Shape(string text, double size, string path, PdfStyle? style = null,
        int maximumLines = TextShaper.DefaultMaxLines, bool continuesLine = false)
    {
        // The first shaped line of a continuation shares the line already counted for the previous segment.
        var existingLine = continuesLine ? 1 : 0;
        var remaining = options.Limits.MaxOperations - (_lines - existingLine);
        if (remaining <= 0)
            throw DrawingLimit(path);
        var lineLimit = Math.Min(remaining, maximumLines);
        try
        {
            var lines = TextShaper.Shape(text, fonts[(style ?? _activeStyle).Font!], size,
                options.Limits.MaxOperations - _glyphs, token, lineLimit);
            _glyphs += lines.Sum(line => line.Glyphs.Length);
            _lines += lines.Length - existingLine;
            return lines;
        }
        catch (PdfValidationException failure) when (failure.Diagnostic.Id == "TXT005" &&
            text.Length <= TextShaper.MaxTextCodeUnits &&
            (lineLimit < TextShaper.DefaultMaxLines || maximumLines > TextShaper.DefaultMaxLines))
        {
            throw remaining < maximumLines ? DrawingLimit(path) : Overflow(path);
        }
        catch (PdfValidationException failure)
        {
            throw PdfValidationException.Error(failure.Diagnostic.Id, failure.Diagnostic.Stage, failure.Diagnostic.Message, path);
        }
    }

    private void PaintLine(int key, ShapedLine line, PdfBox box, double size, int row, string path,
        ImmutableArray<PdfPaint>.Builder paint, double? x = null)
    {
        var leading = Leading(_activeStyle);
        if (!Fits(line.Width, box.Width) || !Fits((row + 1) * leading, box.Height))
            throw Overflow(path);
        if (!line.Glyphs.IsEmpty)
        {
            var color = _activeStyle.TextColor!.Value;
            paint.Add(new PdfSemanticPaint(key, new PdfTextPaint(line,
                x ?? box.X + Alignment(_activeStyle, box.Width, line.Width), box.Y + row * leading + size,
                size, color.Red, color.Green, color.Blue)));
        }
    }

    private static PdfTextPaint? AsText(PdfPaint paint) => paint switch
    {
        PdfSemanticPaint { Paint: PdfTextPaint semantic } => semantic,
        PdfArtifactPaint { Paint: PdfTextPaint artifact } => artifact,
        _ => null
    };

    private FlowInk InkBounds(PdfTextPaint text)
    {
        var baseline = PhysicalBaseline(text.Baseline);
        var size = PdfNumber.EmittedValue(text.Size);
        var bounds = FlowInk.Empty;
        foreach (var glyph in text.Text.Glyphs)
        {
            if (glyph.Font.GlyphBounds(glyph.Index) is not { } ink)
                continue;
            var scale = size / glyph.Font.UnitsPerEm;
            var x = PdfNumber.EmittedValue(text.X + glyph.X);
            bounds = bounds.Union(new(baseline - ink.YMax * scale, baseline - ink.YMin * scale,
                x + ink.XMin * scale, x + ink.XMax * scale));
        }
        return bounds;
    }

    private void CollectProtectedText(ImmutableArray<PdfPaint>.Builder paint, int start, int end, FlowInk rectangle,
        ImmutableArray<PdfProtectedText>.Builder destination)
    {
        for (var index = start; index < end; index++)
        {
            token.ThrowIfCancellationRequested();
            if (AsText(paint[index]) is not { } text)
                continue;
            var baseline = PhysicalBaseline(text.Baseline);
            var size = PdfNumber.EmittedValue(text.Size);
            ImmutableArray<ShapedGlyph>.Builder? glyphs = null;
            foreach (var glyph in text.Text.Glyphs)
            {
                token.ThrowIfCancellationRequested();
                if (glyph.Font.GlyphBounds(glyph.Index) is not { } ink)
                    continue;
                var scale = size / glyph.Font.UnitsPerEm;
                var x = PdfNumber.EmittedValue(text.X + glyph.X);
                if (Fits(x + ink.XMax * scale, rectangle.Left) || Fits(rectangle.Right, x + ink.XMin * scale) ||
                    Fits(baseline - ink.YMin * scale, rectangle.Top) || Fits(rectangle.Bottom, baseline - ink.YMax * scale))
                    continue;
                if (!GlyphCovers(glyph, rectangle, x, baseline, scale))
                    continue;
                ChargeMaskWork(1);
                (glyphs ??= ImmutableArray.CreateBuilder<ShapedGlyph>()).Add(glyph);
            }
            if (glyphs is not null)
            {
                var matching = text with { Text = text.Text with { Glyphs = glyphs.ToImmutable() } };
                destination.Add(new PdfProtectedText(text, matching, InterveningPaint(paint, index + 1, rectangle, matching, text)));
            }
        }
    }

    private ImmutableArray<PdfPaint> InterveningPaint(ImmutableArray<PdfPaint>.Builder paint, int start, FlowInk surface,
        PdfTextPaint text, PdfTextPaint source)
    {
        var glyph = InkBounds(text);
        var overlap = IntersectInk(glyph, surface);
        var occluders = ImmutableArray.CreateBuilder<PdfPaint>();
        for (var index = start; index < paint.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var content = paint[index] switch
            {
                PdfSemanticPaint semantic => semantic.Paint,
                PdfArtifactPaint artifact => artifact.Paint,
                var raw => raw
            };
            var bounds = content switch
            {
                PdfTextPaint run => InkBounds(run),
                PdfRectanglePaint rectangle when rectangle.Alpha == 0 || !rectangle.ProtectedText.IsDefaultOrEmpty &&
                    rectangle.ProtectedText.Any(earlier => ReferenceEquals(earlier.Source, source)) => FlowInk.Empty,
                PdfRectanglePaint rectangle => EmittedRectangleInk(rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height),
                PdfPathPaint path when VectorMayCover(path, overlap, text) => overlap,
                PdfPathPaint => FlowInk.Empty,
                PdfImagePaint image => EmittedRectangleInk(image.Fitted.X, image.Fitted.Y, image.Fitted.Width, image.Fitted.Height),
                _ => new FlowInk(double.NegativeInfinity, double.PositiveInfinity, double.NegativeInfinity, double.PositiveInfinity)
            };
            if (SeparateInk(bounds, overlap))
                continue;
            ChargeMaskWork(1);
            occluders.Add(content);
        }
        return occluders.ToImmutable();
    }

    private static bool SeparateInk(FlowInk first, FlowInk second) =>
        Fits(first.Right, second.Left) || Fits(second.Right, first.Left) ||
        Fits(first.Bottom, second.Top) || Fits(second.Bottom, first.Top);

    private static FlowInk IntersectInk(FlowInk first, FlowInk second) =>
        new(Math.Max(first.Top, second.Top), Math.Min(first.Bottom, second.Bottom),
            Math.Max(first.Left, second.Left), Math.Min(first.Right, second.Right));

    private static bool GlyphCovers(ShapedGlyph glyph, FlowInk ink, double x, double baseline, double scale) =>
        glyph.Font.GlyphMayIntersect(glyph.Index, (ink.Left - x) / scale, (baseline - ink.Bottom) / scale,
            (ink.Right - x) / scale, (baseline - ink.Top) / scale);

    private void ChargeMaskWork(long count)
    {
        if (count > options.Limits.MaxOperations - _maskWork)
            throw PdfValidationException.Error("LAY003", PdfDiagnosticStage.Layout,
                "The document exceeds the configured drawing operation limit.");
        _maskWork += count;
    }

    private void RememberEarlierText(ImmutableArray<PdfPaint>.Builder paint, int start, ref int precedingStart, ref double precedingBottom)
    {
        for (var index = start; index < paint.Count; index++)
            if (AsText(paint[index]) is { } text)
            {
                var bottom = InkBounds(text).Bottom;
                if (precedingStart < 0 && double.IsFinite(bottom))
                    precedingStart = index;
                precedingBottom = Math.Max(precedingBottom, bottom);
            }
    }

    private static (double Top, double Bottom, double Left, double Right) GlyphInk(ImmutableArray<ShapedGlyph> glyphs, double size)
    {
        var top = double.PositiveInfinity;
        var bottom = double.NegativeInfinity;
        var left = double.PositiveInfinity;
        var right = double.NegativeInfinity;
        var inkSize = PdfNumber.EmittedValue(size);
        foreach (var glyph in glyphs)
        {
            if (glyph.Font.GlyphBounds(glyph.Index) is not { } ink)
                continue;
            var scale = inkSize / glyph.Font.UnitsPerEm;
            top = Math.Min(top, -ink.YMax * scale);
            bottom = Math.Max(bottom, -ink.YMin * scale);
            left = Math.Min(left, glyph.X + ink.XMin * scale);
            right = Math.Max(right, glyph.X + ink.XMax * scale);
        }
        return (top, bottom, left, right);
    }

    private PdfPathPaint Vector(PdfVectorPath path, PdfBox box, string location, bool autoHeight)
    {
        if (path is null || path.Steps.IsDefaultOrEmpty || box.Height <= 0)
            throw Error("DEF001", "A vector drawing or its bounds are missing.", location);
        _vectorTerms += path.Steps.Length + (path.Dashes.IsDefault ? 0L : path.Dashes.Length);
        if (_vectorTerms > options.Limits.MaxVectorTerms)
            throw PdfValidationException.Error("VEC002", PdfDiagnosticStage.Layout,
                "The document exceeds the configured vector path limit.", location);
        var boundedByClip = path.Transform.HasValue || path.Clip.HasValue;
        var commands = ImmutableArray.CreateBuilder<PathStep>(path.Steps.Length);
        foreach (var step in path.Steps)
        {
            if (!Enum.IsDefined(step.Operator))
                throw Error("DEF001", "The vector drawing contains an unknown operator.", location);
            if ((step.Operator != PdfVectorOperator.Close && !ContainsPoint(step.X, step.Y)) ||
                step.Operator == PdfVectorOperator.Cubic && (!ContainsPoint(step.X2, step.Y2) || !ContainsPoint(step.X3, step.Y3)))
                throw Overflow(location);
            commands.Add(new PathStep((PathStepKind)step.Operator, step.X, step.Y, step.X2, step.Y2, step.X3, step.Y3));
        }
        var matrix = path.Transform ?? PdfTransform.Identity;
        // Compose the same operand values used for the measured height and the placement clip.
        var paintMatrix = autoHeight
            ? new PaintMatrix(matrix.A, matrix.B, matrix.C, matrix.D,
                PdfNumber.EmittedValue(box.X) + PdfNumber.EmittedValue(matrix.X),
                PdfNumber.EmittedValue(box.Y) + PdfNumber.EmittedValue(matrix.Y))
            : new PaintMatrix(matrix.A, matrix.B, matrix.C, matrix.D, box.X + matrix.X, box.Y + matrix.Y);
        var localClip = path.Clip is { } clip ? new PaintBounds(clip.X, clip.Y, clip.Width, clip.Height) : (PaintBounds?)null;
        var placementClip = boundedByClip ? new PaintBounds(box.X, box.Y, box.Width, box.Height) : (PaintBounds?)null;
        if (!boundedByClip)
            localClip = new PaintBounds(0, 0, box.Width, box.Height);
        return new PdfPathPaint(commands.MoveToImmutable(), path.Fill?.Paint, path.Stroke?.Paint, path.StrokeWidth, path.Dashes,
            path.Opacity, paintMatrix, localClip, placementClip);

        bool ContainsPoint(double x, double y) => Math.Abs(x) <= PdfReal.MaxMagnitude && Math.Abs(y) <= PdfReal.MaxMagnitude &&
            (boundedByClip || x >= 0 && y >= 0 && Fits(x, box.Width) &&
                (autoHeight || Fits(y, box.Height)));
    }

    private int NewKey(string path)
    {
        if (_nextKey == int.MaxValue || _nextKey > options.Limits.MaxOperations)
            throw Error("DEF008", "The document exceeds its configured element limit.", path);
        return _nextKey++;
    }

    private void CheckHeadingOrder(ImmutableArray<PdfSemanticNode> children)
    {
        var previousLevel = 0;
        Visit(children);

        void Visit(ImmutableArray<PdfSemanticNode> siblings)
        {
            foreach (var child in siblings)
            {
                token.ThrowIfCancellationRequested();
                if (_headingPaths.TryGetValue(child.Key, out var path))
                {
                    var level = child.Role[1] - '0';
                    if (level > previousLevel + 1)
                        throw Error("DEF004", "PDF 1.7 headings must start at level 1 and may not skip a level in reading order.", path);
                    previousLevel = level;
                }
                Visit(child.Children);
            }
        }
    }

    private static PdfBox InFrame(PdfBox box, PdfBox frame, string path)
    {
        if (!double.IsFinite(box.X) || !double.IsFinite(box.Y) || !double.IsFinite(box.Width) || !double.IsFinite(box.Height) ||
            box.X < 0 || box.Y < 0 || box.Width <= 0 || box.Height <= 0 ||
            !Fits(box.X + box.Width, frame.Width) || !Fits(box.Y + box.Height, frame.Height))
            throw Overflow(path);
        return box with { X = box.X + frame.X, Y = box.Y + frame.Y };
    }

    private static PdfBox AtOrigin(PdfBox box, TableEdges edges) => box with
    {
        X = edges.XOrigin?.Value ?? box.X,
        Y = edges.YOrigin?.Value ?? box.Y
    };

    private static PdfValidationException Overflow(string path)
        => PdfValidationException.Error("LAY005", PdfDiagnosticStage.Layout, "The content does not fit its containing box.", path);

    // Intermediate sums can differ by a few ULPs before operands are rounded to six places.
    private const double LayoutTolerance = 1e-10;

    private static bool Fits(double required, double available) => required <= available + LayoutTolerance;

    private static PdfValidationException DrawingLimit(string path)
        => PdfValidationException.Error("LAY003", PdfDiagnosticStage.Layout, "The document exceeds the configured layout work limit.", path);

    private static PdfValidationException Error(string id, string message, string path)
        => PdfValidationException.Error(id, PdfDiagnosticStage.Definition, message, path);
}
