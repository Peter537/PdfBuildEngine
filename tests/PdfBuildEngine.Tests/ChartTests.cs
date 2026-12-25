using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text;

namespace PdfBuildEngine.Tests;

public sealed class ChartTests
{
    [Theory]
    [InlineData(PdfChartKind.Bar, PdfVersion.Pdf17, "en-GB", "1.5", "-2.5")]
    [InlineData(PdfChartKind.Bar, PdfVersion.Pdf20, "da-DK", "1,5", "-2,5")]
    [InlineData(PdfChartKind.Line, PdfVersion.Pdf17, "da-DK", "1,5", "-2,5")]
    [InlineData(PdfChartKind.Line, PdfVersion.Pdf20, "en-GB", "1.5", "-2.5")]
    public void NativeShapeAndAccessibleTableEncodeTheSameValues(PdfChartKind kind, PdfVersion version,
        string culture, string positive, string negative)
    {
        var chart = Example(kind, culture);
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        Assert.True(engine.Render(Source(chart), output, TestContext.Current.CancellationToken).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        var order = new List<(int Page, int Mark)>();
        Assert.Equal(["/Document", "/Sect", "/Figure", "/Caption", "/Table",
            "/TR", "/TH", "/TH", "/TH", "/TR", "/TD", "/TD", "/TD", "/TR", "/TD", "/TD", "/TD"],
            TagInspector.Validate(pdf, order));
        var items = CompositionTests.MarkedText(pdf);
        var extracted = order.Select(mark => items[mark]).Where(text => text.Length != 0).ToArray();
        Assert.Contains("North", extracted);
        Assert.Contains("South", extracted);
        Assert.Contains("-4", extracted);
        Assert.Contains("4", extracted);
        Assert.Equal(["-4", "-2", "0", "2", "4"], extracted[3..8]);
        Assert.Equal(["Collection notes", "Category", "North (kg)", "South (kg)", "Jan", negative,
            "0", "Feb", positive, "4"], extracted[^10..]);
        var tree = PdfInspector.Dictionary(pdf.Resolve(pdf.Catalog["StructTreeRoot"]));
        var document = PdfInspector.Dictionary(pdf.Resolve(Assert.Single(PdfInspector.Array(tree["K"]))));
        var grouping = PdfInspector.Dictionary(pdf.Resolve(Assert.Single(PdfInspector.Array(document["K"]))));
        var figure = PdfInspector.Dictionary(pdf.Resolve(PdfInspector.Array(grouping["K"])[0]));
        var table = PdfInspector.Dictionary(pdf.Resolve(PdfInspector.Array(grouping["K"])[1]));
        Assert.Equal(chart.Alternative, Encoding.ASCII.GetString(Assert.IsType<byte[]>(figure["Alt"])));
        Assert.False(figure.ContainsKey("Lang"));
        Assert.False(table.ContainsKey("Lang"));

        var paths = Paths(pdf);
        var dashed = paths.Where(item => item.Dashed).ToArray();
        Assert.NotEmpty(dashed);
        Assert.Equal([187, 154.625, 122.25, 89.875, 57.5], paths.Where(path => path.Start[0] == 36 &&
            path.Ends.Length == 1 && path.Ends[0][0] == 39).Select(path => path.Start[1]));
        Assert.Contains(paths, path => path.Start.SequenceEqual([39, 122.25]) &&
            path.Ends.Length == 1 && path.Ends[0].SequenceEqual([434, 122.25]));
        if (kind == PdfChartKind.Bar)
        {
            var swatches = paths.Take(2).ToArray();
            Assert.All(swatches, swatch =>
            {
                Assert.Equal("B", swatch.Action);
                Assert.Equal(3, swatch.Ends.Length);
                Assert.NotEqual(swatch.Start[1], swatch.Ends[1][1]);
            });
            Assert.False(swatches[0].Dashed);
            Assert.True(swatches[1].Dashed);
            var bars = paths.Skip(swatches.Length).Where(item => item.Action == "B").ToArray();
            Assert.Equal(3, bars.Length);
            Assert.Equal([78.5, 122.25], bars[0].Start);
            Assert.Equal([78.5, 162.71875], bars[0].Ends[2]);
            Assert.Equal([276, 97.96875], bars[1].Ends[2]);
            Assert.Equal([341.833333, 57.5], bars[2].Ends[2]);
            Assert.True(bars[2].Dashed);
        }
        else
        {
            var series = paths.Where(item => item.Action == "S" && item.Ends.Length == 1 &&
                item.Start[0] == 137.75 && item.Ends[0][0] == 335.25).ToArray();
            Assert.Equal(2, series.Length);
            Assert.Equal([137.75, 162.71875], series[0].Start);
            Assert.Equal([335.25, 97.96875], series[0].Ends[0]);
            Assert.Equal([137.75, 122.25], series[1].Start);
            Assert.Equal([335.25, 57.5], series[1].Ends[0]);
            Assert.False(series[0].Dashed);
            Assert.True(series[1].Dashed);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void LineChartReversalReflectsPositionsBySeriesAndCategory(PdfVersion version)
    {
        var chart = Example(PdfChartKind.Line, "en-GB") with
        {
            Categories = ["January", "February", "March", "April"],
            Series = [new("North", [-2.5, 3, 1.5, -1]), new("South", [0, -4, 4, 2])]
        };
        var reversed = chart with
        {
            Categories = [.. chart.Categories.Reverse()],
            Series = [.. chart.Series.Select(series => series with { Values = [.. series.Values.Reverse()] })]
        };
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        var normal = Render(chart);
        var mirror = Render(reversed);
        var originalPaths = Paths(normal).Where(path => path.Action == "S" && path.Ends.Length == 3).ToArray();
        var reflectedPaths = Paths(mirror).Where(path => path.Action == "S" && path.Ends.Length == 3).ToArray();
        Assert.Equal(2, originalPaths.Length);
        Assert.Equal(2, reflectedPaths.Length);

        foreach (var (original, reflected) in originalPaths.Zip(reflectedPaths))
        {
            Assert.Equal(original.Dashed, reflected.Dashed);
            double[][] from = [original.Start, .. original.Ends];
            double[][] to = [reflected.Start, .. reflected.Ends];
            Assert.Equal([88.375, 187.125, 285.875, 384.625], from.Select(point => point[0]));
            foreach (var (before, after) in from.Zip(to.Reverse()))
            {
                Assert.Equal(473, before[0] + after[0], precision: 6);
                Assert.Equal(before[1], after[1], precision: 6);
            }
        }

        VerifyReadback(normal, ["January", "-2.5", "0", "February", "3", "-4", "March", "1.5", "4", "April", "-1", "2"]);
        VerifyReadback(mirror, ["April", "-1", "2", "March", "1.5", "4", "February", "3", "-4", "January", "-2.5", "0"]);

        PdfInspector Render(PdfChart input)
        {
            using var output = new MemoryStream();
            Assert.True(engine.Render(Source(input), output, token).Succeeded);
            return new PdfInspector(output.ToArray());
        }

        static void VerifyReadback(PdfInspector pdf, string[] expectedRows)
        {
            var marks = new List<(int Page, int Mark)>();
            Assert.Contains("/Figure", TagInspector.Validate(pdf, marks));
            var streams = CompositionTests.MarkedText(pdf);
            var words = marks.Select(mark => streams[mark]).Where(word => word.Length != 0).ToArray();
            Assert.Contains("North", words);
            Assert.Contains("South", words);
            Assert.Contains("Collection notes", words);
            Assert.Equal(["Category", "North (kg)", "South (kg)", .. expectedRows], words[^(expectedRows.Length + 3)..]);
        }
    }

    [Theory]
    [InlineData("tiny", "CHT002")]
    [InlineData("overlap", "CHT002")]
    [InlineData("non-finite", "CHT001")]
    [InlineData("shape", "CHT001")]
    [InlineData("axis", "CHT001")]
    [InlineData("description", "CHT001")]
    public void InvalidChartsReportTheReasonBeforeWriting(string fault, string code)
    {
        var valid = Example(PdfChartKind.Bar, "en-GB");
        var chart = fault switch
        {
            "tiny" => valid,
            "overlap" => valid with { Categories = [new string('A', 100), "Feb"] },
            "non-finite" => valid with { Series = [new("North", [double.PositiveInfinity, 1])] },
            "shape" => valid with { Series = [new("North", [1])] },
            "axis" => valid with { AxisMinimum = 5, AxisMaximum = 9 },
            "description" => valid with { Alternative = " " },
            _ => throw new InvalidOperationException()
        };
        using var output = new MemoryStream();
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        var source = Source(chart, fault == "tiny" ? new PdfBox(20, 20, 50, 75) : null);
        Assert.Equal(code, Assert.Single(engine.Render(source, output, token).Diagnostics).Id);
        Assert.Equal(0, output.Length);
        Assert.True(engine.Render(Source(valid), output, token).Succeeded);
    }

    internal static PdfChart Example(PdfChartKind kind, string culture) => new("chart", kind,
        "Collections", "North falls below zero in January. South is highest in February.",
        ["Jan", "Feb"], [new("North", [-2.5, 1.5]), new("South", [0, 4])], "kg", culture,
        AxisMinimum: -4, AxisMaximum: 4, Caption: "Collection notes");

    [Theory]
    [InlineData(PdfChartKind.Bar, PdfVersion.Pdf17)]
    [InlineData(PdfChartKind.Bar, PdfVersion.Pdf20)]
    [InlineData(PdfChartKind.Line, PdfVersion.Pdf17)]
    [InlineData(PdfChartKind.Line, PdfVersion.Pdf20)]
    public void AZeroSeriesCanKeepEitherExplicitZeroBound(PdfChartKind kind, PdfVersion version)
    {
        var chart = Example(kind, "en-GB") with
        {
            Series = [new("Incidents", [0, 0])], AxisMinimum = null, AxisMaximum = null
        };
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(Render(chart with { AxisMinimum = 0, AxisMaximum = 1 }), Render(chart with { AxisMinimum = 0 }));
        Assert.Equal(Render(chart with { AxisMinimum = -1, AxisMaximum = 0 }), Render(chart with { AxisMaximum = 0 }));
        using var rejected = new MemoryStream();
        Assert.Equal("CHT001", Assert.Single(engine.Render(Source(chart with { AxisMinimum = 0, AxisMaximum = 0 }),
            rejected, token).Diagnostics).Id);
        Assert.Equal(0, rejected.Length);

        byte[] Render(PdfChart input)
        {
            using var output = new MemoryStream();
            Assert.True(engine.Render(Source(input), output, token).Succeeded);
            return output.ToArray();
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf20, false)]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, true)]
    public void ChartDataTablesReserveSpaceForVisibleDescenders(PdfVersion version, bool flowing)
    {
        var chart = Example(PdfChartKind.Line, "en-GB") with
        {
            Categories = ["A", "B"], Series = [new("A", [1, 2])], Caption = null
        };
        var tableStyle = new PdfStyle { Padding = new PdfInsets(0), FontSize = 20, LineSpacing = 1 };
        var theme = new PdfTheme { Roles = ImmutableDictionary<string, PdfStyle>.Empty.Add("Table", tableStyle) };
        var source = Source(chart, new PdfBox(20, 20, 480, 350)) with { Theme = theme, Font = "outline-font" };
        if (flowing)
            source = source with { Pages = [new(PdfPageSize.Letter, [], Flow: new PdfPageFlow([chart], new PdfInsets(20)))] };
        var fonts = new ImageTests.ImageAssets(new Dictionary<string, byte[]>
            { ["outline-font"] = TrueTypeFixture.Create(overhang: true) });
        var engine = new PdfEngine(new PdfEngineOptions(version), fonts);
        using var output = new MemoryStream();
        var render = engine.Render(source, output, TestContext.Current.CancellationToken);
        Assert.True(render.Succeeded, string.Join(", ", render.Diagnostics.Select(issue => issue.Id)));
        var pdf = new PdfInspector(output.ToArray());
        Assert.Contains("/TD", TagInspector.Validate(pdf));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void HeadingLookaheadReusesTheChartTableMeasurement(PdfVersion version)
    {
        var chart = new PdfChart("chart", PdfChartKind.Line, "A", "A chart with one value.",
            [new string('A', 19)], [new(new string('A', 19), [1])], AxisMinimum: 0, AxisMaximum: 2);
        var blocks = Enumerable.Range(0, 12).SelectMany(i => new PdfBlock[]
        {
            new PdfHeading("heading-" + i, 1, "A"), chart with { Id = "chart-" + i }
        });
        var tableStyle = new PdfStyle { Padding = new PdfInsets(0), FontSize = 20, LineSpacing = 1 };
        var source = Source(chart) with
        {
            Font = "outline-font",
            Theme = new PdfTheme { Roles = ImmutableDictionary<string, PdfStyle>.Empty.Add("Table", tableStyle) },
            Pages = [new(PdfPageSize.Letter, [], Flow: new PdfPageFlow([.. blocks], new PdfInsets(20)))]
        };
        var fonts = new ImageTests.ImageAssets(new Dictionary<string, byte[]>
            { ["outline-font"] = TrueTypeFixture.Create(overhang: true) });
        var engine = new PdfEngine(new PdfEngineOptions(version, limits: new PdfLimits { MaxOperations = 1200 }), fonts);
        using var output = new MemoryStream();
        var render = engine.Render(source, output, TestContext.Current.CancellationToken);
        Assert.True(render.Succeeded, string.Join(", ", render.Diagnostics.Select(issue => issue.Id)));
    }

    [Fact]
    public void CoincidentSingleCategoryMarkersMatchDistinctLegendShapes()
    {
        var chart = Example(PdfChartKind.Line, "en-GB") with
        {
            Categories = ["Jan"],
            Series = [new("North", [1]), new("South", [1])]
        };
        using var output = new MemoryStream();
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        Assert.True(engine.Render(Source(chart), output, TestContext.Current.CancellationToken).Succeeded);
        var strokes = new List<(double X, double Y)[]>();
        var segments = new List<(double X, double Y)>();
        double[] start = [];
        foreach (var op in new PdfInspector(output.ToArray()).Operations(0))
        {
            if (op.Name == "q")
                segments.Clear();
            if (op.Name == "m")
                start = op.Operands.Select(PdfInspector.Number).ToArray();
            if (op.Name == "l")
                segments.Add((PdfInspector.Number(op.Operands[0]) - start[0], PdfInspector.Number(op.Operands[1]) - start[1]));
            if (op.Name == "S" && segments.Count == 2)
                strokes.Add([.. segments]);
        }
        Assert.Equal(2, strokes.Count(stroke => stroke.SequenceEqual([(4, 4), (4, -4)])));
        Assert.Equal(2, strokes.Count(stroke => stroke.SequenceEqual([(5, 0), (0, 5)])));
    }

    [Fact]
    public void RepeatedDecimalTicksAndGeneratedHeadersFollowTheirOwnCultures()
    {
        var chart = Example(PdfChartKind.Line, "da-DK") with
        {
            Series = [new("Nord", [-2.5, 1.5]), new("Syd", [0, 2.5])],
            AxisMinimum = -2.5,
            AxisMaximum = 2.5
        };
        var options = new PdfEngineOptions();
        var engine = new PdfEngine(options, new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        Assert.True(engine.Render(Source(chart) with { Language = "da-DK" }, output, token).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        var marked = CompositionTests.MarkedText(pdf).Values.Where(value => value.Length != 0).ToArray();
        Assert.Equal(["-2,5", "-1,25", "0", "1,25", "2,5"], marked[3..8]);
        Assert.Contains("Kategori", marked);
        Assert.DoesNotContain("Category", marked);
    }

    [Fact]
    public void EightCoincidentSeriesEachContributeAMonochromeMarkerEdge()
    {
        var chart = Example(PdfChartKind.Line, "en-GB") with
        {
            Categories = ["Jan"],
            Series = [.. Enumerable.Range(1, 8).Select(index =>
                new PdfChartSeries(FormattableString.Invariant($"S{index}"), [1]))]
        };
        using var output = new MemoryStream();
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        Assert.True(engine.Render(Source(chart), output, TestContext.Current.CancellationToken).Succeeded);
        var ops = new PdfInspector(output.ToArray()).Operations(0);
        var edges = new List<(double[] Start, double[] End)[]>();
        var path = new List<(double[], double[])>();
        double[] first = [];
        double[] cursor = [];
        foreach (var op in ops)
        {
            if (op.Name == "q")
                path.Clear();
            if (op.Name == "m")
            {
                cursor = op.Operands.Select(PdfInspector.Number).ToArray();
                first = cursor;
            }
            if (op.Name is "l" or "h")
            {
                var next = op.Name == "h" ? first : op.Operands.Select(PdfInspector.Number).ToArray();
                path.Add((cursor, next));
                cursor = next;
            }
            if (op.Name == "S" && path.Count >= 2)
                edges.Add([.. path]);
        }
        var plotMarkers = edges.TakeLast(8).ToArray();
        Assert.Equal(8, plotMarkers.Length);
        for (var i = 0; i < plotMarkers.Length; i++)
        {
            var rest = plotMarkers.Where((_, index) => index != i).SelectMany(marker => marker).ToArray();
            Assert.Contains(plotMarkers[i], segment =>
            {
                return new[] { 0.25, 0.5, 0.75 }.Any(fraction =>
                {
                    var x = segment.Start[0] + (segment.End[0] - segment.Start[0]) * fraction;
                    var y = segment.Start[1] + (segment.End[1] - segment.Start[1]) * fraction;
                    return rest.All(other => !IncludesPoint(other, x, y));
                });
            });
        }

        static bool IncludesPoint((double[] Start, double[] End) edge, double x, double y)
        {
            var dx = edge.End[0] - edge.Start[0];
            var dy = edge.End[1] - edge.Start[1];
            var horizontal = x - edge.Start[0];
            var vertical = y - edge.Start[1];
            const double tolerance = 0.000001;
            return Math.Abs(horizontal * dy - vertical * dx) < tolerance &&
                x >= Math.Min(edge.Start[0], edge.End[0]) - tolerance && x <= Math.Max(edge.Start[0], edge.End[0]) + tolerance &&
                y >= Math.Min(edge.Start[1], edge.End[1]) - tolerance && y <= Math.Max(edge.Start[1], edge.End[1]) + tolerance;
        }
    }

    [Fact]
    public void SmallBarLegendSwatchClearsTitleAndTopTick()
    {
        var chart = Example(PdfChartKind.Bar, "en-GB") with
        {
            Title = "pg",
            Unit = null,
            Style = new PdfStyle { FontSize = 1, LineSpacing = 1 }
        };
        using var output = new MemoryStream();
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        Assert.True(engine.Render(Source(chart), output, TestContext.Current.CancellationToken).Succeeded);
        var paths = Paths(new PdfInspector(output.ToArray()));
        var swatch = paths[0];
        Assert.Equal("B", swatch.Action);
        Assert.True(swatch.Start[1] - 0.4 >= 21.25);
        var topTick = paths.Where(path => path.Action == "S" && path.Ends.Length == 1 &&
            path.Ends[0][0] - path.Start[0] == 3).Min(path => path.Start[1]);
        Assert.True(topTick - swatch.Ends[1][1] > 0.8);
    }

    [Fact]
    public void SmallChartFontScalesMarkerStrokesInsideTheFigure()
    {
        var chart = Example(PdfChartKind.Line, "en-GB") with
        {
            Categories = ["Jan"],
            Series = [.. Enumerable.Range(1, 8).Select(index =>
                new PdfChartSeries(FormattableString.Invariant($"S{index}"), [-4]))],
            Caption = null,
            Style = new PdfStyle { FontSize = 2 }
        };
        using var output = new MemoryStream();
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        Assert.True(engine.Render(Source(chart, new PdfBox(20, 0, 420, 90)), output, TestContext.Current.CancellationToken).Succeeded);
        var operations = new PdfInspector(output.ToArray()).Operations(0);
        Assert.All(operations.Where(op => op.Name is "m" or "l"),
            op => Assert.InRange(PdfInspector.Number(op.Operands[1]), 0.4, 53.6));
        Assert.Equal(16, operations.Count(op => op.Name == "w" && PdfInspector.Number(op.Operands[0]) == 0.25));
    }

    [Fact]
    public void ExtremalMarkersLeaveRoomForTheCategoryAscender()
    {
        var chart = Example(PdfChartKind.Line, "en-GB") with
        {
            Categories = ["Å"],
            Series = [.. Enumerable.Range(1, 8).Select(index =>
                new PdfChartSeries(FormattableString.Invariant($"S{index}"), [-4]))]
        };
        using var output = new MemoryStream();
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        Assert.True(engine.Render(Source(chart), output, TestContext.Current.CancellationToken).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        var resources = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Pages[0]["Resources"])["Font"]);
        var glyphs = TypographyTests.UnicodeMapping(pdf, Assert.Single(resources).Value);
        var operations = pdf.Operations(0);
        var markerBottom = operations.Where(op => op.Name is "m" or "l").Max(op => PdfInspector.Number(op.Operands[1]));
        var baseline = 0.0;
        var figure = false;
        foreach (var op in operations)
        {
            if (op.Name == "BDC")
                figure = op.Operands[0] is "/Figure";
            if (op.Name == "EMC")
                figure = false;
            if (op.Name == "Tm")
                baseline = 792 - PdfInspector.Number(op.Operands[5]);
            if (figure && op.Name == "Tj" && glyphs[BinaryPrimitives.ReadUInt16BigEndian(Assert.IsType<byte[]>(op.Operands[0]))] == "Å")
            {
                Assert.True(baseline - 7.8 > markerBottom + 0.4);
                return;
            }
        }
        Assert.Fail("The category glyph was not emitted.");
    }

    private static PdfDocument Source(PdfChart chart, PdfBox? box = null) => new("Charts", "en", "report-font",
        [new(PdfPageSize.Letter, [new(chart, box ?? new PdfBox(20, 20, 420, 260))])]);

    private sealed record Path(double[] Start, double[][] Ends, string Action, bool Dashed);

    private static IReadOnlyList<Path> Paths(PdfInspector pdf)
    {
        var result = new List<Path>();
        var ends = new List<double[]>();
        double[] start = [];
        var dashed = false;
        foreach (var op in pdf.Operations(0))
        {
            switch (op.Name)
            {
                case "q":
                    dashed = false;
                    break;
                case "d":
                    Assert.Equal([3, 2], PdfInspector.Array(op.Operands[0]).Select(PdfInspector.Number));
                    dashed = true;
                    break;
                case "m":
                    start = op.Operands.Select(PdfInspector.Number).ToArray();
                    ends.Clear();
                    break;
                case "l":
                    ends.Add(op.Operands.Select(PdfInspector.Number).ToArray());
                    break;
                case "S" or "B":
                    result.Add(new Path(start, ends.ToArray(), op.Name, dashed));
                    break;
            }
        }
        return result;
    }
}
