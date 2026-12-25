using System.Collections.Immutable;
using System.Globalization;

namespace PdfBuildEngine;

internal sealed partial class PdfFixedLayout
{
    private sealed class FlowPage(PdfPageSize size, ImmutableArray<PdfPaint>.Builder paint,
        ImmutableArray<PdfResolvedLink>.Builder links)
    {
        private LayoutSum _position;
        internal PdfPageSize Size { get; } = size;
        internal ImmutableArray<PdfPaint>.Builder Paint { get; set; } = paint;
        internal ImmutableArray<PdfResolvedLink>.Builder Links { get; set; } = links;
        internal PdfBox Body { get; set; }
        internal double Y => _position.Value;
        internal double Remaining => Body.Y + Body.Height - Y;
        internal bool HasFixedPaint { get; set; } = paint.Count != 0;
        internal bool CanAdvance => Y != Body.Y || HasFixedPaint;

        internal void StartBody()
        {
            _position = default;
            _position.Add(Body.Y);
        }

        internal void Advance(double height) => _position.Add(height);

        internal double EndAfter(double height, double shift = 0)
        {
            var next = _position;
            if (shift != 0)
                next.Add(shift);
            next.Add(height);
            return next.Value;
        }
    }

    private void Flow(PdfPageFlow source, PdfPageSize size, string path, ImmutableArray<PdfSemanticNode>.Builder semantics,
        ImmutableArray<PdfPaint>.Builder paint, ImmutableArray<PdfResolvedLink>.Builder links)
    {
        if (source.Content.IsDefault || !PdfStyles.ValidInsets(source.Margins))
            throw Error("DEF001", "A flowing page requires complete content and nonnegative margins.", path);
        var page = new FlowPage(size, paint, links);
        var maximumBodyHeight = size.Height.Points - (source.Margins.Top + source.Margins.Bottom);
        var changingDecorations = source.Header?.Contains("{page}", StringComparison.Ordinal) == true ||
            source.Footer?.Contains("{page}", StringComparison.Ordinal) == true;
        (double Y, double Height, double PaintHeight, double PaintTop)? nextBody = null;
        var bodyInkLimit = PdfNumber.EmittedValue(_pageHeight);
        var bodyInkTop = 0.0;
        var precedingTextBottom = 0.0;
        var precedingTextPaintStart = 0;
        var precedingSurfaces = new List<FlowSurface>();
        var precedingSurfaceIndices = new Dictionary<(double Left, double Width), int>();
        var precedingSurfaceBottom = double.NegativeInfinity;
        (ImmutableArray<ParagraphLine> Lines, PdfStyle Style) footer = default;
        PdfBox footerBox = default;
        SetBody();
        var keepThrough = -1;
        for (var index = 0; index < source.Content.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var position = FormattableString.Invariant($"{path}.flow[{index}]");
            var block = source.Content[index];
            Claim(block, position);
            if (block is PdfPageBreak)
            {
                NextPage();
                continue;
            }
            var style = Style(block, position);
            if (block is PdfParagraph paragraph)
            {
                FlowParagraph(paragraph, style, position, index > 0 && source.Content[index - 1] is PdfHeading);
                continue;
            }
            if (block is PdfTable table)
            {
                FlowTable(table, style, position);
                continue;
            }
            var fragment = MeasureFragment(block, style, page.Body.Width, page.Body.X, page.Y, position, 1);
            if (block is PdfHeading && index > keepThrough)
            {
                var nextIndex = index + 1;
                var need = fragment;
                while (nextIndex < source.Content.Length && source.Content[nextIndex] is PdfHeading nextHeading)
                {
                    token.ThrowIfCancellationRequested();
                    var nextPosition = FormattableString.Invariant($"{path}.flow[{nextIndex}]");
                    var headingStyle = Style(nextHeading, nextPosition);
                    var headingFragment = MeasureFragment(nextHeading, headingStyle, page.Body.Width, page.Body.X, page.Y + need.Height, nextPosition, 1);
                    need = FollowedBy(need, headingFragment, page.Body.X, page.Y);
                    nextIndex++;
                    if (!Fits(need.Height, maximumBodyHeight))
                        break;
                }
                keepThrough = nextIndex - 1;
                var follower = nextIndex < source.Content.Length && source.Content[nextIndex] is not PdfPageBreak and not PdfHeading
                    ? source.Content[nextIndex] : null;
                var followerPosition = FormattableString.Invariant($"{path}.flow[{nextIndex}]");
                if (preferParagraphFragments && follower is PdfParagraph && !KeptFitsHere(preferred: true) &&
                    page.CanAdvance && KeptFitsNext(preferred: true))
                {
                    UsedParagraphPreference = true;
                    NextPage();
                }
                if (!KeptFitsHere(preferred: false))
                {
                    if (!page.CanAdvance)
                        throw Overflow(position);
                    NextPage();
                    if (!KeptFitsHere(preferred: false))
                        throw Overflow(position);
                }

                bool KeptFitsHere(bool preferred) => FitsMeasuredOrigin(
                    y => KeptFragment(y, preferred), InkShift, page.Y, page.Remaining, bodyInkTop, bodyInkLimit, out _, out _);

                bool KeptFitsNext(bool preferred)
                {
                    var next = NextBody();
                    var top = next.Y + next.PaintTop;
                    return next.Height > 0 && FitsMeasuredOrigin(y => KeptFragment(y, preferred),
                        measured => FragmentTopShift(measured, next.Y, top),
                        next.Y, next.Height, top, next.Y + next.PaintHeight, out _, out _);
                }

                FlowFragment KeptFragment(double y, bool preferred)
                {
                    var chain = fragment;
                    for (var member = index + 1; member < nextIndex; member++)
                    {
                        var heading = source.Content[member];
                        var location = FormattableString.Invariant($"{path}.flow[{member}]");
                        var part = MeasureFragment(heading, Style(heading, location), page.Body.Width, page.Body.X,
                            y + chain.Height, location, 1);
                        chain = FollowedBy(chain, part, page.Body.X, y);
                    }
                    if (follower is null)
                        return chain;
                    return FollowedBy(chain, At(y + chain.Height), page.Body.X, y, PositionedGroup(follower) ? At : null);

                    FlowFragment At(double origin)
                    {
                        var first = FirstFragment(follower, Style(follower, followerPosition), page.Body.Width, maximumBodyHeight,
                            page.Body.X, origin, followerPosition);
                        return preferred ? first.Preferred : first.Minimum;
                    }
                }
            }
            double shift;
            if (PositionedGroup(block))
            {
                var placed = PositionGroup(block, style, position, out fragment, out shift);
                if (!placed && page.CanAdvance)
                {
                    NextPage();
                    placed = PositionGroup(block, style, position, out fragment, out shift);
                }
                if (!placed)
                    throw Overflow(position);
            }
            else
                shift = EnsureFragment(fragment, position);
            var height = fragment.Height;
            var box = new PdfBox(page.Body.X, page.Y + shift, page.Body.Width, height);
            var paintStart = page.Paint.Count;
            var protection = precedingTextPaintStart < 0 || Fits(precedingTextBottom + 2 * PdfOperand, box.Y)
                ? null : new TableInkProtection(this, page.Paint, precedingTextPaintStart);
            var edges = FlowGroupEdges(block, position, box.Y, height, shift);
            var tag = PlaceClaimed(block, box, 1, position, page.Paint, page.Links, autoHeight: true,
                protection: protection, edges: edges);
            RememberEarlierText(page.Paint, paintStart, ref precedingTextPaintStart, ref precedingTextBottom);
            precedingTextBottom = Math.Max(precedingTextBottom, FragmentEmittedBottom(fragment, box.Y));
            if (!fragment.Surfaces.IsDefaultOrEmpty)
                foreach (var surface in fragment.Surfaces)
                    RememberSurface(surface.Translate(0, box.Y));
            if (tag is not null)
                semantics.Add(tag);
            page.Advance(height + shift);
        }
        FinishFlowPage();

        void FinishFlowPage()
        {
            PaintDecoration(footer, footerBox, "Footer");
            FinishPage(page.Size, page.Paint, page.Links);
        }

        void NextPage()
        {
            FinishFlowPage();
            page.Paint = ImmutableArray.CreateBuilder<PdfPaint>();
            page.Links = ImmutableArray.CreateBuilder<PdfResolvedLink>();
            page.HasFixedPaint = false;
            SetBody();
        }

        void SetBody()
        {
            if (_page >= options.Limits.MaxPages)
                throw PdfValidationException.Error("LAY002", PdfDiagnosticStage.Layout, "The configured page limit was exceeded.", path);
            token.ThrowIfCancellationRequested();
            var full = size.Frame(path);
            var inner = Inset(full, source.Margins, path, allowEmpty: true);
            var header = Decoration(source.Header, "Header", inner.Width, _page);
            footer = Decoration(source.Footer, "Footer", inner.Width, _page);
            var headerHeight = header.Lines.Length * Leading(header.Style);
            var footerHeight = footer.Lines.Length * Leading(footer.Style);
            var headerPlace = PositionDecoration(header, inner.Y, "header");
            var footerStart = inner.Y + inner.Height - footerHeight;
            var footerPlace = PositionDecoration(footer, footerStart, "footer");
            bodyInkTop = Math.Max(0, headerPlace.Bottom);
            bodyInkLimit = Math.Min(PdfNumber.EmittedValue(_pageHeight), footerPlace.Top);
            var start = inner.Y + headerHeight;
            if (!Fits(start, footerStart) || !Fits(bodyInkTop, bodyInkLimit))
                throw Overflow(path);
            var headerStart = page.Paint.Count;
            precedingTextPaintStart = -1;
            precedingTextBottom = headerPlace.Bottom;
            precedingSurfaces.Clear();
            precedingSurfaceIndices.Clear();
            precedingSurfaceBottom = double.NegativeInfinity;
            PaintDecoration(header, inner with { Y = headerPlace.Position }, "Header");
            RememberEarlierText(page.Paint, headerStart, ref precedingTextPaintStart, ref precedingTextBottom);
            footerBox = inner with { Y = footerPlace.Position };
            page.Body = new PdfBox(inner.X, start, inner.Width, Math.Max(0, footerStart - start));
            page.StartBody();
            nextBody = null;
        }

        bool FitsNextBody(FlowFragment fragment)
        {
            var next = NextBody();
            var top = next.Y + next.PaintTop;
            var shift = FragmentTopShift(fragment, next.Y, top);
            return Fits(fragment.Height + shift, next.Height)
                && FragmentFitsBody(fragment, next.Y + shift, next.Y + next.PaintTop, next.Y + next.PaintHeight);
        }

        (double Y, double Height, double PaintHeight, double PaintTop) NextBody()
        {
            if (_page + 1 >= options.Limits.MaxPages)
                return default;
            if (!changingDecorations)
                return (page.Body.Y, page.Body.Height, bodyInkLimit - page.Body.Y, bodyInkTop - page.Body.Y);
            if (nextBody is { } measured)
                return measured;

            // The next folio can wrap differently. Probe it once without charging a page that
            // may never be created or double-counting decoration text when it is created.
            var (glyphs, lines, runs) = (_glyphs, _lines, _runs);
            try
            {
                var header = Decoration(source.Header, "Header", page.Body.Width, _page + 1);
                var nextFooter = Decoration(source.Footer, "Footer", page.Body.Width, _page + 1);
                var headerHeight = header.Lines.Length * Leading(header.Style);
                var footerHeight = nextFooter.Lines.Length * Leading(nextFooter.Style);
                var footerTop = _pageHeight - source.Margins.Bottom - footerHeight;
                var headerPlace = PositionDecoration(header, source.Margins.Top, "header");
                var footerPlace = PositionDecoration(nextFooter, footerTop, "footer");
                var paintTop = Math.Max(0, headerPlace.Bottom);
                var top = source.Margins.Top + headerHeight;
                var paintBottom = Math.Min(PdfNumber.EmittedValue(_pageHeight), footerPlace.Top);
                nextBody = (top, footerTop - top, paintBottom - top, paintTop - top);
            }
            catch (PdfValidationException)
            {
                nextBody = (0, 0, 0, 0);
            }
            finally
            {
                (_glyphs, _lines, _runs) = (glyphs, lines, runs);
            }
            return nextBody.Value;
        }

        (double Position, double Top, double Bottom) PositionDecoration(
            (ImmutableArray<ParagraphLine> Lines, PdfStyle Style) decoration, double nominal, string kind)
        {
            var (lines, style) = decoration;
            var ink = ParagraphInk(lines, 0, lines.Length, style);
            var earliest = -ink.Top;
            var latest = PdfNumber.EmittedValue(_pageHeight) - ink.Bottom;
            if (!Fits(earliest, latest))
                throw Overflow(path + "." + kind);
            var position = Math.Max(earliest, Math.Min(nominal, latest));
            if (TryMeasure(position, out var top, out var bottom))
                return (position, top, bottom);

            var leading = Leading(style);
            var fontSize = style.FontSize!.Value;
            var pageHeight = PdfNumber.EmittedValue(_pageHeight);
            earliest = double.NegativeInfinity;
            latest = double.PositiveInfinity;
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index];
                var offset = index * leading + fontSize;
                var first = Math.Ceiling((line.InkBottom - LayoutTolerance) / PdfOperand) * PdfOperand;
                var last = Math.Floor((pageHeight + line.InkTop + LayoutTolerance) / PdfOperand) * PdfOperand;
                earliest = Math.Max(earliest, _pageHeight - last - offset - PdfOperand / 2);
                latest = Math.Min(latest, _pageHeight - first - offset + PdfOperand / 2);
            }
            if (Fits(earliest, latest))
            {
                // Move inside the rounding interval and then check the actual operands, including ties.
                var inset = Math.Min(LayoutTolerance, Math.Max(0, (latest - earliest) / 2));
                position = Math.Max(earliest + inset, Math.Min(nominal, latest - inset));
                if (TryMeasure(position, out top, out bottom))
                    return (position, top, bottom);
            }
            throw Overflow(path + "." + kind);

            bool TryMeasure(double candidate, out double top, out double bottom)
            {
                var pageHeight = PdfNumber.EmittedValue(_pageHeight);
                top = double.PositiveInfinity;
                bottom = double.NegativeInfinity;
                for (var index = 0; index < lines.Length; index++)
                {
                    var line = lines[index];
                    if (double.IsPositiveInfinity(line.InkTop))
                        continue;
                    var baseline = PdfBaseline(candidate + index * Leading(style) + style.FontSize!.Value);
                    var y = pageHeight - baseline;
                    top = Math.Min(top, y + line.InkTop);
                    bottom = Math.Max(bottom, y + line.InkBottom);
                }
                return Fits(0, top) && Fits(bottom, pageHeight);
            }
        }

        void PaintDecoration((ImmutableArray<ParagraphLine> Lines, PdfStyle Style) decoration, PdfBox box, string kind)
        {
            var color = decoration.Style.TextColor!.Value;
            var fontSize = decoration.Style.FontSize!.Value;
            var leading = Leading(decoration.Style);
            for (var index = 0; index < decoration.Lines.Length; index++)
            {
                var line = decoration.Lines[index];
                var baseline = box.Y + index * leading + fontSize;
                if (!line.Glyphs.IsEmpty)
                {
                    if (!InkFitsPage(baseline, line.InkTop, line.InkBottom))
                        throw Overflow(path + "." + kind.ToLowerInvariant());
                    page.Paint.Add(new PdfArtifactPaint(new PdfTextPaint(
                        new ShapedLine(line.Glyphs.Select(g => g.Glyph).ToImmutableArray(), line.Width),
                        TextX(line.InkLeft, line.InkRight, box.X + Alignment(decoration.Style, box.Width, line.Width), fontSize,
                            path + "." + kind.ToLowerInvariant(), flowing: true, run: line.Glyphs),
                        baseline, fontSize,
                        color.Red, color.Green, color.Blue), kind));
                }
            }
        }

        (ImmutableArray<ParagraphLine> Lines, PdfStyle Style) Decoration(string? template, string kind, double width,
            int pageIndex)
        {
            var style = PdfStyles.Resolve(_font, options, _theme, kind, null, path);
            if (string.IsNullOrEmpty(template))
                return ([], style);
            var text = template.Replace("{page}", (pageIndex + 1).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{pages}", pageCountHint.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
            var definition = new PdfParagraph("_", text);
            var location = path + (kind == "Header" ? ".header" : ".footer");
            return (MeasureParagraph(definition, style, width, location, true, TextShaper.DefaultMaxLines).Lines, style);
        }

        bool FitsBody(double height, double ink) => Fits(height, page.Remaining) && Fits(ink, bodyInkLimit - page.Y);

        double InkShift(FlowFragment fragment)
        {
            var top = page.Y + fragment.InkTop;
            var shift = FragmentTopShift(fragment, page.Y, Math.Max(bodyInkTop, precedingTextBottom));
            if (!Fits(precedingSurfaceBottom + PdfOperand, top))
                shift = Math.Max(shift, SurfaceShift(precedingSurfaces, fragment, page.Y, page.Body.X, 0));
            return shift;
        }

        bool PositionGroup(PdfBlock block, PdfStyle style, string position, out FlowFragment fragment, out double shift)
        {
            return FitsMeasuredOrigin(Measure, InkShift, page.Y, page.Remaining, bodyInkTop, bodyInkLimit, out fragment, out shift);

            FlowFragment Measure(double y)
            {
                var measured = MeasureFragment(block, style, page.Body.Width, page.Body.X, y, position, 1);
                var edges = FlowGroupEdges(block, position, y, measured.Height, y - page.Y);
                return edges == default ? measured
                    : FlowBlockFragment(block, style, page.Body.Width, measured.Height, page.Body.X, y, position, 1, edges);
            }
        }

        TableEdges FlowGroupEdges(PdfBlock block, string position, double y, double height, double shift)
        {
            var bottom = page.EndAfter(height + shift);
            return TableRowEdge(y + height) != TableRowEdge(bottom) && RequiredPaintColumns(block, position) > 0
                ? new TableEdges(Bottom: bottom) : default;
        }

        bool FitsMeasuredOrigin(Func<double, FlowFragment> measure, Func<FlowFragment, double> clearance, double y, double height,
            double top, double bottom, out FlowFragment fragment, out double shift)
        {
            shift = 0;
            fragment = measure(y);
            // Moving a container can change the emitted positions of its own children.
            for (var attempt = 0; attempt < 4; attempt++)
            {
                var required = clearance(fragment);
                if (Fits(required, shift))
                    return fragment.Height > 0 && Fits(fragment.Height + shift, height)
                        && FragmentFitsBody(fragment, y + shift, top, bottom);
                shift = required;
                fragment = measure(y + shift);
            }
            return false;
        }

        bool FitsFragment(FlowFragment fragment)
        {
            var shift = InkShift(fragment);
            return Fits(fragment.Height + shift, page.Remaining)
                && FragmentFitsBody(fragment, page.Y + shift, bodyInkTop, bodyInkLimit);
        }

        bool FragmentFitsBody(FlowFragment fragment, double y, double top, double bottom)
        {
            if (!Fits(PhysicalBaseline(y + fragment.SurfaceBottom), bottom))
                return false;
            if (fragment.InkParts.IsDefaultOrEmpty)
                return Fits(top, y + fragment.InkTop) && Fits(y + fragment.InkBottom, bottom);
            if (y + fragment.InkTop >= top + PdfOperand && y + fragment.InkBottom <= bottom - PdfOperand)
                return true;
            foreach (var part in fragment.InkParts)
            {
                var fits = part.Run.IsDefaultOrEmpty && part.Glyphs.IsDefaultOrEmpty
                    ? Fits(y + part.Bounds.Bottom, bottom)
                    : InkFitsBetween(y + part.Baseline, part.Bounds.Top - part.Baseline, part.Bounds.Bottom - part.Baseline, top, bottom);
                if (!fits)
                    return false;
            }
            return true;
        }

        double EnsureFragment(FlowFragment fragment, string position)
        {
            if (!FitsFragment(fragment) && page.CanAdvance)
                NextPage();
            if (!(fragment.Height > 0) || !FitsFragment(fragment))
                throw Overflow(position);
            return InkShift(fragment);
        }

        void RememberSurface(FlowSurface surface)
        {
            precedingSurfaceBottom = Math.Max(precedingSurfaceBottom, surface.Bottom);
            var x = (surface.Left, surface.Width);
            if (precedingSurfaceIndices.TryGetValue(x, out var index))
            {
                var previous = precedingSurfaces[index];
                if (EmittedRectangleInk(0, surface.Top, surface.Width, surface.Height).Bottom >
                    EmittedRectangleInk(0, previous.Top, previous.Width, previous.Height).Bottom)
                    precedingSurfaces[index] = surface;
            }
            else
            {
                precedingSurfaceIndices.Add(x, precedingSurfaces.Count);
                precedingSurfaces.Add(surface);
            }
        }

        void EnsureSpace(double height, string position, double ink = double.NegativeInfinity)
        {
            if (!FitsBody(height, ink) && page.CanAdvance)
                NextPage();
            if (!(height > 0) || !FitsBody(height, ink))
                throw Overflow(position);
        }

        void FlowParagraph(PdfParagraph paragraph, PdfStyle style, string position, bool followsHeading)
        {
            var key = NewKey(position);
            var insets = style.Padding!.Value;
            var width = page.Body.Width - (insets.Left + insets.Right);
            if (width <= 0)
                throw Overflow(position);
            var content = GetParagraph(paragraph, style, width, position);
            var leading = Leading(style);
            var padding = insets.Top + insets.Bottom;
            var spans = new Dictionary<int, PdfSemanticNode>();
            var order = 0;
            var cursor = 0;
            while (cursor < content.Lines.Length)
            {
                token.ThrowIfCancellationRequested();
                EnsureSpace(leading + padding, position);
                var remainingLines = content.Lines.Length - cursor;
                var count = Capacity(page.Remaining);
                if (count < 1 && page.CanAdvance)
                {
                    NextPage();
                    count = Capacity(page.Remaining);
                }
                var preferred = PreferredParagraphFragment(remainingLines);
                if (preferParagraphFragments && count < preferred && !(cursor == 0 && followsHeading) && page.CanAdvance &&
                    FitsNext(cursor, preferred))
                {
                    UsedParagraphPreference = true;
                    NextPage();
                    count = Capacity(page.Remaining);
                }
                if (count < 1)
                {
                    token.ThrowIfCancellationRequested();
                    throw Overflow(position);
                }
                if (preferParagraphFragments && remainingLines - count == 1 && count > 2 &&
                    FitsNext(cursor + count - 1, 2))
                {
                    UsedParagraphPreference = true;
                    count--;
                }
                var fragment = ParagraphFragment(content.Lines, cursor, count, style, width, page.Body.X, position);
                var shift = InkShift(fragment);
                var height = fragment.Height + shift;
                var bounds = new PdfBox(page.Body.X, page.Y, page.Body.Width, height);
                Track(paragraph, bounds, style, page.Paint.Count);
                if (cursor == 0)
                    _destinations.Add(paragraph.Id, new PdfResolvedDestination(_page, key, bounds.X, bounds.Y));
                var inner = Inset(bounds, insets, position);
                inner = inner with { Y = inner.Y + shift };
                var paintStart = page.Paint.Count;
                for (var line = 0; line < count; line++)
                {
                    token.ThrowIfCancellationRequested();
                    PaintParagraphLine(key, content.Lines[cursor++], content.Languages, inner with { Y = inner.Y + line * leading },
                        style, position, page.Paint, spans, ref order, flowing: true);
                }
                RememberEarlierText(page.Paint, paintStart, ref precedingTextPaintStart, ref precedingTextBottom);
                page.Advance(height);

                int Capacity(double height)
                {
                    var possible = (int)Math.Min(remainingLines, Math.Floor((height - padding + LayoutTolerance) / leading));
                    var ink = FlowInk.Empty;
                    var surfaceShift = 0.0;
                    var topShift = 0.0;
                    var previousShift = 0.0;
                    for (var index = 0; index < possible; index++)
                    {
                        token.ThrowIfCancellationRequested();
                        var line = content.Lines[cursor + index];
                        var baseline = index * leading + style.FontSize!.Value;
                        var part = ParagraphInkPart(line, style, width, page.Body.X, insets.Left, baseline, position).Translate(0, insets.Top);
                        var previousBottom = ink.Bottom;
                        ink = ink.Union(part.Bounds);
                        if (!Fits(precedingSurfaceBottom + PdfOperand, page.Y + part.Bounds.Top))
                            surfaceShift = Math.Max(surfaceShift, SurfacePartShift(precedingSurfaces, part, page.Y, page.Body.X, 0));
                        topShift = Math.Max(topShift, ShiftToClearInkTop(page.Y + part.Baseline, line.InkTop,
                            Math.Max(bodyInkTop, precedingTextBottom)));
                        var shift = Math.Max(topShift, surfaceShift);
                        var fragmentHeight = (index + 1) * leading + insets.Top + insets.Bottom;
                        if (!Fits(fragmentHeight + shift, page.Remaining))
                            return index;
                        var y = (page.Y + insets.Top) + shift;
                        if (!FitsLine(index, y))
                            return index;
                        if (shift > previousShift && page.Y + shift + previousBottom >= bodyInkLimit - PdfOperand)
                            for (var earlier = 0; earlier < index; earlier++)
                                if (!FitsLine(earlier, y))
                                    return index;
                        previousShift = shift;
                    }
                    return Math.Max(0, possible);

                    bool FitsLine(int index, double y)
                    {
                        var line = content.Lines[cursor + index];
                        return InkFitsBetween(y + index * leading + style.FontSize!.Value, line.InkTop, line.InkBottom,
                            bodyInkTop, bodyInkLimit);
                    }
                }

                bool FitsNext(int start, int count) => FitsNextBody(ParagraphFragment(content.Lines, start, count, style, width, page.Body.X, position));
            }
            page.Advance(Math.Min(style.ParagraphSpacing!.Value, Math.Max(0, page.Remaining)));
            semantics.Add(new PdfSemanticNode(key, "P", [.. spans.Values]));
        }

        void FlowTable(PdfTable table, PdfStyle style, string position)
        {
            var key = NewKey(position);
            var widths = ColumnWidths(table, page.Body.Width, position);
            var languages = TableLanguages(table, position);
            var (header, firstBody) = FlowTableStart(table, widths, style, maximumBodyHeight, position);
            _flowTableStarts.Remove(table);
            var remainingHeight = maximumBodyHeight - header.Height;
            var rows = ImmutableArray.CreateBuilder<PdfSemanticNode>();
            var first = true;
            for (var rowIndex = 0; rowIndex <= table.Rows.Length; rowIndex++)
            {
                token.ThrowIfCancellationRequested();
                var row = rowIndex switch
                {
                    0 => header,
                    1 => firstBody!,
                    _ => MeasureRow(table.Rows[rowIndex - 1], widths, style, remainingHeight, position)
                };
                var following = rowIndex == 0 ? firstBody : null;
                var shift = Clearance(row, following);
                if (!RowsFit(row, following, shift) && page.CanAdvance)
                {
                    NextPage();
                    if (first)
                    {
                        shift = Clearance(row, following);
                    }
                    else
                    {
                        var repeatedShift = Clearance(header, row);
                        if (!RowsFit(header, row, repeatedShift))
                            throw Overflow(position);
                        page.Advance(repeatedShift);
                        var repeated = new PdfBox(page.Body.X, page.Y, page.Body.Width, header.Height);
                        PaintRow(header, repeated, 0, true);
                        page.Advance(header.Height);
                        shift = Clearance(row, null);
                    }
                }
                if (!RowsFit(row, following, shift))
                    throw Overflow(position);
                if (rowIndex == 0)
                    page.Advance(shift);
                else if (shift > 0)
                    row = row with { Height = row.Height + shift, Shift = row.Shift + shift,
                        InkTop = row.InkTop + shift, InkBottom = row.InkBottom + shift };
                var bounds = new PdfBox(page.Body.X, page.Y, page.Body.Width, row.Height);
                Track(table, bounds, style, page.Paint.Count);
                if (first)
                {
                    _destinations.Add(table.Id, new PdfResolvedDestination(_page, key, bounds.X, bounds.Y));
                    first = false;
                }
                rows.Add(PaintRow(row, bounds, rowIndex, false)!);
                page.Advance(row.Height);
            }
            semantics.Add(new PdfSemanticNode(key, "Table", rows.ToImmutable()));

            double Clearance(MeasuredRow firstRow, MeasuredRow? nextRow)
            {
                var top = Math.Max(bodyInkTop, precedingTextBottom);
                var shift = RowTopShift(firstRow, page.Y, style, top);
                var earliest = page.Y + firstRow.InkTop;
                if (nextRow is not null)
                {
                    shift = Math.Max(shift, RowTopShift(nextRow, page.Y + firstRow.Height, style, top));
                    earliest = Math.Min(earliest, page.Y + firstRow.Height + nextRow.InkTop);
                }
                if (Fits(precedingSurfaceBottom + 2 * PdfOperand, earliest))
                    return shift;
                var fragment = TableFragment(table, nextRow is null ? [firstRow] : [firstRow, nextRow], widths,
                    style, page.Body.X, page.Y, position);
                return Math.Max(shift, SurfaceShift(precedingSurfaces, fragment, page.Y, page.Body.X, 0));
            }

            bool RowsFit(MeasuredRow firstRow, MeasuredRow? nextRow, double shift)
            {
                var y = page.Y + shift;
                var nextY = page.EndAfter(firstRow.Height, shift);
                if (nextRow is not null)
                    nextRow = PositionTableRow(nextRow, nextY, style, EmittedRowBottom(nextY));
                var height = firstRow.Height + (nextRow?.Height ?? 0);
                return Fits(height + shift, page.Remaining) && Fits(PhysicalBaseline(y + height), bodyInkLimit)
                    && RowFitsBody(firstRow, y, style, bodyInkTop, bodyInkLimit)
                    && (nextRow is null || RowFitsBody(nextRow, nextY, style, bodyInkTop, bodyInkLimit));
            }

            PdfSemanticNode? PaintRow(MeasuredRow row, PdfBox bounds, int index, bool repeat)
            {
                var protection = precedingTextPaintStart >= 0 && !Fits(precedingTextBottom + 2 * PdfOperand, bounds.Y)
                    ? new TableInkProtection(this, page.Paint, precedingTextPaintStart) : null;
                var paintStart = page.Paint.Count;
                var node = DrawRow(row, widths, table.Columns, style, bounds, page.EndAfter(row.Height), index, repeat, languages, position,
                    page.Paint, protection, flowing: true);
                RememberEarlierText(page.Paint, paintStart, ref precedingTextPaintStart, ref precedingTextBottom);
                for (var indexOfPaint = paintStart; indexOfPaint < page.Paint.Count; indexOfPaint++)
                    if (page.Paint[indexOfPaint] is PdfArtifactPaint { Paint: PdfRectanglePaint rectangle })
                        RememberSurface(new(rectangle.X - bounds.X, rectangle.Y, rectangle.Width, rectangle.Height));
                return node;
            }
        }
    }
}
