using System.Collections.Immutable;
using System.Globalization;

namespace PdfBuildEngine;

internal sealed partial class PdfFixedLayout
{
    private sealed record ChartData(CultureInfo Culture, double Min, double Max);
    private readonly Dictionary<(PdfChart Chart, double Width), double> _chartTableHeights = [];
    private static readonly PdfColor[] SeriesColors =
    [
        new(57, 117, 174), new(206, 94, 61), new(57, 144, 105), new(130, 87, 168),
        new(159, 124, 39), new(70, 143, 148), new(172, 86, 136), new(83, 94, 104)
    ];

    private double ChartHeight(PdfChart chart, double width, string path)
    {
        var key = (chart, width);
        if (_chartTableHeights.TryGetValue(key, out var height))
            return chart.FlowHeight + height;
        var data = ValidateChart(chart, path);
        if (!(chart.FlowHeight is > 0 and <= 14400))
            throw ChartError("CHT002", "The chart's flow height is outside the supported range.", path);
        var style = PdfStyles.Resolve(_font, options, _theme, "Table", null, path);
        height = ProjectedTableHeight(ChartTable(chart, data.Culture), width, style, path);
        _chartTableHeights.Add(key, height);
        return chart.FlowHeight + height;
    }

    private PdfSemanticNode PlaceChart(int key, PdfChart chart, PdfBox box, string path, ImmutableArray<PdfPaint>.Builder paint)
    {
        var data = ValidateChart(chart, path);
        var table = ChartTable(chart, data.Culture);
        var tableStyle = PdfStyles.Resolve(_font, options, _theme, "Table", null, path);
        if (!_chartTableHeights.Remove((chart, box.Width), out var tableHeight))
            tableHeight = ProjectedTableHeight(table, box.Width, tableStyle, path);
        var captionHeight = CaptionHeight(chart.Caption, _activeStyle, path);
        var graphHeight = box.Height - tableHeight - captionHeight;
        if (!(graphHeight > 0))
            throw ChartError("CHT002", "The chart and its data table do not fit the allocated box.", path);
        var visualKey = NewKey(path);
        DrawChart(visualKey, chart, data, box with { Height = graphHeight }, path, paint);
        var captions = ImmutableArray<PdfSemanticNode>.Empty;
        if (captionHeight > 0)
        {
            var captionKey = NewKey(path);
            DrawText(captionKey, chart.Caption!, new PdfBox(box.X, box.Y + graphHeight, box.Width, captionHeight),
                _activeStyle.FontSize!.Value, path, paint);
            captions = [new PdfSemanticNode(captionKey, "Caption", [])];
        }
        var figure = new PdfSemanticNode(visualKey, "Figure", captions, Alternative: chart.Alternative);
        var previousStyle = _activeStyle;
        _activeStyle = tableStyle;
        try
        {
            var rows = StyledTableRows(table, new PdfBox(box.X, box.Y + graphHeight + captionHeight, box.Width, tableHeight), path, paint);
            return new PdfSemanticNode(key, "Sect", [figure, new PdfSemanticNode(NewKey(path), "Table", rows)]);
        }
        finally
        {
            _activeStyle = previousStyle;
        }
    }

    private PdfTable ChartTable(PdfChart chart, CultureInfo culture)
    {
        var exact = chart.ExactTemplateReadings?.Series;
        var (heading, language) = chart.CategoryHeading is { } custom
            ? (custom, chart.CategoryHeadingLanguage) : PdfFormatting.LegacyCategoryHeading(_language);
        return new(chart.Id, [heading, .. chart.Series.Select(series =>
            chart.Unit is { Length: > 0 } unit ? series.Name + " (" + unit + ")" : series.Name)],
            [.. chart.Categories.Select((category, row) => ImmutableArray.Create(category).AddRange(
                chart.Series.Select((series, column) => Format(series, row, column))))])
        {
            CellLanguages = language is null ? default : [new(0, 0, language)],
        };

        string Format(PdfChartSeries series, int row, int column)
        {
            var reading = exact?[column].Values[row] ?? decimal.Zero;
            return reading != decimal.Zero ? reading.ToString("G", culture) : series.Values[row].ToString("R", culture);
        }
    }

    private ChartData ValidateChart(PdfChart chart, string path)
    {
        if (!Enum.IsDefined(chart.Kind) || !SingleLine(chart.Title) || string.IsNullOrWhiteSpace(chart.Alternative) ||
            chart.Categories.IsDefaultOrEmpty || chart.Categories.Length > 128 || chart.Series.IsDefaultOrEmpty ||
            chart.Series.Length > SeriesColors.Length ||
            (chart.CategoryHeading is { } heading && !SingleLine(heading)) ||
            (chart.CategoryHeadingLanguage is { } language &&
                (chart.CategoryHeading is null || !LanguageTag.IsWellFormed(language))) ||
            (chart.Unit is { Length: > 0 } unit && !SingleLine(unit)) ||
            (chart.Caption is { Length: > 0 } caption && !SingleLine(caption)))
            throw ChartError("CHT001", "The chart shape, labels or description are invalid.", path);
        var culture = PdfFormatting.Resolve(chart.Culture) ??
            throw ChartError("CHT001", "The chart formatting culture must be a runtime-supported specific culture.", path);
        if (chart.Categories.Length * (long)chart.Series.Length > options.Limits.MaxOperations ||
            chart.Categories.Any(category => !SingleLine(category)))
            throw ChartError("CHT001", "The chart exceeds the configured size or has an invalid category.", path);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var dataMin = double.PositiveInfinity;
        var dataMax = double.NegativeInfinity;
        foreach (var series in chart.Series)
        {
            token.ThrowIfCancellationRequested();
            if (series is null || !SingleLine(series.Name) || !names.Add(series.Name) ||
                series.Values.IsDefault || series.Values.Length != chart.Categories.Length)
                throw ChartError("CHT001", "A chart series has an invalid label or number of values.", path);
            foreach (var value in series.Values)
            {
                if (!double.IsFinite(value))
                    throw ChartError("CHT001", "A chart value is not finite.", path);
                dataMin = Math.Min(dataMin, value);
                dataMax = Math.Max(dataMax, value);
            }
        }
        var min = chart.AxisMinimum ?? Math.Min(0, dataMin);
        var max = chart.AxisMaximum ?? Math.Max(0, dataMax);
        if (min == max)
        {
            if (chart.AxisMaximum is null)
                max = min + Math.Max(1, Math.Abs(min) * 0.1);
            else if (chart.AxisMinimum is null)
                min = max - Math.Max(1, Math.Abs(max) * 0.1);
        }
        if (!double.IsFinite(min) || !double.IsFinite(max) || !(max > min) || !double.IsFinite(max - min) ||
            min > dataMin || max < dataMax || chart.Kind == PdfChartKind.Bar && (min > 0 || max < 0))
            throw ChartError("CHT001", "The chart axis must span its values and the bar baseline.", path);
        return new ChartData(culture, min, max);

        static bool SingleLine(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256 &&
            value.AsSpan().IndexOfAny('\r', '\n') < 0;
    }

    private void DrawChart(int key, PdfChart chart, ChartData data, PdfBox box, string path, ImmutableArray<PdfPaint>.Builder paint)
    {
        var size = _activeStyle.FontSize!.Value;
        var lineHeight = Leading(_activeStyle);
        var ink = _activeStyle.TextColor!.Value;
        var categories = chart.Categories.Select(Label).ToArray();
        var tickValues = Enumerable.Range(0, 5).Select(index => index == 4 ? data.Max : data.Min + (data.Max - data.Min) * (index / 4d))
            .Select(value => (Value: value, Text: value.ToString("G6", data.Culture))).ToArray();
        if (tickValues.Select(tick => tick.Text).Distinct(StringComparer.Ordinal).Count() != tickValues.Length)
            throw ChartError("CHT002", "The selected scale cannot display distinct tick labels.", path);
        var ticks = tickValues.Select(tick => (tick.Value, Line: Label(tick.Text))).ToArray();
        var legends = chart.Series.Select(series => Label(series.Name)).ToArray();
        var title = Label(chart.Unit is { Length: > 0 } units ? chart.Title + " (" + units + ")" : chart.Title);
        var left = box.X + ticks.Max(tick => tick.Line.Width) + 9;
        var right = box.X + box.Width - 6;
        var categoryWidth = (right - left) / categories.Length;
        var markerScale = Math.Min(1, lineHeight / 8);
        var markerSpan = chart.Kind == PdfChartKind.Line ? 2 * MarkerRadius(chart.Series.Length - 1) * markerScale : 0;
        var markerReach = markerSpan == 0 ? 0 : markerSpan / 2 + 0.4 * markerScale;
        var swatchHalfHeight = Math.Min(8, size) / 2;
        var legendBaseline = box.Y + 1.5 * lineHeight + size;
        if (chart.Kind == PdfChartKind.Bar)
        {
            var legendAscent = Math.Max(legends.Max(Ascent), size / 2 + swatchHalfHeight + 0.4);
            legendBaseline = Math.Max(legendBaseline, box.Y + size + Descent(title) + legendAscent + 0.25);
        }
        var legendCenter = legendBaseline - size / 2;
        var top = Math.Max(box.Y + 3 * lineHeight, legendBaseline + legends.Max(Descent) + markerReach + 0.25);
        if (chart.Kind == PdfChartKind.Bar)
        {
            var tickReach = Math.Max(0.4, Ascent(ticks[^1].Line) - size / 3);
            top = Math.Max(top, legendCenter + swatchHalfHeight + 0.4 + tickReach + 0.25);
        }
        var categoryOffset = Math.Max(lineHeight, categories.Max(Ascent) + markerReach + 0.5);
        var bottomMargin = Math.Max(2 * lineHeight, categoryOffset + categories.Max(Descent) + 0.25);
        var bottom = box.Y + box.Height - bottomMargin;
        var legendAllocation = box.Width / legends.Length;
        if (size < 1 || bottom - top < 4 * lineHeight || categoryWidth <= Math.Max(3, markerSpan) || !Fits(title.Width, box.Width) ||
            categories.Any(label => !Fits(label.Width + 2, categoryWidth)) ||
            legends.Any(legend => !Fits(legend.Width + 17, legendAllocation)))
            throw ChartError("CHT002", "The chart labels or plot cannot fit without overlap.", path);

        Text(title, box.X + (box.Width - title.Width) / 2, box.Y + size);
        for (var index = 0; index < legends.Length; index++)
        {
            var start = box.X + legendAllocation * index;
            if (chart.Kind == PdfChartKind.Line)
            {
                Stroke([new(PathStepKind.Move, start, legendCenter), new(PathStepKind.Line, start + 12, legendCenter)],
                    SeriesColors[index], Dashes(index));
                Stroke(Marker(index, start + 6, legendCenter, markerScale), SeriesColors[index], width: 0.8 * markerScale);
            }
            else
            {
                FillBar(start + 0.4, start + 12, legendCenter - swatchHalfHeight, legendCenter + swatchHalfHeight,
                    SeriesColors[index], Dashes(index));
            }
            Text(legends[index], start + 16, legendBaseline);
        }
        Stroke([new(PathStepKind.Move, left, top), new(PathStepKind.Line, left, bottom),
            new(PathStepKind.Line, right, bottom)], ink);
        foreach (var tick in ticks)
        {
            var y = Y(tick.Value);
            Text(tick.Line, left - 5 - tick.Line.Width, y + size / 3);
            Stroke([new(PathStepKind.Move, left - 3, y), new(PathStepKind.Line, left, y)], ink);
        }
        for (var index = 0; index < categories.Length; index++)
            Text(categories[index], X(index) - categories[index].Width / 2, bottom + categoryOffset);

        double? zero = data.Min <= 0 && data.Max >= 0 ? Y(0) : null;
        if (zero is { } baseline && baseline < bottom)
            Stroke([new(PathStepKind.Move, left, baseline), new(PathStepKind.Line, right, baseline)], ink);
        for (var seriesIndex = 0; seriesIndex < chart.Series.Length; seriesIndex++)
        {
            token.ThrowIfCancellationRequested();
            var values = chart.Series[seriesIndex].Values;
            var paintColor = SeriesColors[seriesIndex];
            var dash = Dashes(seriesIndex);
            if (chart.Kind == PdfChartKind.Line)
            {
                var steps = ImmutableArray.CreateBuilder<PathStep>(values.Length);
                for (var index = 0; index < values.Length; index++)
                    steps.Add(new PathStep(index == 0 ? PathStepKind.Move : PathStepKind.Line, X(index), Y(values[index])));
                if (steps.Count > 1)
                    Stroke(steps.MoveToImmutable(), paintColor, dash);
                for (var index = 0; index < values.Length; index++)
                {
                    var center = X(index);
                    var y = Y(values[index]);
                    Stroke(Marker(seriesIndex, center, y, markerScale), paintColor, width: 0.8 * markerScale);
                }
                continue;
            }
            var slot = categoryWidth / (chart.Series.Length + 1);
            var barWidth = slot * 0.8;
            if (barWidth < 1)
                throw ChartError("CHT002", "The bars cannot be distinguished in the allocated width.", path);
            for (var index = 0; index < values.Length; index++)
            {
                var baselineY = zero!.Value;
                var y = Y(values[index]);
                var start = X(index) - categoryWidth / 2 + (seriesIndex + 0.6) * slot;
                if (Math.Abs(baselineY - y) > 0.0000005)
                {
                    FillBar(start, start + barWidth, baselineY, y, paintColor, dash);
                }
                else
                {
                    if (values[index] != 0)
                        throw ChartError("CHT002", "The plot scale cannot distinguish a bar from zero.", path);
                    Stroke([new(PathStepKind.Move, start, baselineY), new(PathStepKind.Line, start + barWidth, baselineY)], ink, dash);
                }
            }
        }

        ShapedLine Label(string text) => Shape(text, size, path)[0];
        double Ascent(ShapedLine line) => line.Glyphs.Max(glyph => Math.Max(0, glyph.Font.YMax) * size / glyph.Font.UnitsPerEm);
        double Descent(ShapedLine line) => line.Glyphs.Max(glyph => Math.Max(0, -glyph.Font.YMin) * size / glyph.Font.UnitsPerEm);
        double X(int index) => left + (index + 0.5) * categoryWidth;
        double Y(double value) => bottom - (bottom - top) * ((value - data.Min) / (data.Max - data.Min));
        void Text(ShapedLine line, double x, double y)
            => paint.Add(new PdfSemanticPaint(key, new PdfTextPaint(line, x, y, size, ink.Red, ink.Green, ink.Blue)));
        void Stroke(ImmutableArray<PathStep> steps, PdfColor color, ImmutableArray<double> dash = default, double width = 0.8)
            => paint.Add(new PdfSemanticPaint(key, new PdfPathPaint(steps, null, color.Paint, width, dash)));
        void FillBar(double x1, double x2, double y1, double y2, PdfColor color, ImmutableArray<double> dash)
            => paint.Add(new PdfSemanticPaint(key, new PdfPathPaint([
                new(PathStepKind.Move, x1, y1), new(PathStepKind.Line, x2, y1), new(PathStepKind.Line, x2, y2),
                new(PathStepKind.Line, x1, y2), new(PathStepKind.Close, 0, 0)
            ], color.Paint, ink.Paint, 0.8, dash)));
        static ImmutableArray<double> Dashes(int series) => series == 0 ? [] : [2 + series, 2];
    }

    private static ImmutableArray<PathStep> Marker(int series, double x, double y, double scale)
    {
        var radius = MarkerRadius(series) * scale;
        return series switch
        {
            0 => [Move(-radius, -radius), Line(radius, radius), Move(-radius, radius), Line(radius, -radius)],
            1 => [Move(-radius, 0), Line(radius, 0), Move(0, -radius), Line(0, radius)],
            2 => [Move(0, -radius), Line(radius, 0), Line(0, radius), Line(-radius, 0), Close()],
            3 => [Move(-radius, -radius), Line(radius, -radius), Line(radius, radius), Line(-radius, radius), Close()],
            4 => [Move(0, -radius), Line(radius, radius), Line(-radius, radius), Close()],
            5 => [Move(0, radius), Line(radius, -radius), Line(-radius, -radius), Close()],
            6 => [Move(-radius, -radius), Line(-radius, radius), Line(radius, radius)],
            _ => [Move(radius, radius), Line(radius, -radius), Line(-radius, -radius)]
        };

        PathStep Move(double dx, double dy) => new(PathStepKind.Move, x + dx, y + dy);
        PathStep Line(double dx, double dy) => new(PathStepKind.Line, x + dx, y + dy);
        static PathStep Close() => new(PathStepKind.Close, 0, 0);
    }

    private static double MarkerRadius(int series) => 2 + series * 0.5;

    private static PdfValidationException ChartError(string id, string message, string path)
        => PdfValidationException.Error(id, PdfDiagnosticStage.Layout, message, path);
}
