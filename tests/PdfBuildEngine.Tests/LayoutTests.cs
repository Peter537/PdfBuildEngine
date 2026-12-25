using System.Collections;
using System.Collections.Immutable;
using System.Buffers.Binary;
using System.Text;

namespace PdfBuildEngine.Tests;

public sealed class LayoutTests
{
    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void VisibleBreakSpacesWrapWithoutPaintingOutsideTheParagraph(PdfVersion version)
    {
        var paragraph = new PdfParagraph("space-proof", "A" + new string(' ', 8))
            { Style = new PdfStyle { FontSize = 10, LineSpacing = 1.25 } };
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(visibleSpace: true)));
        var token = TestContext.Current.CancellationToken;
        using var tooShort = new MemoryStream();
        var rejected = engine.Render(Document(12.5), tooShort, token);
        Assert.False(rejected.Succeeded);
        Assert.Equal("LAY005", Assert.Single(rejected.Diagnostics).Id);
        Assert.Equal(0, tooShort.Length);

        using var wrapped = new MemoryStream();
        Assert.True(engine.Render(Document(140), wrapped, token).Succeeded);
        var wrappedPdf = new PdfInspector(wrapped.ToArray());
        var matrices = wrappedPdf.Operations(0).Where(op => op.Name == "Tm").ToArray();
        Assert.Equal(9, matrices.Length);
        Assert.Equal("A        ", string.Concat(CompositionTests.MarkedText(wrappedPdf).Values));
        Assert.All(matrices.Skip(1), matrix =>
        {
            var x = PdfInspector.Number(matrix.Operands[4]);
            Assert.InRange(x - .72, 20, 26);
            Assert.InRange(x + 3.2, 20, 26);
        });

        using var transparent = new MemoryStream();
        var plain = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create()));
        Assert.True(plain.Render(Document(12.5), transparent, token).Succeeded);
        var plainPdf = new PdfInspector(transparent.ToArray());
        Assert.Equal("A        ", string.Concat(CompositionTests.MarkedText(plainPdf).Values));
        Assert.All(plainPdf.Operations(0).Where(op => op.Name == "Tm"), matrix => Assert.Equal(757, PdfInspector.Number(matrix.Operands[5])));

        using var defaults = new MemoryStream();
        var noStyle = paragraph with { Style = null };
        var defaultDocument = new PdfDocument("Visible spaces with the default style", "en", "report-font",
            [new(PdfPageSize.Letter, [new(noStyle, new PdfBox(20, 25, 8, 160))])]);
        Assert.True(engine.Render(defaultDocument, defaults, token).Succeeded);
        Assert.All(new PdfInspector(defaults.ToArray()).Operations(0).Where(op => op.Name == "Tm"), matrix =>
            Assert.InRange(PdfInspector.Number(matrix.Operands[4]), 20, 28));

        foreach (var size in new[] { 1d, 10d })
        {
            var minimumWidth = 0.392 * size;
            var singleSpace = paragraph with
            {
                Runs = [new PdfRun(" ")],
                Style = paragraph.Style! with { FontSize = size }
            };
            foreach (var offset in new[] { -0.000001, 0, 0.000001 })
            {
                var span = new PdfDocument("Visible space threshold", "en", "report-font",
                    [new(PdfPageSize.Letter, [new(singleSpace, new PdfBox(20, 25, minimumWidth + offset, 12.5))])]);
                using var output = new MemoryStream();
                var result = engine.Render(span, output, token);
                Assert.Equal(offset >= 0, result.Succeeded);
                if (!result.Succeeded)
                {
                    Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                    Assert.Equal(0, output.Length);
                }
            }
        }

        PdfDocument Document(double height) =>
            new("Break-space ink", "en", "report-font",
                [new(PdfPageSize.Letter, [new(paragraph, new PdfBox(20, 25, 6, height))])]);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FixedAndFlowingParagraphsKeepDescendersOnThePhysicalPage(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0 };
        var token = TestContext.Current.CancellationToken;
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(overhang: true)));
        using var lostInk = new MemoryStream();
        var clipped = engine.Render(Fixed(782), lostInk, token);
        Assert.False(clipped.Succeeded);
        Assert.Equal("LAY005", Assert.Single(clipped.Diagnostics).Id);
        Assert.Equal(0, lostInk.Length);
        using var fits = new MemoryStream();
        Assert.True(engine.Render(Fixed(780), fits, token).Succeeded);
        var placed = new PdfInspector(fits.ToArray());
        Assert.Equal(2, PdfInspector.Number(Assert.Single(placed.Operations(0), op => op.Name == "Tm").Operands[5]));

        using var fitsExactly = new MemoryStream();
        Assert.True(engine.Render(Fixed(780.1), fitsExactly, token).Succeeded);
        using var exceedsEdge = new MemoryStream();
        var exceeds = engine.Render(Fixed(780.100001), exceedsEdge, token);
        Assert.False(exceeds.Succeeded);
        Assert.Equal("LAY005", Assert.Single(exceeds.Diagnostics).Id);
        Assert.Equal(0, exceedsEdge.Length);

        var paragraph = new PdfParagraph("flowing", "A\nA") { Style = style };
        var source = new PdfPage(Size(100, 20), [], Flow: new PdfPageFlow([paragraph], new PdfInsets(0)));
        using var flow = new MemoryStream();
        Assert.Equal(2, engine.Render(new PdfDocument("Flow ink", "en", "report-font", [source]), flow, token).PageCount);
        var flowed = new PdfInspector(flow.ToArray());
        for (var page = 0; page < 2; page++)
            Assert.Equal(10, PdfInspector.Number(Assert.Single(flowed.Operations(page), op => op.Name == "Tm").Operands[5]));

        PdfDocument Fixed(double y) =>
            new("Fixed ink", "en", "report-font",
                [new(PdfPageSize.Letter, [new(new PdfParagraph("fixed", "A") { Style = style }, new PdfBox(72, y, 468, 10))])]);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ParagraphInkClearsBothHorizontalPageEdges(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(overhang: true)));
        var token = TestContext.Current.CancellationToken;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        foreach (var x in new[] { 0d, 94d })
        {
            using var rejected = new MemoryStream();
            var result = engine.Render(Document(new PdfPage(Size(100, 40),
                [new(new PdfParagraph("fixed-edge", "A") { Style = style }, new PdfBox(x, 5, 6, 10))])), rejected, token);
            Assert.False(result.Succeeded);
            Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
            Assert.Equal(0, rejected.Length);

            using var flowed = new MemoryStream();
            var page = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow(
                [new PdfParagraph("flow-edge", "A") { Style = style }], new PdfInsets(5, 94 - x, 0, x)));
            Assert.Equal(1, engine.Render(Document(page), flowed, token).PageCount);
            var matrix = Assert.Single(new PdfInspector(flowed.ToArray()).Operations(0), op => op.Name == "Tm");
            Assert.Equal(x == 0 ? 1 : 93, PdfInspector.Number(matrix.Operands[4]));
        }

        static PdfDocument Document(PdfPage page) => new("Horizontal ink edge", "en", "report-font", [page]);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void QuadraticControlPointOutsideThePageDoesNotRejectFittingInk(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, Padding = new PdfInsets(0) };
        var paragraph = new PdfParagraph("curve", "A") { Style = style };
        var page = new PdfPage(Size(100, 40), [new(paragraph, new PdfBox(96, 12, 4, 10))]);
        var document = new PdfDocument("Curved ink edge", "en", "report-font", [page]);
        foreach (var face in new[]
        {
            TrueTypeFixture.Create(raisedA: true, aAdvance: 400, curvedA: true),
            TrueTypeFixture.Create(raisedA: true, aAdvance: 400, curvedA: true, wrapA: true),
            TrueTypeFixture.Create(aAdvance: 400, curvePoints: 256),
            TrueTypeFixture.Create(aAdvance: 400, curvePoints: 257)
        })
        {
            var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(face));
            using var output = new MemoryStream();
            Assert.True(engine.Render(document, output, TestContext.Current.CancellationToken).Succeeded);
            var matrix = Assert.Single(new PdfInspector(output.ToArray()).Operations(0), op => op.Name == "Tm");
            Assert.Equal(96, PdfInspector.Number(matrix.Operands[4]));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void RetracedEdgesOutsideThePageDoNotRejectFittingInk(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, Padding = new PdfInsets(0) };
        var paragraph = new PdfParagraph("retrace", "A") { Style = style };
        var page = new PdfPage(Size(100, 40), [new(paragraph, new PdfBox(98, 12, 2, 10))]);
        var document = new PdfDocument("Retraced ink edge", "en", "report-font", [page]);
        foreach (var outline in new[] { TrueTypeFixture.RetracePath.Straight, TrueTypeFixture.RetracePath.SplitStraight,
                     TrueTypeFixture.RetracePath.SplitQuadratic })
        {
            var font = new LayoutFont(TrueTypeFixture.Create(aAdvance: 125, retrace: outline));
            var engine = new PdfEngine(new PdfEngineOptions(version), font);
            using var output = new MemoryStream();
            Assert.True(engine.Render(document, output, TestContext.Current.CancellationToken).Succeeded);
            var matrix = Assert.Single(new PdfInspector(output.ToArray()).Operations(0), op => op.Name == "Tm");
            Assert.Equal(98, PdfInspector.Number(matrix.Operands[4]));
        }
        foreach (var points in new[] { 255, 257 })
        {
            var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(
                aAdvance: 125, retrace: TrueTypeFixture.RetracePath.Straight, retracePoints: points)));
            using var output = new MemoryStream();
            Assert.True(engine.Render(document, output, TestContext.Current.CancellationToken).Succeeded);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void PhysicalGlyphFitUsesTheSerializedTextMatrix(PdfVersion version)
    {
        var overhang = new LayoutFont(TrueTypeFixture.Create(overhang: true));
        var raised = new LayoutFont(TrueTypeFixture.Create(raisedA: true));
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, Padding = new PdfInsets(0) };
        Check(overhang, 40.00000051, 20, 28.10000149, style, null);
        Check(overhang, 40.00000149, 20, 28.10000149, style, 1.9);
        Check(raised, 40.00000049, 20, 9.59999951, style, null);
        Check(raised, 39.99999951, 20, 9.59999951, style, 20.4);
        var small = style with { FontSize = 10.000002 };
        Check(overhang, 50, 1.0000002, 12, small, null);
        Check(overhang, 50, 1.000001, 12, small, 27.999998);
        Check(overhang, 50, 92.9999986, 12, small, null);
        Check(overhang, 50, 92.999998, 12, small, 27.999998);

        void Check(LayoutFont font, double height, double x, double y, PdfStyle options, double? baseline)
        {
            var engine = new PdfEngine(new PdfEngineOptions(version), font);
            var page = new PdfPage(Size(100, height), [new(new PdfParagraph("ink", "A") { Style = options }, new(x, y, 6.5, 10.000002))]);
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Serialized ink edge", "en", "report-font", [page]), output,
                TestContext.Current.CancellationToken);
            if (baseline is null)
            {
                Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
                return;
            }
            Assert.True(result.Succeeded);
            var matrix = Assert.Single(new PdfInspector(output.ToArray()).Operations(0), op => op.Name == "Tm");
            Assert.Equal(baseline.Value, PdfInspector.Number(matrix.Operands[5]));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FlowReevaluatesTheSerializedBaselineOnTheNextPage(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 18.09999862, Padding = new PdfInsets(0) };
        var seed = new PdfParagraph("seed", "V") { Style = style };
        var next = new PdfParagraph("next", "A") { Style = style with { FontSize = 10.000002, ParagraphSpacing = 0 } };
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(overhang: true)));
        foreach (var nextBlock in new PdfBlock[] { next, new PdfStack("stack", [next]) })
        {
            foreach (var (height, pages, baseline) in new[]
            {
                (39.99999, 2, 29.999988), (40.00000051, 2, 29.999999), (40.00000149, 1, 1.900001)
            })
            {
                var flow = new PdfPageFlow([seed, nextBlock], new PdfInsets(0));
                var document = new PdfDocument("Flow origin rounding", "en", "report-font", [new PdfPage(Size(100, height), [], Flow: flow)]);
                using var output = new MemoryStream();
                var result = engine.Render(document, output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                Assert.Equal(pages, result.PageCount);
                var text = new PdfInspector(output.ToArray()).Operations(pages - 1).Last(op => op.Name == "Tm");
                Assert.Equal(baseline, PdfInspector.Number(text.Operands[5]));
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AContinuationLineReflowsWhenItsSerializedBaselineWouldClip(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10.000001, LineSpacing = 1.00000004, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var flow = new PdfPageFlow([new PdfParagraph("body", "A\nA") { Style = style }], new PdfInsets(0));
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(overhang: true)));
        foreach (var (height, pages, baseline) in new[]
        {
            (21.9000024, 2, 11.900001), (21.9000027, 2, 11.900002), (21.90000299, 1, 1.900001)
        })
        {
            var document = new PdfDocument("Continuation rounding", "en", "report-font", [new PdfPage(Size(100, height), [], Flow: flow)]);
            using var output = new MemoryStream();
            var result = engine.Render(document, output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            Assert.Equal(pages, result.PageCount);
            var final = new PdfInspector(output.ToArray()).Operations(pages - 1).Last(op => op.Name == "Tm");
            Assert.Equal(baseline, PdfInspector.Number(final.Operands[5]));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ZeroMarginFooterMovesInwardToARepresentableBaseline(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10.000001, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(overhang: true)));
        var flow = new PdfPageFlow([new PdfParagraph("first", "V")], new PdfInsets(0), Footer: "A");
        var document = new PdfDocument("Footer origin rounding", "en", "report-font", [new PdfPage(Size(100, 40), [], Flow: flow)],
            new PdfTheme { Roles = ImmutableDictionary<string, PdfStyle>.Empty.Add("Footer", style) });
        using var output = new MemoryStream();
        var result = engine.Render(document, output, TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
        Assert.Equal(1, result.PageCount);
        var footer = new PdfInspector(output.ToArray()).Operations(0).Last(op => op.Name == "Tm");
        Assert.Equal(1.900001, PdfInspector.Number(footer.Operands[5]));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void EmittedInkCanFitEvenWhenItsUnroundedBottomExceedsTheMediaBox(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var content = new PdfParagraph("next", "A") { Style = style };
        var seed = new PdfParagraph("seed", "V") { Style = style with { ParagraphSpacing = 18.10000031 } };
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(overhang: true)));
        foreach (var block in new PdfBlock[] { content, new PdfStack("group", [content]) })
        {
            foreach (var flow in new[] { new PdfPageFlow([block], new PdfInsets(28.10000031, 0, 0, 0)),
                new PdfPageFlow([seed, block], new PdfInsets(0)) })
            {
                var page = new PdfPage(Size(100, 40.00000049), [], Flow: flow);
                var document = new PdfDocument("Rounded text inside physical box", "en", "report-font", [page]);
                using var output = new MemoryStream();
                var result = engine.Render(document, output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                Assert.Equal(1, result.PageCount);
                var final = new PdfInspector(output.ToArray()).Operations(0).Last(op => op.Name == "Tm");
                Assert.Equal(1.9, PdfInspector.Number(final.Operands[5]));
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TableHeaderMovesWhenItsEmittedBaselineWouldClip(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var seed = new PdfParagraph("seed", "V") { Style = style with { ParagraphSpacing = 18.57999875 } };
        var table = new PdfTable("table", ["A"], []) { Style = style with { FontSize = 18.000001 } };
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(overhang: true)));
        foreach (var block in new PdfBlock[] { table, new PdfStack("group", [table]) })
        {
            foreach (var (height, count) in new[] { (49.99999, 2), (50d, 2), (50.000001, 1) })
            {
                var page = new PdfPage(Size(100, height), [], Flow: new PdfPageFlow([seed, block], new PdfInsets(0)));
                var document = new PdfDocument("Table origin rounding", "en", "report-font", [page]);
                using var output = new MemoryStream();
                var result = engine.Render(document, output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                Assert.Equal(count, result.PageCount);
                var final = new PdfInspector(output.ToArray()).Operations(count - 1).Last(op => op.Name == "Tm");
                if (height == 50)
                    Assert.Equal(31.999999, PdfInspector.Number(final.Operands[5]));
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void RaisedFlowTextMovesInwardAtTheSerializedTopEdge(PdfVersion version)
    {
        var style = new PdfStyle { Font = "raised", FontSize = 10.000013, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var text = new PdfParagraph("text", "A") { Style = style };
        var table = new PdfTable("table", ["A"], []) { Style = style };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var block in new PdfBlock[] { text, new PdfStack("group", [text]), table, new PdfStack("group", [table]) })
        {
            var page = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([block], new PdfInsets(0)));
            var document = new PdfDocument("Raised text origin rounding", "en", "report-font", [page]);
            using var output = new MemoryStream();
            var result = engine.Render(document, output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            Assert.Equal(1, result.PageCount);
            var paint = Assert.Single(new PdfInspector(output.ToArray()).Operations(0), op => op.Name == "Tm");
            Assert.Equal(20.399974, PdfInspector.Number(paint.Operands[5]));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AdjacentStackGlyphsClearAtTheirActualEmittedOrigins(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10.000002, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0, 0, 0, 3.85) };
        var first = new PdfParagraph("first", "A") { Style = style };
        var raised = new PdfParagraph("raised-text", "A")
        { Style = style with { Font = "raised", FontSize = 10, Padding = new PdfInsets(0) } };
        var stack = new PdfStack("group", [first, raised]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var inset = 0.00000023;
        foreach (var page in new[]
        {
            new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([first, raised], new PdfInsets(0))),
            new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([stack], new PdfInsets(0))),
            new PdfPage(Size(100, 40), [new(stack, new PdfBox(0, inset, 100, 39))]),
            new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow(
                [new PdfRow("row", [new(PdfColumn.Weight(), stack)])], new PdfInsets(inset, 0, 0, 0)))
        })
        {
            var document = new PdfDocument("Adjacent stack outlines", "en", "report-font", [page]);
            using var output = new MemoryStream();
            var result = engine.Render(document, output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            Assert.Equal(1, result.PageCount);
            var baselines = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "Tm")
                .Select(op => PdfInspector.Number(op.Operands[5])).ToArray();
            Assert.Equal(new[] { 29.999998, 8.499997 }, baselines);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void EmittedTopInkFitsWithoutAnUnnecessaryFlowShift(PdfVersion version)
    {
        var style = new PdfStyle { Font = "raised", FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var text = new PdfParagraph("text", "A") { Style = style };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var block in new PdfBlock[] { text, new PdfStack("group", [text]) })
        {
            foreach (var (top, fits) in new[] { (9.5999994, false), (9.5999997, true), (9.6, true) })
            {
                var page = new PdfPage(Size(100, top + 10), [], Flow: new PdfPageFlow([block], new PdfInsets(top, 0, 0, 0)));
                var document = new PdfDocument("Rounded top contact", "en", "report-font", [page]);
                using var output = new MemoryStream();
                var result = engine.Render(document, output, TestContext.Current.CancellationToken);
                if (!fits)
                {
                    Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                    Assert.Equal(0, output.Length);
                    continue;
                }
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                Assert.Equal(1, result.PageCount);
                var paint = Assert.Single(new PdfInspector(output.ToArray()).Operations(0), op => op.Name == "Tm");
                Assert.Equal(0, PdfInspector.Number(paint.Operands[5]));
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void EmittedBodyAndFooterInkMustNotOverlap(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10.000002, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0, 0, 0, 3.85) };
        var footer = style with { Font = "raised", FontSize = 10, LineSpacing = 1.5, Padding = new PdfInsets(0) };
        var theme = new PdfTheme { Roles = ImmutableDictionary<string, PdfStyle>.Empty.Add("Footer", footer) };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var text = new PdfParagraph("text", "A") { Style = style };
        foreach (var block in new PdfBlock[] { text, new PdfStack("group", [text]) })
        {
            foreach (var (margin, fits) in new[] { (1.49999656, true), (1.49999756, false), (1.49999856, false) })
            {
                var flow = new PdfPageFlow([block], new PdfInsets(margin, 0, 0, 0), Footer: "A");
                var page = new PdfPage(Size(100, 38), [], Flow: flow);
                var document = new PdfDocument("Body ink clearance", "en", "report-font", [page], theme);
                using var output = new MemoryStream();
                var result = engine.Render(document, output, TestContext.Current.CancellationToken);
                if (!fits)
                {
                    Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                    Assert.Equal(0, output.Length);
                    continue;
                }
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var baselines = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "Tm")
                    .Select(op => PdfInspector.Number(op.Operands[5]));
                Assert.Equal(new[] { 26.500001, 5 }, baselines);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void EmittedGlyphClearsThePrecedingTableSurface(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0 };
        var table = new PdfTable("table", [""], []) { Style = style with { TableHeaderFill = new(0, 0, 0) } };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var (size, baseline) in new[] { (10d, 22.4), (10.000012, 22.399976), (10.000013, 22.399974) })
        {
            var text = new PdfParagraph("raised-text", "A") { Style = style with { Font = "raised", FontSize = size } };
            foreach (var content in new[] { ImmutableArray.Create<PdfBlock>(table, text),
                ImmutableArray.Create<PdfBlock>(new PdfStack("group", [table, text])) })
            {
                var page = new PdfPage(Size(100, 60), [], Flow: new PdfPageFlow(content, new PdfInsets(0)));
                var document = new PdfDocument("Exact emitted surface clearance", "en", "report-font", [page]);
                using var output = new MemoryStream();
                var result = engine.Render(document, output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var operations = new PdfInspector(output.ToArray()).Operations(0);
                Assert.Equal(42, PdfInspector.Number(Assert.Single(operations, op => op.Name == "re").Operands[1]));
                Assert.Equal(baseline, PdfInspector.Number(Assert.Single(operations, op => op.Name == "Tm").Operands[5]));
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AKeptHeadingUsesTheEmittedSeparationToChooseAPage(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10.000002, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var heading = new PdfHeading("heading", 1, "A") { Style = style with { Padding = new PdfInsets(0, 0, 0, 3.85) } };
        var next = new PdfParagraph("next", "A") { Style = style with { Font = "raised", FontSize = 10 } };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var (spacing, pages) in new[] { (.4999974, 1), (.4999976, 2), (.4999977, 2) })
        {
            var seed = new PdfParagraph("seed", "V") { Style = style with { FontSize = 8, ParagraphSpacing = spacing } };
            var page = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([seed, heading, next], new PdfInsets(0)));
            var document = new PdfDocument("Exact fit of a heading and following text", "en", "report-font", [page]);
            using var output = new MemoryStream();
            var result = engine.Render(document, output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            Assert.Equal(pages, result.PageCount);
            var pdf = new PdfInspector(output.ToArray());
            if (pages == 2)
            {
                Assert.Single(pdf.Operations(0), op => op.Name == "Tm");
                Assert.Equal(2, pdf.Operations(1).Count(op => op.Name == "Tm"));
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AKeptHeadingIsRemeasuredAtTheFreshPageOrigin(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10.000002, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var seed = new PdfParagraph("seed", "V") { Style = style with { FontSize = 8, ParagraphSpacing = .0000004 } };
        var heading = new PdfHeading("heading", 1, "A") { Style = style with { Padding = new PdfInsets(0, 0, 0, 3.85) } };
        var next = new PdfParagraph("next", "A") { Style = style with { Font = "raised", FontSize = 10 } };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var (height, fits) in new[] { (31.5000024, false), (31.5000028, true), (31.5000031, true) })
        {
            var page = new PdfPage(Size(100, height), [], Flow: new PdfPageFlow([seed, heading, next], new PdfInsets(0)));
            var document = new PdfDocument("A heading kept on a fresh page", "en", "report-font", [page]);
            using var output = new MemoryStream();
            var result = engine.Render(document, output, TestContext.Current.CancellationToken);
            if (!fits)
            {
                Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
                continue;
            }
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            Assert.Equal(2, result.PageCount);
            var pdf = new PdfInspector(output.ToArray());
            Assert.Single(pdf.Operations(0), op => op.Name == "Tm");
            Assert.Equal(new double[] { 21.500001, 0 }, pdf.Operations(1).Where(op => op.Name == "Tm")
                .Select(op => PdfInspector.Number(op.Operands[5])));
        }

        var descender = new PdfParagraph("descender", "A") { Style = style with { FontSize = 20 } };
        var shifted = new PdfPage(Size(100, 52.4000018), [], Flow: new PdfPageFlow([descender, heading, next], new PdfInsets(0)));
        using var shiftedOutput = new MemoryStream();
        var shiftedResult = engine.Render(new PdfDocument("A heading shifted by preceding ink", "en", "report-font", [shifted]),
            shiftedOutput, TestContext.Current.CancellationToken);
        Assert.True(shiftedResult.Succeeded, string.Join(", ", shiftedResult.Diagnostics));
        Assert.Equal(2, shiftedResult.PageCount);
        var shiftedPdf = new PdfInspector(shiftedOutput.ToArray());
        Assert.Single(shiftedPdf.Operations(0), op => op.Name == "Tm");
        Assert.Equal(new double[] { 42.4, 20.899999 }, shiftedPdf.Operations(1).Where(op => op.Name == "Tm")
            .Select(op => PdfInspector.Number(op.Operands[5])));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void KeptNestedContentIsRemeasuredAfterHeadingInkShiftsIt(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10.000002, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var heading = new PdfHeading("heading", 1, "A") { Style = style with { FontSize = 30.000002 } };
        var first = new PdfParagraph("first", "A") { Style = style };
        var second = new PdfParagraph("second", "A") { Style = style with { Font = "raised", FontSize = 10.000013 } };
        var flow = new PdfPageFlow([heading, new PdfStack("group", [first, second])], new PdfInsets(.00000044, 0, 0, 5));
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var (height, fits) in new[] { (64.300028, false), (64.30002925, false), (64.3000298, false), (64.300030, true) })
        {
            var document = new PdfDocument("A heading keeps a shifted nested stack together", "en", "report-font",
                [new PdfPage(Size(100, height), [], Flow: flow)]);
            using var output = new MemoryStream();
            var result = engine.Render(document, output, TestContext.Current.CancellationToken);
            if (fits)
            {
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                Assert.Equal(1, result.PageCount);
                Assert.Equal(3, new PdfInspector(output.ToArray()).Operations(0).Count(op => op.Name == "Tm"));
                continue;
            }
            Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
            Assert.Equal(0, output.Length);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FollowingTextClearsTheEmittedTableHeaderGlyph(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 18, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0, 0, 0, 4.650003), BorderWidth = 0 };
        var table = new PdfTable("table", ["A"], []) { Style = style };
        var text = new PdfParagraph("raised-text", "A")
        { Style = style with { Font = "raised", FontSize = 10.000013, Padding = new PdfInsets(0) } };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var content in new[] { ImmutableArray.Create<PdfBlock>(table, text),
            ImmutableArray.Create<PdfBlock>(new PdfStack("group", [table, text])) })
        {
            var page = new PdfPage(Size(100, 60), [], Flow: new PdfPageFlow(content, new PdfInsets(.00000051, 0, 0, 0)));
            var document = new PdfDocument("Table header and following ink", "en", "report-font", [page]);
            using var output = new MemoryStream();
            var result = engine.Render(document, output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var positions = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "Tm")
                .Select(op => PdfInspector.Number(op.Operands[5])).ToArray();
            Assert.Equal(new[] { 41.999999, 18.979973 }, positions);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TheEmittedTableTopDeterminesWhetherItsFillMustPaintBehindText(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0 };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var (spacing, border, underlay) in new[]
        {
            (1.9000001, 0d, true), (1.9000004, 0d, true), (1.9000006, 0d, false),
            (1.9000004, .6000006, true), (1.9000006, .6000006, false)
        })
        {
            var table = new PdfTable("table", [""], [])
            { Style = style with { TableHeaderFill = new(255, 255, 255), BorderColor = new(255, 255, 255), BorderWidth = border } };
            var text = new PdfParagraph("prior", "A")
            { Style = style with { FontSize = 10.000002, Padding = new PdfInsets(0, 0, 0, 3.85), ParagraphSpacing = spacing } };
            var stack = new PdfStack("group", [text, table]);
            foreach (var content in new[]
            {
                ImmutableArray.Create<PdfBlock>(text, table),
                ImmutableArray.Create<PdfBlock>(text, new PdfStack("table-group", [table])),
                ImmutableArray.Create<PdfBlock>(stack),
                ImmutableArray.Create<PdfBlock>(new PdfRow("row", [new(PdfColumn.Weight(), stack)]))
            })
            {
                var page = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow(content, new PdfInsets(0)));
                var document = new PdfDocument("Rounded surface underlay", "en", "report-font", [page]);
                using var output = new MemoryStream();
                var result = engine.Render(document, output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var pdf = new PdfInspector(output.ToArray());
                Assert.Equal("Tm", pdf.Operations(0).First(op => op.Name is "re" or "Tm").Name);
                Assert.Equal(underlay, HasGlyphProtection(pdf));
                var rectangles = pdf.Operations(0).Where(op => op.Name == "re").Select(op => op.Operands).ToArray();
                Assert.NotEmpty(rectangles);
                double Top(object[] operands) => PdfInspector.Number(operands[1]) + PdfInspector.Number(operands[3]);
                Assert.All(rectangles, rectangle => Assert.True(Top(rectangle) <= Top(rectangles[0]) + 1e-10));
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AutomaticGroupsPreserveEarlierInkAcrossTableSurfaces(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0 };
        var text = new PdfParagraph("prior", "A") { Style = style };
        var table = new PdfTable("table", [""], []) { Style = style with { TableHeaderFill = new(255, 255, 255) } };
        var section = new PdfSection("holder", [new PdfPlacement(table with { Headers = ["V"] }, new PdfBox(0, 0, 90, 18))]);
        var row = new PdfRow("row", [new(PdfColumn.Fixed(6), text), new(PdfColumn.Weight(), table)]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var low = new PdfParagraph("low", "V") { Style = style with { FontSize = 1, Padding = new PdfInsets(12, 0, 0, 0) } };
        var thirdCell = new PdfRow("three-cells", [new(PdfColumn.Fixed(6), text), new(PdfColumn.Fixed(.6), low), new(PdfColumn.Weight(), table)]);
        var secondSection = section with
        {
            Children = [new PdfPlacement(table, new PdfBox(0, 0, 89, 18)),
                new PdfPlacement(new PdfParagraph("second", "V") { Style = style }, new PdfBox(50, 20, 20, 12))]
        };
        var sectionCell = new PdfRow("section-cell", [new(PdfColumn.Fixed(6), text), new(PdfColumn.Weight(), secondSection)]);
        foreach (var content in new[] { ImmutableArray.Create<PdfBlock>(text, section), ImmutableArray.Create<PdfBlock>(row),
            ImmutableArray.Create<PdfBlock>(thirdCell), ImmutableArray.Create<PdfBlock>(sectionCell) })
        {
            var page = new PdfPage(Size(101, 40), [], Flow: new PdfPageFlow(content, new PdfInsets(0, 0, 0, 5)));
            var document = new PdfDocument("Keep ink across group surfaces", "en", "report-font", [page]);
            using var output = new MemoryStream();
            var result = engine.Render(document, output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var pdf = new PdfInspector(output.ToArray());
            var paint = pdf.Operations(0).Where(op => op.Name is "re" or "Tm").ToArray();
            Assert.Equal("Tm", paint[0].Name);
            Assert.True(HasGlyphProtection(pdf));
            Assert.Single(paint, op => op.Name == "Tm" && PdfInspector.Number(op.Operands[4]) == 5 && PdfInspector.Number(op.Operands[5]) == 30);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ARelocatedSectionStillProtectsItsOwnTextFromLaterRows(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0 };
        var head = new PdfParagraph("leading", "V") { Style = style };
        var inside = new PdfParagraph("inside", "A") { Style = style };
        var blank = new PdfTable("inner-table", [""], []) { Style = style with { TableHeaderFill = new(255, 255, 255) } };
        var section = new PdfSection("holder",
            [new PdfPlacement(blank, new PdfBox(0, 0, 6, 18)), new PdfPlacement(inside, new PdfBox(0, 18, 6, 10))]);
        var last = new PdfTable("last-table", [""], [[""]]) { Style = blank.Style with { TableFill = new(255, 255, 255) } };
        var row = new PdfRow("row", [new(PdfColumn.Fixed(6), head), new(PdfColumn.Fixed(6), section), new(PdfColumn.Weight(), last)]);
        var page = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([row], new PdfInsets(0, 0, 0, 5)));
        var document = new PdfDocument("A relocated group preserves its foreground ink", "en", "report-font", [page]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        using var output = new MemoryStream();
        var result = engine.Render(document, output, TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
        var pdf = new PdfInspector(output.ToArray());
        var paint = pdf.Operations(0).Where(op => op.Name is "re" or "Tm").ToArray();
        var insideIndex = Array.FindIndex(paint, op => op.Name == "Tm" && PdfInspector.Number(op.Operands[4]) == 11);
        var bodyIndex = Array.FindIndex(paint, op => op.Name == "re" && PdfInspector.Number(op.Operands[1]) == 4);
        Assert.True(insideIndex >= 0 && bodyIndex > insideIndex);
        Assert.True(HasGlyphProtection(pdf));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AnUnrelatedTableDoesNotPullSectionInkBehindAnEarlierFill(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0,
            TableHeaderFill = new(255, 255, 255) };
        var first = new PdfTable("first", ["V"], []) { Style = style };
        var distant = new PdfTable("distant", [""], []) { Style = style };
        var text = new PdfParagraph("inside", "A") { Style = style };
        var section = new PdfSection("holder",
            [new PdfPlacement(distant, new PdfBox(10, 0, 70, 18)), new PdfPlacement(text, new PdfBox(0, 0, 6, 10))]);
        var row = new PdfRow("row", [new(PdfColumn.Fixed(6), first), new(PdfColumn.Weight(), section)]);
        var page = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([row], new PdfInsets(0, 0, 0, 5)));
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        using var output = new MemoryStream();
        var result = engine.Render(new PdfDocument("A distant table cannot change neighboring ink order", "en", "report-font", [page]),
            output, TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
        var paint = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name is "re" or "Tm").ToArray();
        Assert.Equal(new[] { "re", "Tm", "re", "Tm" }, paint.Select(op => op.Name));
        Assert.Equal(5, PdfInspector.Number(paint[0].Operands[0]));
        Assert.Equal(11, PdfInspector.Number(paint[^1].Operands[4]));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, 0, 11, false)]
    [InlineData(PdfVersion.Pdf17, 0, 20, false)]
    [InlineData(PdfVersion.Pdf17, 2, 12.2, true)]
    [InlineData(PdfVersion.Pdf17, 2, 12.3, false)]
    [InlineData(PdfVersion.Pdf20, 0, 11, false)]
    [InlineData(PdfVersion.Pdf20, 0, 20, false)]
    [InlineData(PdfVersion.Pdf20, 2, 12.2, true)]
    [InlineData(PdfVersion.Pdf20, 2, 12.3, false)]
    public void ATableSurfaceProtectsOverlappingInkWithoutReorderingLetters(PdfVersion version, double firstPadding, double tableY, bool underlay)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0,
            TableHeaderFill = new(255, 255, 255) };
        var first = new PdfTable("first", ["A"], []) { Style = style with { Padding = new PdfInsets(firstPadding, 0, 0, 0) } };
        var foreground = new PdfParagraph("foreground", "A") { Style = style with { TextColor = new(230, 32, 54) } };
        var later = new PdfTable("later", [""], []) { Style = style };
        var section = new PdfSection("holder",
            [new PdfPlacement(foreground, new PdfBox(0, 0, 6, 10)), new PdfPlacement(later, new PdfBox(0, tableY, 70, 18))]);
        var row = new PdfRow("row", [new(PdfColumn.Fixed(6), first), new(PdfColumn.Weight(), section)]);
        var page = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([row], new PdfInsets(0, 0, 0, 5)));
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        using var output = new MemoryStream();
        var result = engine.Render(new PdfDocument("Preserve overlapping glyph colors", "en", "report-font", [page]),
            output, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
        var pdf = new PdfInspector(output.ToArray());
        var paint = pdf.Operations(0).Where(op => op.Name is "re" or "Tm").ToArray();
        Assert.Equal(new[] { "re", "Tm", "Tm", "re" }, paint.Select(op => op.Name));
        Assert.Equal(underlay, HasGlyphProtection(pdf));
        Assert.Equal(new double[] { 5, 11 }, paint.Where(op => op.Name == "Tm").Select(op => PdfInspector.Number(op.Operands[4])));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TheLastEmittedCellEdgeDecidesWhetherToUnderlayTheRow(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0,
            TableHeaderFill = new(255, 255, 255) };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var (left, overlaps) in new[] { (12d, true), (12.000001, true), (12.000002, false) })
        {
            var earlier = new PdfParagraph("earlier", "A") { Style = style with { Padding = new PdfInsets(0, 0, 0, left) } };
            var table = new PdfTable("table", ["", ""], [], [PdfColumn.Fixed(5.0000006), PdfColumn.Fixed(6.0000014)]) { Style = style };
            foreach (var blocks in new[] { ImmutableArray.Create<PdfBlock>(earlier, table),
                ImmutableArray.Create<PdfBlock>(new PdfStack("group", [earlier, table])) })
            {
                var page = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow(blocks, new PdfInsets(0)));
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Use the last rounded table cell", "en", "report-font", [page]),
                    output, TestContext.Current.CancellationToken);

                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var pdf = new PdfInspector(output.ToArray());
                var paint = pdf.Operations(0).Where(op => op.Name is "re" or "Tm").ToArray();
                Assert.Equal(new[] { "Tm", "re", "re" }, paint.Select(op => op.Name));
                Assert.Equal(overlaps, HasGlyphProtection(pdf));
                var last = paint.Last(op => op.Name == "re");
                Assert.Equal(5.000001, PdfInspector.Number(last.Operands[0]));
                Assert.Equal(6.000001, PdfInspector.Number(last.Operands[2]));
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AParagraphReflowsOnlyWhenItCrossesTheLastEmittedCellEdge(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0 };
        var table = new PdfTable("table", ["", ""], [], [PdfColumn.Fixed(5.0000006), PdfColumn.Fixed(6.0000014)]) { Style = style };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var (left, expectedPages) in new[] { (11d, 2), (11.000001, 2), (11.000002, 1) })
        {
            var later = new PdfParagraph("later", "A") { Style = style with { Font = "raised", Padding = new PdfInsets(0, 0, 0, left) } };
            var page = new PdfPage(Size(100, 28), [], Flow: new PdfPageFlow([table, later], new PdfInsets(0)));
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Reflow at the rounded cell edge", "en", "report-font", [page]),
                output, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            Assert.Equal(expectedPages, result.PageCount);
            var pdf = new PdfInspector(output.ToArray());
            var text = Assert.Single(pdf.Operations(expectedPages - 1), op => op.Name == "Tm");
            Assert.Equal(left, PdfInspector.Number(text.Operands[4]));
            if (expectedPages == 2)
                Assert.DoesNotContain(pdf.Operations(0), op => op.Name == "Tm");
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ATableRowProtectsThePrecedingHeaderInFixedAndFlowingGroups(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var padding in new[] { 0d, 5d })
        {
            var style = new PdfStyle { FontSize = 20.000002, LineSpacing = 1, ParagraphSpacing = 0,
                Padding = new PdfInsets(0, 0, 0, padding), BorderWidth = 0 };
            var table = new PdfTable("table", ["A"], [[""]]) { Style = style };
            var size = Size(100, 100);
            var margins = new PdfInsets(0, 0, 0, 5);
            var pages = new[]
            {
                new PdfPage(size, [new PdfPlacement(table, new PdfBox(5, 0, 95, 80))]),
                new PdfPage(size, [], Flow: new PdfPageFlow([new PdfStack("stack", [table])], margins)),
                new PdfPage(size, [], Flow: new PdfPageFlow([table], margins))
            };
            foreach (var page in pages)
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Preserve a preceding table header", "en", "report-font", [page]),
                    output, TestContext.Current.CancellationToken);

                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var pdf = new PdfInspector(output.ToArray());
                var paint = pdf.Operations(0);
                var text = Assert.Single(paint, op => op.Name == "Tm");
                var body = paint.Last(op => op.Name == "re");
                Assert.Equal(new[] { padding + 5, 79.999998 }, text.Operands.Skip(4).Select(PdfInspector.Number));
                Assert.Equal(new[] { 5, 56.199996, 95, 20.000002 }, body.Operands.Select(PdfInspector.Number));
                Assert.Equal(padding > 0, HasGlyphProtection(pdf));
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void EmptyFlowAllowsDecorationsToUseAllOfTheAvailableHeight(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var theme = new PdfTheme { Defaults = style };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var (height, content, fits) in new[]
        {
            (39.999999, ImmutableArray<PdfBlock>.Empty, false),
            (40d, ImmutableArray<PdfBlock>.Empty, true),
            (40.000001, ImmutableArray<PdfBlock>.Empty, true),
            (40d, ImmutableArray.Create<PdfBlock>(new PdfParagraph("body", "V")), false),
            (40.000001, ImmutableArray.Create<PdfBlock>(new PdfParagraph("body", "V")), false)
        })
        {
            var page = new PdfPage(Size(120, height), [], Flow: new PdfPageFlow(content, new PdfInsets(10), Header: "A", Footer: "V"))
            { Label = "Reserved" };
            var document = new PdfDocument("Preserve an empty reserved leaf", "en", "report-font", [page], theme);
            using var output = new MemoryStream();
            var result = engine.Render(document, output, TestContext.Current.CancellationToken);

            if (!fits)
            {
                Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
                continue;
            }
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            Assert.Equal(1, result.PageCount);
            var pdf = new PdfInspector(output.ToArray());
            var matrices = pdf.Operations(0).Where(op => op.Name == "Tm").ToArray();
            Assert.Equal(2, matrices.Length);
            Assert.Equal(height - 20, PdfInspector.Number(matrices[0].Operands[5]), precision: 6);
            Assert.Equal(10, PdfInspector.Number(matrices[1].Operands[5]));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FractionalExactFitsAndPageBreaksAllowAnEmptyBody(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var theme = new PdfTheme { Defaults = style };
        var margins = new PdfInsets(.4, 5, .1, 5);
        foreach (var (height, count) in new[] { (20.499999, 0), (20.5, 2), (20.500001, 2) })
        {
            var page = new PdfPage(Size(120, height), [], Flow: new PdfPageFlow([new PdfPageBreak("break")], margins,
                Header: "V", Footer: "V")) { Label = "Reserved exact" };
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Fractional reserved pages", "en", "report-font", [page], theme),
                output, TestContext.Current.CancellationToken);

            Assert.Equal(count, result.PageCount);
            if (count == 0)
            {
                Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
                continue;
            }
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var pdf = new PdfInspector(output.ToArray());
            for (var index = 0; index < count; index++)
                Assert.Equal(2, pdf.Operations(index).Count(op => op.Name == "Tm"));
        }
        using var bare = new MemoryStream();
        var emptyHeight = new PdfPage(Size(120, 20), [], Flow: new PdfPageFlow([], new PdfInsets(10)));
        var emptyWidth = new PdfPage(Size(20, 120), [], Flow: new PdfPageFlow([new PdfPageBreak("blank")], new PdfInsets(10)));
        var blank = engine.Render(new PdfDocument("Exact blank insets", "en", "report-font", [emptyHeight, emptyWidth]),
            bare, TestContext.Current.CancellationToken);
        Assert.True(blank.Succeeded, string.Join(", ", blank.Diagnostics));
        Assert.Equal(3, blank.PageCount);
        var blankPdf = new PdfInspector(bare.ToArray());
        for (var index = 0; index < blank.PageCount; index++)
            Assert.Empty(blankPdf.Operations(index));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void RaisedTableInkClearsTheEmittedEdgeOfThePreviousRow(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10.000013, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0 };
        var raised = style with { Font = "raised" };
        var earlier = new PdfTable("earlier", [""], []) { Style = style };
        var later = new PdfTable("later", ["A"], []) { Style = raised };
        var joined = new PdfTable("joined", [""], [["A"]]) { Style = raised };
        var row = new PdfRow("row", [new(PdfColumn.Weight(), joined)]) { Style = raised };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var size = Size(120, 100);
        var margins = new PdfInsets(0, 0, 0, 5);
        var pages = new[]
        {
            new PdfPage(size, [], Flow: new PdfPageFlow([earlier, later], margins)),
            new PdfPage(size, [], Flow: new PdfPageFlow([earlier, new PdfStack("stack", [later])], margins)),
            new PdfPage(size, [], Flow: new PdfPageFlow([joined], margins)),
            new PdfPage(size, [], Flow: new PdfPageFlow([new PdfStack("stack", [joined])], margins)),
            new PdfPage(size, [new PdfPlacement(joined, new PdfBox(5, 0, 115, 98))]),
            new PdfPage(size, [], Flow: new PdfPageFlow([row], margins)),
            new PdfPage(size, [new PdfPlacement(row, new PdfBox(5, 0, 115, 98))])
        };
        foreach (var page in pages)
        {
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Raised ink after a table row", "en", "report-font", [page]),
                output, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var paint = new PdfInspector(output.ToArray()).Operations(0);
            var earlierEdge = PdfInspector.Number(paint.First(op => op.Name == "re").Operands[1]);
            var baseline = PdfInspector.Number(Assert.Single(paint, op => op.Name == "Tm").Operands[5]);
            Assert.True(baseline + 1.96 * 10.000013 <= earlierEdge);
            Assert.True(earlierEdge - (baseline + 1.96 * 10.000013) < .000001);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void CellClearanceUsesTheEmittedOriginBeforeSkippingAnInkCheck(PdfVersion version)
    {
        var font = new LayoutFont(TrueTypeFixture.Create(raisedA: true, leftBearing: -100));
        var engine = new PdfEngine(new PdfEngineOptions(version), font);
        var style = new PdfStyle { FontSize = 10.000002, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0 };
        foreach (var (left, pages) in new[] { (12.0000022, 2), (12.0000024, 2), (12.00000251, 1) })
        {
            var table = new PdfTable("table", ["", ""], [], [PdfColumn.Fixed(5.0000006), PdfColumn.Fixed(6.0000014)]) { Style = style };
            var paragraph = new PdfParagraph("paragraph", "A") { Style = style with { Padding = new PdfInsets(0, 0, 0, left) } };
            var page = new PdfPage(Size(100, 28.000002), [], Flow: new PdfPageFlow([table, paragraph], new PdfInsets(0)));
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Rounded glyph origin versus emitted cell edge", "en", "report-font", [page]),
                output, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            Assert.Equal(pages, result.PageCount);
            var pdf = new PdfInspector(output.ToArray());
            var matrix = Assert.Single(pdf.Operations(pages - 1), op => op.Name == "Tm");
            Assert.Equal(pages == 2 ? 12.000002 : 12.000003, PdfInspector.Number(matrix.Operands[4]));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void IdenticalEmittedImageAndVectorPositionsProduceIdenticalGlyphProtection(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 100.000002, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0 };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var earlier = new PdfParagraph("earlier", "A") { Style = style };
        var table = new PdfTable("table", [""], []) { Style = style with { TableHeaderFill = new(4, 215, 100) } };
        var image = new PdfImage("paint", "red-pixel", PdfImageFormat.RawRgb, Width: 1, Height: 1, IsDecorative: true);
        var vector = new PdfArtifact("paint", new PdfVectorPath(
            [PdfVectorStep.Move(0, 0), PdfVectorStep.Line(10, 0), PdfVectorStep.Line(10, 10), PdfVectorStep.Line(0, 10), PdfVectorStep.Close()],
            Fill: new PdfColor(234, 20, 40), Transform: PdfTransform.Identity));
        foreach (var intervening in new PdfBlock[] { image, vector })
        {
            var outputs = new List<byte[]>();
            foreach (var x in new[] { 9.00000135, 9.00000145 })
            {
                var section = new PdfSection("section", [new PdfPlacement(intervening, new PdfBox(x, 95, 10, 10)),
                    new PdfPlacement(table, new PdfBox(0, 20, 250, 180))]);
                var row = new PdfRow("row", [new(PdfColumn.Fixed(61), earlier), new(PdfColumn.Weight(), section)]);
                var page = new PdfPage(Size(500, 300), [], Flow: new PdfPageFlow([row], new PdfInsets(0, 0, 0, 50)));
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Preserve an emitted occluder", "en", "report-font", [page]),
                    output, TestContext.Current.CancellationToken);

                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var bytes = output.ToArray();
                var pdf = new PdfInspector(bytes);
                var resources = PdfInspector.Dictionary(pdf.Pages[0]["Resources"]);
                var overlay = PdfInspector.Dictionary(pdf.Resolve(PdfInspector.Dictionary(resources["XObject"])["PI1"]));
                var states = PdfInspector.Dictionary(PdfInspector.Dictionary(overlay["Resources"])["ExtGState"]);
                var mask = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Resolve(states["GS1"]))["SMask"]);
                var inkMask = PdfInspector.Dictionary(pdf.Resolve(mask["G"]));
                var maskResources = PdfInspector.Dictionary(inkMask["Resources"]);
                var coverageState = Assert.Single(PdfInspector.Dictionary(maskResources["ExtGState"]));
                var coverage = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Resolve(coverageState.Value))["SMask"]);
                Assert.Equal("/Alpha", coverage["S"]);
                var coverageForm = PdfInspector.Dictionary(pdf.Resolve(coverage["G"]));
                var coverageResources = PdfInspector.Dictionary(coverageForm["Resources"]);
                var drawing = Assert.Single(PdfInspector.Dictionary(coverageResources["XObject"]));
                Assert.Equal(drawing.Value, PdfInspector.Dictionary(resources["XObject"])[drawing.Key]);
                outputs.Add(bytes);
            }
            Assert.Equal(outputs[0], outputs[1]);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ADisjointClippedVectorDoesNotConsumeTheGlyphProtectionBudget(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 100.000002, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0 };
        var earlier = new PdfParagraph("earlier", "A") { Style = style };
        var table = new PdfTable("table", [""], []) { Style = style };
        var path = new PdfVectorPath([PdfVectorStep.Move(0, 0), .. Enumerable.Range(1, 64).Select(i => PdfVectorStep.Line(10d * i / 64, 0)),
            PdfVectorStep.Line(10, 10), PdfVectorStep.Line(0, 10), PdfVectorStep.Close()], Fill: new PdfColor(234, 20, 40));
        var localClip = new PdfBox(0, 0, 5, 5);
        var far = new PdfBox(270, 95, 10, 10);
        var near = path with { Clip = localClip, Transform = PdfTransform.Identity };
        var triangle = near with { Steps = [PdfVectorStep.Move(12, 0), PdfVectorStep.Line(12, 12), PdfVectorStep.Line(0, 12), PdfVectorStep.Close()] };
        foreach (var (art, bounds) in new (PdfVectorPath, PdfBox)[]
        {
            (path, far),
            (path with { Transform = PdfTransform.Identity }, far),
            (path with { Transform = new PdfTransform(1, 0, 1, 1, 70), Clip = new PdfBox(0, 0, 10, 10) }, new PdfBox(0, 95, 200, 30)),
            (path with { Transform = new PdfTransform(1, -1, .1, .1, 0, 20), Clip = new PdfBox(0, 0, 10, 10) }, new PdfBox(5, 106, 50, 40)),
            (path with { Transform = new PdfTransform(.8, 1.36, 0, .1), Clip = new PdfBox(0, 0, 10, 10) }, new PdfBox(0, 80, 30, 25)),
            (near, new PdfBox(2, 35, 5, 10)),
            (near with { Opacity = 0.0000004 }, new PdfBox(2, 98, 5, 10)),
            (triangle, new PdfBox(2, 98, 15, 13))
        })
        {
            var (result, content) = Render(art, bounds, art.Steps.Length);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            Assert.True(HasGlyphProtection(new PdfInspector(content)));
        }

        // Moving the clip onto the glyph uses its original path for visible paint and mask coverage.
        var overlap = new PdfBox(2, 98, 5, 10);
        var (limited, incomplete) = Render(near, overlap, 67);
        Assert.False(limited.Succeeded);
        Assert.Equal("VEC002", Assert.Single(limited.Diagnostics).Id);
        Assert.Empty(incomplete);
        var (allowed, complete) = Render(near, overlap, 68);
        Assert.True(allowed.Succeeded, string.Join(", ", allowed.Diagnostics));
        var pdf = new PdfInspector(complete);
        var pageResources = PdfInspector.Dictionary(pdf.Pages[0]["Resources"]);
        var forms = PdfInspector.Dictionary(pageResources["XObject"]);
        var vector = Assert.Single(forms, entry => entry.Key.StartsWith('V'));
        Assert.Contains(pdf.Operations(0), op => op.Name == "Do" && Equals(op.Operands[0], "/" + vector.Key));
        var protection = PdfInspector.Dictionary(pdf.Resolve(forms["PI1"]));
        var protectionResources = PdfInspector.Dictionary(protection["Resources"]);
        var protectionState = Assert.Single(PdfInspector.Dictionary(protectionResources["ExtGState"]));
        var luminosity = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Resolve(protectionState.Value))["SMask"]);
        var mask = PdfInspector.Dictionary(pdf.Resolve(luminosity["G"]));
        var maskResources = PdfInspector.Dictionary(mask["Resources"]);
        var coverageState = Assert.Single(PdfInspector.Dictionary(maskResources["ExtGState"]));
        var alpha = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Resolve(coverageState.Value))["SMask"]);
        Assert.Equal("/Alpha", alpha["S"]);
        var alphaForm = PdfInspector.Dictionary(pdf.Resolve(alpha["G"]));
        var alphaResources = PdfInspector.Dictionary(alphaForm["Resources"]);
        var alphaVector = Assert.Single(PdfInspector.Dictionary(alphaResources["XObject"]));
        Assert.Equal(vector.Value, alphaVector.Value);
        Assert.Equal("/" + alphaVector.Key + " Do\n", System.Text.Encoding.ASCII.GetString(pdf.Payload(alpha["G"])));
        Assert.Equal(66, System.Text.Encoding.ASCII.GetString(pdf.Payload(vector.Value)).Split(" l\n").Length - 1);

        (PdfRenderResult Result, byte[] Content) Render(PdfVectorPath art, PdfBox bounds, int terms)
        {
            var section = new PdfSection("section", [new PdfPlacement(new PdfArtifact("paint", art), bounds),
                new PdfPlacement(table, new PdfBox(0, 20, 250, 180))]);
            var row = new PdfRow("row", [new(PdfColumn.Fixed(61), earlier), new(PdfColumn.Weight(), section)]);
            var page = new PdfPage(Size(500, 300), [], Flow: new PdfPageFlow([row], new PdfInsets(0, 0, 0, 50)));
            var engine = new PdfEngine(new PdfEngineOptions(version,
                limits: new PdfLimits { MaxOperations = 64, MaxVectorTerms = terms }), new FooterInkFonts());
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("The disjoint vector leaves the protected glyph alone", "en", "report-font", [page]),
                output, TestContext.Current.CancellationToken);
            return (result, output.ToArray());
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ATableSurfaceStaysInsideTheEmittedPageBox(PdfVersion version)
    {
        var frame = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = .0000006 };
        var fill = frame with { BorderWidth = 0 };
        PdfPage Page(string id, PdfPageSize size, PdfBox bounds, bool border) => new(size,
            [new(new PdfTable(id, [border ? "A" : ""], []) { Style = border ? frame : fill }, bounds)]);
        PdfTable Grid(string id) => new(id, ["", "", ""], []) { Style = fill };
        var narrow = Size(.000004, 40);
        var rows = new PdfTable("rows", [""], [[""], [""]]) { Style = fill with { FontSize = 18.000000333 } };
        var thick = new PdfTable("rounding-limit", [""], []) { Style = frame with { BorderWidth = .00000150004 } };
        var pages = new[]
        {
            Page("right", Size(100.0000003, 40), new PdfBox(5, 0, 95.0000002, 30), true),
            Page("top", Size(100, 40.0000003), new PdfBox(1, 0, 95, 30), true),
            Page("narrow", Size(.0000014, 40), new PdfBox(.00000065, 0, .0000006, 30), false),
            new PdfPage(narrow, [new(Grid("fixed-columns"), new PdfBox(0, 0, .000004, 30))]),
            new PdfPage(narrow, [], Flow: new PdfPageFlow([Grid("flow-columns")], new PdfInsets(0))),
            new PdfPage(narrow, [], Flow: new PdfPageFlow([new PdfStack("grid-stack", [Grid("stacked-columns")])], new PdfInsets(0))),
            new PdfPage(Size(20, 60), [], Flow: new PdfPageFlow([rows], new PdfInsets(0))),
            new PdfPage(Size(.00000149996, 40), [new(thick, new PdfBox(0, 0, .00000149996, 30))])
        };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        using var output = new MemoryStream();
        var result = engine.Render(new PdfDocument("Visible table surfaces at page edges", "en", "report-font", [.. pages]),
            output, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal(new[] { 99.999999, 22, .000001, 18 }, Rectangle(0, 4));
        Assert.Equal(new[] { 1, 39.999999, 95, .000001 }, Rectangle(1, 1));
        Assert.Equal(new[] { 0, 22, .000001, 18 }, Rectangle(2, 0));
        for (var page = 3; page <= 5; page++)
        {
            Assert.Equal(new[] { 0, 22, .000001, 18 }, Rectangle(page, 0));
            Assert.Equal(new[] { .000001, 22, .000002, 18 }, Rectangle(page, 1));
            Assert.Equal(new[] { .000003, 22, .000001, 18 }, Rectangle(page, 2));
        }
        Assert.Equal(new[] { 0d, 42, 20, 18 }, Rectangle(6, 0));
        Assert.Equal(new[] { 0, 23.999999, 20, 18.000001 }, Rectangle(6, 1));
        Assert.Equal(new[] { 0, 5.999999, 20, 18 }, Rectangle(6, 2));
        Assert.Equal(new[] { 0, 22, .000001, 18 }, Rectangle(7, 3));
        Assert.Equal(new[] { 0, 22, .000001, 18 }, Rectangle(7, 4));

        double[] Rectangle(int page, int rectangle) => pdf.Operations(page).Where(operation => operation.Name == "re")
            .ElementAt(rectangle).Operands.Select(PdfInspector.Number).ToArray();
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AdjacentFractionalRowsShareTheirAccumulatedBoundary(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 18.00000075, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id) => new(id, [""], [[""], [""], [""], [""], [""], [""]]) { Style = style };
        var size = Size(20, 300);
        var pages = new PdfPage[]
        {
            new(size, [new(Table("fixed"), new PdfBox(0, 0, 20, 300))]),
            new(size, [], Flow: new PdfPageFlow([Table("flowing")], new PdfInsets(0))),
            new(size, [], Flow: new PdfPageFlow([new PdfStack("stack", [Table("stacked")])], new PdfInsets(0)))
        };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        using var output = new MemoryStream();
        var result = engine.Render(new PdfDocument("Continuous fractional rows", "en", "report-font", [.. pages]),
            output, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
        var pdf = new PdfInspector(output.ToArray());
        for (var index = 0; index < pdf.Pages.Length; index++)
        {
            var rectangles = pdf.Operations(index).Where(op => op.Name == "re")
                .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray()).ToArray();
            Assert.Equal(7, rectangles.Length);
            Assert.All(rectangles.Zip(rectangles.Skip(1)), pair => Assert.Equal(pair.First[1], pair.Second[1] + pair.Second[3]));
            // The authored sixth edge is 191.9999955 points in PDF coordinates.
            Assert.Equal(191.999996m, rectangles[5][1]);
            Assert.Equal(18.000001m, rectangles[6][3]);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AdjacentFractionalTablesInAStackShareTheirAccumulatedBoundary(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 18.00000075, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0, TableHeaderFill = new(0, 0, 0) };
        ImmutableArray<PdfBlock> Tables(string prefix, bool wrapSixth = false, bool wrapInRow = false, bool position = false) =>
            [.. Enumerable.Range(1, 7).Select(number => Entry(prefix, number, wrapSixth, wrapInRow, position))];
        PdfBlock Entry(string prefix, int number, bool wrapSixth, bool wrapInRow, bool position)
        {
            var table = new PdfTable(prefix + number, [""], []) { Style = style };
            if (number != 6 || !wrapSixth)
                return table;
            if (position)
                return new PdfSection(prefix + "-section", [new(table, new PdfBox(0, 0, 300, 18.00000075))]);
            return wrapInRow ? new PdfRow(prefix + "-row", [new(PdfColumn.Weight(), table)])
                : new PdfStack(prefix + "-group", [table]);
        }
        var size = Size(300, 300);
        var pages = new PdfPage[]
        {
            new(size, [new(new PdfStack("fixed-stack", Tables("fixed")), new PdfBox(0, 0, 300, 300))]),
            new(size, [], Flow: new PdfPageFlow([new PdfStack("flow-stack", Tables("flow"))], new PdfInsets(0))),
            new(size, [], Flow: new PdfPageFlow(Tables("direct"), new PdfInsets(0))),
            new(size, [new(new PdfStack("fixed-nested", Tables("fixed-wrap", true)), new PdfBox(0, 0, 300, 300))]),
            new(size, [], Flow: new PdfPageFlow([new PdfStack("flow-nested", Tables("flow-wrap", true, true))], new PdfInsets(0))),
            new(size, [], Flow: new PdfPageFlow(Tables("direct-wrap", true), new PdfInsets(0))),
            new(size, [new(new PdfStack("fixed-positioned", Tables("fixed-section", true, position: true)),
                new PdfBox(0, 0, 300, 300))]),
            new(size, [], Flow: new PdfPageFlow(Tables("flow-section", true, position: true), new PdfInsets(0)))
        };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        using var output = new MemoryStream();
        var result = engine.Render(new PdfDocument("Seven adjoining table fills", "en", "report-font", [.. pages]),
            output, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
        var pdf = new PdfInspector(output.ToArray());
        for (var index = 0; index < pdf.Pages.Length; index++)
        {
            var rectangles = pdf.Operations(index).Where(operation => operation.Name == "re")
                .Select(operation => operation.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray()).ToArray();
            Assert.Equal(7, rectangles.Length);
            Assert.All(rectangles.Zip(rectangles.Skip(1)),
                pair => Assert.Equal(pair.First[1], pair.Second[1] + pair.Second[3]));
            Assert.Equal(191.999996m, rectangles[5][1]);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AdjacentTablesInARowKeepSeparateEmittedPaintIntervals(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id, PdfColor color) => new(id, [""], []) { Style = style with { TableHeaderFill = color } };
        PdfRow Row(string id, PdfColumn third, bool wrap = false, bool wrapInRow = false)
        {
            PdfBlock green = Table(id + "-green", new(40, 200, 40));
            if (wrap)
                green = wrapInRow ? new PdfRow(id + "-green-row", [new(PdfColumn.Weight(), green)])
                    : new PdfStack(id + "-green-stack", [green]);
            return new(id, [new(PdfColumn.Fixed(.0000006), Table(id + "-red", new(230, 40, 40))),
                new(PdfColumn.Fixed(.0000006), green), new(third, Table(id + "-blue", new(40, 40, 230)))]);
        }
        var size = Size(.000004, 40);
        var positioned = Row("positioned", PdfColumn.Fixed(.0000028));
        var middle = positioned.Cells[1];
        positioned = positioned with { Cells = positioned.Cells.SetItem(1, middle with
        {
            Content = new PdfSection("positioned-section", [new(middle.Content, new PdfBox(0, 0, .0000006, 18))])
        }) };
        var pages = new PdfPage[]
        {
            new(size, [new(Row("fixed", PdfColumn.Fixed(.0000028)), new PdfBox(0, 0, .000004, 40))]),
            new(size, [], Flow: new PdfPageFlow([Row("flow", PdfColumn.Weight())], new PdfInsets(0))),
            new(size, [], Flow: new PdfPageFlow([new PdfStack("stack", [Row("nested", PdfColumn.Fixed(.0000028))])],
                new PdfInsets(0))),
            new(size, [new(Row("fixed-wrap", PdfColumn.Fixed(.0000028), true), new PdfBox(0, 0, .000004, 40))]),
            new(size, [], Flow: new PdfPageFlow([Row("flow-wrap", PdfColumn.Weight(), true, true)], new PdfInsets(0))),
            new(size, [], Flow: new PdfPageFlow([new PdfStack("wrap-outer", [Row("nested-wrap", PdfColumn.Fixed(.0000028), true)])],
                new PdfInsets(0))),
            new(size, [new(positioned, new PdfBox(0, 0, .000004, 40))])
        };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        using var output = new MemoryStream();
        var result = engine.Render(new PdfDocument("Narrow neighboring table fills", "en", "report-font", [.. pages]),
            output, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
        var pdf = new PdfInspector(output.ToArray());
        for (var index = 0; index < pdf.Pages.Length; index++)
        {
            var rectangles = pdf.Operations(index).Where(operation => operation.Name == "re")
                .Select(operation => operation.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray()).ToArray();
            Assert.Equal(3, rectangles.Length);
            Assert.Equal(new[] { 0m, 22, .000001m, 18 }, rectangles[0]);
            Assert.Equal(new[] { .000001m, 22, .000001m, 18 }, rectangles[1]);
            Assert.Equal(new[] { .000002m, 22, .000002m, 18 }, rectangles[2]);
        }

        var impossible = new PdfPage(size, [
            new(Row("too-many", PdfColumn.Fixed(.0000006)), new PdfBox(0, 0, .0000018, 40)),
            new(Table("separate", new(0, 0, 0)), new PdfBox(.0000018, 0, .0000022, 40))
        ]);
        using var rejected = new MemoryStream();
        var rejection = engine.Render(new PdfDocument("Disjoint narrow table boxes", "en", "report-font", [impossible]), rejected,
            TestContext.Current.CancellationToken);
        Assert.False(rejection.Succeeded);
        Assert.Equal("LAY005", Assert.Single(rejection.Diagnostics).Id);
        Assert.Equal(0, rejected.Length);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AdjacentPositionedTablesRequireDistinctEmittedIntervals(PdfVersion version)
    {
        var fill = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var size = Size(.000004, 40);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());

        foreach (var wrap in new[] { false, true })
        foreach (var collapse in new[] { false, true })
        {
            double middle = collapse ? .0000006 : .000001;
            double last = collapse ? .0000012 : .000002;
            PdfPlacement Cell(string id, PdfColor color, double x, double width) =>
                new(new PdfTable(id, [""], []) { Style = fill with { TableHeaderFill = color } }, new PdfBox(x, 0, width, 18));
            ImmutableArray<PdfPlacement> cells = [Cell("red", new(230, 40, 40), 0, middle),
                Cell("green", new(40, 200, 40), middle, last - middle), Cell("blue", new(40, 40, 230), last, .000004 - last)];
            var page = new PdfPage(size, wrap ? [new(new PdfSection("section", cells), new PdfBox(0, 0, .000004, 40))] : cells);
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Disjoint positioned tables", "en", "report-font", [page]), output,
                TestContext.Current.CancellationToken);
            if (collapse)
            {
                Assert.False(result.Succeeded);
                Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
                continue;
            }
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var pdf = new PdfInspector(output.ToArray());
            var edges = pdf.Operations(0).Where(operation => operation.Name == "re")
                .Select(operation => (PdfInspector.Number(operation.Operands[0]), PdfInspector.Number(operation.Operands[2])));
            Assert.Equal(new[] { (0d, .000001), (.000001, .000001), (.000002, .000002) }, edges);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void IsolatedPositionedTableKeepsItsPaintIntervalWithDisjointSiblings(PdfVersion version)
    {
        var fill = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0, TableHeaderFill = new(20, 120, 200) };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var token = TestContext.Current.CancellationToken;
        var thin = new PdfPlacement(new PdfTable("thin", [""], []) { Style = fill },
            new PdfBox(48.0000016, 0, .0000006, 18));
        var contact = thin.Box.X + thin.Box.Width;
        PdfPlacement Neighbor(PdfBox box) => new(new PdfTable("neighbor", [""], []) { Style = fill }, box);
        var baseline = Render([thin], false);
        Assert.Equal(new[] { 48.000002, 774, .000001, 18 }, baseline[0]);
        var wrapped = new PdfPlacement(new PdfSection("wrapped", [thin]), new PdfBox(0, 0, 200, 30));
        PdfPlacement WrappedNeighbor(double x) => new(new PdfSection("neighbor-wrapper", [Neighbor(new(x, 0, 25, 18))]),
            new PdfBox(0, 0, 350, 60));

        foreach (var flow in new[] { false, true })
        {
            Assert.Equal(baseline[0], Render([thin, Neighbor(new(120, 0, 25, 18))], flow)[0]);
            Assert.Equal(baseline[0], Render([thin, Neighbor(new(48, 25, 25, 18))], flow)[0]);
            Assert.Empty(Render([thin, Neighbor(new(contact, 0, 25, 18))], flow, rejected: true));
            Assert.Equal(baseline[0], Render([wrapped, Neighbor(new(300, 0, 25, 18))], flow)[0]);
            Assert.Empty(Render([wrapped, Neighbor(new(contact, 0, 25, 18))], flow, rejected: true));
            Assert.Equal(baseline[0], Render([thin, WrappedNeighbor(120)], flow)[0]);
            Assert.Equal(baseline[0], Render([wrapped, WrappedNeighbor(120)], flow)[0]);
            Assert.Equal(baseline[0], Render([WrappedNeighbor(120), thin], flow)[1]);
            Assert.Empty(Render([WrappedNeighbor(contact), thin], flow, rejected: true));

            const double width = .0000006;
            var tall = new PdfPlacement(new PdfSection("vertical-tables", [
                new(thin.Block, new PdfBox(0, 0, width, 18)), Neighbor(new(0, 25, width, 18))]),
                new PdfBox(48.00000065, 0, width, 50));
            double[][] expected = [[48.000001, 774, .000001, 18], [48.000001, 749, .000001, 18]];
            Assert.Equal(expected, Render([tall], flow));
            var disjoint = new PdfPlacement(new PdfTable("disjoint", [""], []) { Style = fill }, new PdfBox(160, 25, 25, 18));
            Assert.Equal(expected, Render([tall, disjoint], flow)[..2]);
            var adjacent = disjoint with { Box = new PdfBox(48.0000013, 25, 25, 18) };
            Assert.Empty(Render([tall, adjacent], flow, rejected: true));
        }

        double[][] Render(ImmutableArray<PdfPlacement> cells, bool flow, bool rejected = false)
        {
            var page = flow
                ? new PdfPage(PdfPageSize.Letter, [], Flow: new PdfPageFlow([new PdfSection("cells", cells)], new PdfInsets(0)))
                : new PdfPage(PdfPageSize.Letter, cells);
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Isolated table paint", "en", "report-font", [page]), output, token);
            if (rejected)
            {
                Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
                return [];
            }
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            return new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                .Select(op => op.Operands.Select(PdfInspector.Number).ToArray()).ToArray();
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void MixedFixedAndFlowTablesCannotBorrowEachOthersPaint(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var token = TestContext.Current.CancellationToken;
        var narrow = new PdfPlacement(new PdfTable("narrow", [""], []) { Style = style with { TableHeaderFill = new(255, 0, 0) } },
            new PdfBox(48.00000065, 0, .0000006, 18));
        var remote = new PdfTable("remote", [""], []) { Style = style };
        var rightBorrowingRow = new PdfPlacement(new PdfRow("right-row", [
            new(PdfColumn.Fixed(narrow.Box.Width), narrow.Block),
            new(PdfColumn.Weight(), new PdfSection("right-remote", [new(remote, new PdfBox(100, 0, 25, 18))]))]),
            new PdfBox(narrow.Box.X, 0, 160, 24));
        var leftBorrowingRow = new PdfPlacement(new PdfRow("left-row", [
            new(PdfColumn.Fixed(28.00000065), new PdfSection("left-remote", [new(remote, new PdfBox(0, 0, 5, 18))])),
            new(PdfColumn.Fixed(narrow.Box.Width), narrow.Block)]), new PdfBox(20, 0, 100, 24));

        foreach (var reverse in new[] { false, true })
        foreach (var collision in new[] { false, true })
        {
            var wide = Neighbor(collision ? 48.0000013 : 48.000003, 25);
            AssertPaint(narrow, wide, reverse, collision, [48.000001, 48.000003]);
            AssertPaint(rightBorrowingRow, wide, reverse, collision, [48.000001, 48.000003, 148.000001]);

            var leftNeighbor = Neighbor(40, collision ? 8.00000060 : 7.999999);
            AssertPaint(leftBorrowingRow, leftNeighbor, reverse, collision, [20, 40, 48]);
        }

        AssertPaint(narrow, Neighbor(40, 8.00000060), false, false, [40, 48.000001]);

        PdfPlacement Neighbor(double x, double width) =>
            new(new PdfTable("wide", [""], []) { Style = style with { TableHeaderFill = new(0, 0, 255) } }, new PdfBox(x, 0, width, 18));

        void AssertPaint(PdfPlacement first, PdfPlacement second, bool reverse, bool collision, double[] expectedStarts)
        {
            var page = new PdfPage(PdfPageSize.Letter, [reverse ? second : first],
                Flow: new PdfPageFlow([new PdfSection("flow", [reverse ? first : second])], new PdfInsets(0)));
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Mixed table paint", "en", "report-font", [page]), output, token);
            if (collision)
            {
                Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
                Assert.True(output.CanWrite);
            }
            else
            {
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                    .Select(op => PdfInspector.Number(op.Operands[0])).Order();
                Assert.Equal(expectedStarts, rectangles);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void IsolatedTableReservesItsRoundedWidthInsideASingleCellRow(PdfVersion version)
    {
        var table = new PdfTable("table", [""], []) { Style = new PdfStyle { FontSize = 10,
            LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0 } };
        var row = new PdfRow("row", [new(PdfColumn.Weight(), table)]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var token = TestContext.Current.CancellationToken;
        var size = Size(300, 60);
        foreach (var (x, width, left, emittedWidth) in new[] {
            (48.00000065, .00000049, 48.000001, 0d), (48.00000065, .0000006, 48.000001, .000001),
            (48.00000065, .0000016, 48.000001, .000001), (48.00000049, .00000049, 48d, 0d) })
        {
            var box = new PdfBox(x, 0, width, 18);
            var inset = new PdfInsets(0, 300 - x - width, 0, x);
            var section = new PdfSection("section", [new(row, new PdfBox(0, 0, width, 18))]);
            PdfPage InFlow(PdfBlock block) => new(size, [], Flow: new PdfPageFlow([block], inset));
            foreach (var page in new[] { InFlow(table), InFlow(row), InFlow(section),
                new PdfPage(size, [new(table, box)]), new PdfPage(size, [new(row, box)]) })
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Isolated narrow table", "en", "report-font", [page]), output, token);
                Assert.True(output.CanWrite);
                if (emittedWidth == 0)
                {
                    Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                    Assert.Equal(0, output.Length);
                    continue;
                }

                Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
                var rectangle = Assert.Single(new PdfInspector(output.ToArray()).Operations(0), op => op.Name == "re");
                Assert.Equal(new[] { left, 42, emittedWidth, 18 }, rectangle.Operands.Select(PdfInspector.Number));
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AdjacentMinimumWidthTablesUseTheSameGridAsTwoColumns(PdfVersion version)
    {
        const double cellWidth = .000001;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var first = new PdfTable("first", [""], []) { Style = style };
        var second = new PdfTable("second", [""], []) { Style = style };
        var third = new PdfTable("third", [""], []) { Style = style };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());

        foreach (var (pageWidth, x, emittedX) in new[] {
            (300d, .0000014999999999999994, .000001), (300d, .000009499999999999995, .000009),
            (300d, .0078145, .007815), (300d, .0078155, .007816),
            (300d, 18.000002499999997, 18.000002),
            (300d, 100.000036500004, 100.000037), (300d, 100.000037500004, 100.000038),
            (14400d, 14300.000037500004, 14300.000038) })
        foreach (var columns in new[] { 2, 3 })
        {
            var size = Size(pageWidth, 60);
            var combined = new PdfTable("combined", [.. Enumerable.Repeat("", columns)], []) { Style = style };
            var middle = x + cellWidth;
            var end = middle + cellWidth;
            foreach (var width in new[] { cellWidth, end - middle, Math.BitDecrement(cellWidth), Math.BitIncrement(cellWidth) })
                if (middle + width == end)
                    CheckPlacements(width);

            void CheckPlacements(double middleWidth)
            {
                ImmutableArray<PdfPlacement> cells = [new(first, new(x, 0, cellWidth, 18)),
                    new(second, new(middle, 0, middleWidth, 18))];
                if (columns == 3)
                    cells = cells.Add(new(third, new(end, 0, cellWidth, 18)));
                PdfPage[] pages = [
                    new(size, [new(combined, new(x, 0, columns * cellWidth, 18))]),
                    new(size, cells), new(size, [.. cells.Reverse()]),
                    new(size, [], Flow: new([new PdfSection("cells", cells)], new PdfInsets(0))),
                    new(size, [cells[0]], Flow: new([new PdfSection("remaining", cells.RemoveAt(0))], new PdfInsets(0)))];
                for (var index = 0; index < pages.Length; index++)
                {
                    using var output = new MemoryStream();
                    var result = engine.Render(new PdfDocument("Adjacent table cells", "en", "report-font", [pages[index]]),
                        output, TestContext.Current.CancellationToken);
                    Assert.True(result.Succeeded,
                        $"x={x:R}, width={middleWidth:R}, {columns} columns, specimen {index}. {string.Join(", ", result.Diagnostics)}");
                    var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                        .Select(op => op.Operands.Select(PdfInspector.Number).ToArray()).OrderBy(op => op[0]).ToArray();
                    Assert.Equal(columns, rectangles.Length);
                    for (var column = 0; column < columns; column++)
                        Assert.Equal(new[] { (double)((decimal)emittedX + column * .000001m), 42, cellWidth, 18 }, rectangles[column]);
                }
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AdjacentMinimumWidthTablesJoinTheNeighboringWideTable(PdfVersion version)
    {
        const double cellWidth = .000001;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var size = Size(300, 60);
        foreach (var (x, emittedX) in new[] {
            (.0000005, .000001m), (.000007499999999999999, .000007m), (.0078145, .007815m) })
        {
            PdfPlacement Cell(string id, double start, double width) =>
                new(new PdfTable(id, [""], []) { Style = style }, new PdfBox(start, 0, width, 18));
            ImmutableArray<PdfPlacement> cells = [Cell("first", x, cellWidth), Cell("second", x + cellWidth, cellWidth),
                Cell("wide", (x + cellWidth) + cellWidth, 12)];
            PdfPage[] pages = [new(size, cells), new(size, [.. cells.Reverse()]),
                new(size, [], Flow: new([new PdfSection("cells", cells)], new PdfInsets(0))),
                new(size, [cells[0], cells[1]], Flow: new([new PdfSection("remaining", [cells[2]])], new PdfInsets(0)))];
            foreach (var page in pages)
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Narrow and wide table cells", "en", "report-font", [page]),
                    output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, $"x={x:R}. {string.Join(", ", result.Diagnostics)}");
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                    .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray())
                    .OrderBy(op => op[0]).ToArray();
                Assert.Equal(3, rectangles.Length);
                Assert.Equal(new[] { emittedX, 42, .000001m, 18 }, rectangles[0]);
                Assert.Equal(new[] { emittedX + .000001m, 42, .000001m, 18 }, rectangles[1]);
                Assert.Equal(emittedX + .000002m, rectangles[2][0]);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void OneMinimumWidthTableKeepsContactsOnBothSides(PdfVersion version)
    {
        const double cellWidth = .000001;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var size = Size(300, 100);
        foreach (var (x, emittedX) in new[] {
            (18.000002499999997, 18.000002m), (.000016499999999999998, .000016m) })
        {
            PdfPlacement Cell(string id, double start, double width) =>
                new(new PdfTable(id, [""], []) { Style = style }, new PdfBox(start, 0, width, 18));
            ImmutableArray<PdfPlacement> cells = [Cell("left", 0, x), Cell("middle", x, cellWidth),
                Cell("right", x + cellWidth, 12)];
            PdfPage[] pages = [new(size, cells), new(size, [.. cells.Reverse()]),
                new(size, [], Flow: new([new PdfSection("cells", cells)], new PdfInsets(0))),
                new(size, [cells[0], cells[1]], Flow: new([new PdfSection("remaining", [cells[2]])], new PdfInsets(0)))];
            foreach (var page in pages)
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Minimum table between two neighbors", "en", "report-font", [page]),
                    output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, $"x={x:R}. {string.Join(", ", result.Diagnostics)}");
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                    .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray())
                    .OrderBy(op => op[0]).ToArray();
                Assert.Equal(3, rectangles.Length);
                Assert.Equal(new[] { 0m, 82, emittedX, 18 }, rectangles[0]);
                Assert.Equal(new[] { emittedX, 82, .000001m, 18 }, rectangles[1]);
                Assert.Equal(emittedX + .000001m, rectangles[2][0]);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void SingleRowCellDoesNotChangeTheMinimumTableInterval(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var table = new PdfTable("right", [""], []) { Style = style };
        PdfBlock[] forms = [table, new PdfRow("row", [new(PdfColumn.Weight(), table)])];
        var left = new PdfTable("left", [""], []) { Style = style };
        var size = Size(300, 60);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());

        foreach (var (x, expected) in new[] { (.0000005, .000001m), (18.0000025, 18.000003m) })
        foreach (var form in forms)
        {
            var right = new PdfPlacement(form, new PdfBox(x, 0, .000001, 18));
            PdfPlacement[] neighbor = x < 1 ? [] : [new(left, new PdfBox(18.00000185, 0, .0000006, 18))];
            ImmutableArray<PdfPlacement> cells = [.. neighbor, right];
            PdfPage[] pages = [new(size, [right]), new(size, cells), new(size, [.. cells.Reverse()]),
                new(size, [.. neighbor], Flow: new([new PdfSection("last", [right])], new PdfInsets(0)))];
            foreach (var page in pages)
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Minimum table interval", "en", "report-font", [page]),
                    output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                    .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray())
                    .OrderBy(op => op[0]).ToArray();
                Assert.Equal(new[] { expected, 42, .000001m, 18 }, rectangles[^1]);
                if (rectangles.Length == 2)
                    Assert.Equal(expected, rectangles[0][0] + rectangles[0][2]);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FullMinimumWidthRowDoesNotCollideWithItsNeighbor(PdfVersion version)
    {
        const double x = 18.0000025;
        const double width = .000001;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Cell(string id) => new(id, [""], []) { Style = style };
        var first = Cell("first");
        var second = Cell("second");
        var row = new PdfRow("row", [new(PdfColumn.Weight(), first), new(PdfColumn.Weight(), second)]);
        var combined = new PdfTable("combined", ["", ""], []) { Style = style };
        const double neighborX = 18.00000185;
        var size = Size(300, 60);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());

        ImmutableArray<PdfPlacement>[] right = [[new(first, new(x, 0, width, 18)), new(second, new(x + width, 0, width, 18))],
            [new(row, new(x, 0, 2 * width, 18))], [new(combined, new(x, 0, 2 * width, 18))]];
        foreach (var neighborWidth in new[] { .0000006, x - neighborX })
        foreach (var target in right)
        {
            var neighbor = new PdfPlacement(Cell("neighbor"), new PdfBox(neighborX, 0, neighborWidth, 18));
            foreach (var page in new PdfPage[] { new(size, [neighbor, .. target]), new(size, [.. target, neighbor]),
                new(size, [neighbor], Flow: new([new PdfSection("table-section", target)], new PdfInsets(0))) })
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Minimum table row interval", "en", "report-font", [page]),
                    output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                    .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray())
                    .OrderBy(op => op[0]).ToArray();
                Assert.Equal(3, rectangles.Length);
                for (var index = 0; index < rectangles.Length; index++)
                    Assert.Equal(new[] { 18.000002m + index * .000001m, 42, .000001m, 18 }, rectangles[index]);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AdjacentMinimumWidthRowsKeepTheirWholeGrid(PdfVersion version)
    {
        const double cellWidth = .000001;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Cell(string id) => new(id, [""], []) { Style = style };
        PdfRow Row(string id) => new(id, [new(PdfColumn.Weight(), Cell(id + "-left")),
            new(PdfColumn.Weight(), Cell(id + "-right"))]);
        var size = Size(300, 60);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());

        const double contact = 18.0000025;
        Check([new(Cell("neighbor"), new(0, 0, contact, 18)), new(Row("row"), new(contact, 0, 2 * cellWidth, 18))],
            [(0, 18.000003m), (18.000003m, .000001m), (18.000004m, .000001m)]);
        const double x = .0078155;
        Check([new(Row("first"), new(x, 0, 2 * cellWidth, 18)), new(Row("second"), new(x + 2 * cellWidth, 0, 2 * cellWidth, 18))],
            [(.007816m, .000001m), (.007817m, .000001m), (.007818m, .000001m), (.007819m, .000001m)]);

        void Check(ImmutableArray<PdfPlacement> cells, (decimal X, decimal Width)[] expected)
        {
            foreach (var page in new PdfPage[] { new(size, cells), new(size, [.. cells.Reverse()]),
                new(size, [], Flow: new([new PdfSection("cells", cells)], new PdfInsets(0))) })
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Adjoining minimum-width row", "en", "report-font", [page]),
                    output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                    .Select(op => ((decimal)PdfInspector.Number(op.Operands[0]), (decimal)PdfInspector.Number(op.Operands[2])))
                    .OrderBy(op => op.Item1);
                Assert.Equal(expected, rectangles);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TransparentCellWrappersKeepTheMinimumWidthRowBetweenItsNeighbors(PdfVersion version)
    {
        const double unit = .000001;
        const double x = 18.0000025;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id) => new(id, [""], []) { Style = style };
        PdfBlock first = Table("first");
        var stack = new PdfStack("stack", [first]);
        var section = new PdfSection("section", [new(first, new(0, 0, unit, 18))]);
        var single = new PdfRow("single", [new(PdfColumn.Weight(), first)]);
        var nested = new PdfStack("nested", [new PdfRow("inner", [new(PdfColumn.Fixed(unit), section)])]);
        var clamped = new PdfRow("clamped", [new(PdfColumn.Fixed(Math.BitIncrement(unit)), first)]);
        var shortRow = new PdfRow("short-row", [new(PdfColumn.Fixed(Math.BitDecrement(unit)), first)]);
        var nearWidthSection = new PdfSection("near-width-section", [new(first, new(0, 0, Math.BitDecrement(unit), 18))]);
        var withEmptyParagraph = new PdfStack("with-empty-paragraph", [first, new PdfParagraph("empty", "")]);
        var engine = new PdfEngine(new PdfEngineOptions(version, compressStreams: false), new FooterInkFonts());

        foreach (var cell in new[] { first, stack, section, single, nested, clamped, shortRow, nearWidthSection, withEmptyParagraph })
        {
            var row = new PdfRow("row", [new(PdfColumn.Weight(), cell), new(PdfColumn.Weight(), Table("second"))]);
            var height = ReferenceEquals(cell, withEmptyParagraph) ? 48 : 18;
            ImmutableArray<PdfPlacement> cells = [new(Table("left"), new(0, 0, x, 18)),
                new(row, new(x, 0, 2 * unit, height)), new(Table("right"), new(x + 2 * unit, 0, 20, 18))];
            foreach (var page in new PdfPage[] { new(PdfPageSize.Letter, cells), new(PdfPageSize.Letter, [.. cells.Reverse()]),
                new(PdfPageSize.Letter, [cells[0], cells[2]],
                    Flow: new([new PdfSection("positioned", [cells[1]])], new PdfInsets(0))) })
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Minimum table cells inside wrappers", "en", "report-font", [page]),
                    output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                    .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray())
                    .OrderBy(op => op[0]).ToArray();
                Assert.Equal(new decimal[][] { [0, 774, 18.000003m, 18], [18.000003m, 774, .000001m, 18],
                    [18.000004m, 774, .000001m, 18], [18.000005m, 774, 19.999999m, 18] }, rectangles);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf20, false)]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, true)]
    public void IntegralRowSlotsPreservePartiallyPaintedCellsAndGaps(PdfVersion version, bool lowerMidpoint)
    {
        const double unit = .000001;
        const decimal paintUnit = .000001m;
        var x = lowerMidpoint ? 18.0000015 : 18.0000025;
        var start = lowerMidpoint ? 18.000002m : 18.000003m;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id) => new(id, [""], []) { Style = style };
        PdfRow Row(PdfBlock child) => new("row",
            [new(PdfColumn.Weight(2), child), new(PdfColumn.Weight(), Table("second"))]);
        var engine = new PdfEngine(new PdfEngineOptions(version, compressStreams: false), new FooterInkFonts());

        var left = new PdfPlacement(Table("left"), new(0, 0, x, 18));
        var right = new PdfPlacement(Table("right"), new(x + 3 * unit, 0, 20, 18));
        var vacant = new PdfParagraph("blank", "");
        var emptyColumn = new PdfRow("row", [new(PdfColumn.Weight(), Table("first")),
            new(PdfColumn.Weight(), vacant), new(PdfColumn.Weight(), Table("second"))]);
        var nestedColumn = new PdfRow("inner", [new(PdfColumn.Weight(), Table("first")),
            new(PdfColumn.Weight(), vacant)]);
        Check(emptyColumn, false);
        Check(Row(nestedColumn), false);
        Check(Row(new PdfSection("staggered", [new(Table("top"), new(0, 0, unit, 18)),
            new(Table("lower"), new(unit, 18, unit, 18))])), false, lowerPaint: true);
        foreach (var leading in new[] { false, true })
        {
            var offset = leading ? unit : 0;
            PdfSection Section(PdfTable table) => new("positioned", [new(table, new(offset, 0, unit, 18))]);
            var padding = leading ? new PdfInsets(0, 0, 0, unit) : new PdfInsets(0, unit, 0, 0);
            Check(Row(Section(Table("first"))), leading);
            Check(Row(new PdfStack("padded", [Table("first")]) { Style = new PdfStyle { Padding = padding } }), leading);
            Check(Row(Section(new PdfTable("unrepresentable", ["", ""], []) { Style = style })), leading, rejects: true);
        }

        void Check(PdfRow row, bool leading, bool rejects = false, bool lowerPaint = false)
        {
            var middle = new PdfPlacement(row, new(x, 0, 3 * unit, 60));
            var flowing = new PdfPage(PdfPageSize.Letter, [left, right],
                Flow: new([row], new PdfInsets(0, 612 - x - 3 * unit, 0, x)));
            foreach (var page in new PdfPage[] { new(PdfPageSize.Letter, [left, middle, right]),
                new(PdfPageSize.Letter, [right, middle, left]), flowing })
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Partially painted cells", "en", "report-font", [page]),
                    output, TestContext.Current.CancellationToken);
                if (rejects)
                {
                    Assert.False(result.Succeeded);
                    Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                    Assert.Equal(0, output.Length);
                    Assert.True(output.CanWrite);
                    continue;
                }
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                    .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray())
                    .OrderBy(op => op[0]).ToArray();
                var leftWidth = leading && !lowerMidpoint ? start - paintUnit : start;
                var firstX = leading ? start + paintUnit : start;
                List<decimal[]> expected = [[0, 774, leftWidth, 18], [firstX, 774, paintUnit, 18],
                    [start + 2 * paintUnit, 774, paintUnit, 18],
                    [start + 3 * paintUnit, 774, lowerMidpoint ? 19.999999m : 20, 18]];
                if (lowerPaint)
                    expected.Insert(2, [start + paintUnit, 756, paintUnit, 18]);
                Assert.Equal(expected, rectangles);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void IntegralRowGridSharesContactsInsidePartiallyPaintedCells(PdfVersion version)
    {
        const double x = 18.0000025;
        const double width = 5;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id) => new(id, [""], []) { Style = style };
        PdfSection Inset(double offset, string id) => new("inset", [new(Table(id), new(offset, 0, width, 18))]);
        var engine = new PdfEngine(new PdfEngineOptions(version, compressStreams: false), new FooterInkFonts());

        foreach (var mirror in new[] { false, true })
        {
            var row = mirror ? new PdfRow("row", [new(PdfColumn.Weight(), Table("first")),
                new(PdfColumn.Weight(2), Inset(0, "second"))]) :
                new PdfRow("row", [new(PdfColumn.Weight(2), Inset(width, "first")),
                    new(PdfColumn.Weight(), Table("second"))]);
            var left = new PdfPlacement(Table("left"), new(0, 0, mirror ? x : x + width, 18));
            var middle = new PdfPlacement(row, new(x, 0, 3 * width, 18));
            var right = new PdfPlacement(Table("right"), new(x + (mirror ? 2 : 3) * width, 0, 20, 18));
            var flowing = new PdfPage(PdfPageSize.Letter, [left, right],
                Flow: new([row], new PdfInsets(0, 612 - x - 3 * width, 0, x)));
            foreach (var page in new PdfPage[] { new(PdfPageSize.Letter, [left, middle, right]),
                new(PdfPageSize.Letter, [right, middle, left]), flowing })
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Inside a row contact", "en", "report-font", [page]),
                    output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                    .Select(op => (X: (decimal)PdfInspector.Number(op.Operands[0]),
                        Width: (decimal)PdfInspector.Number(op.Operands[2]))).OrderBy(op => op.X).ToArray();
                Assert.Equal(4, rectangles.Length);
                Assert.Equal(5, rectangles[1].Width);
                Assert.Equal(5, rectangles[2].Width);
                for (var index = 0; index < rectangles.Length - 1; index++)
                    Assert.Equal(rectangles[index].X + rectangles[index].Width, rectangles[index + 1].X);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void IntegralRowGridKeepsNearestOperandsForFractionalInsets(PdfVersion version)
    {
        const double x = 18.0000025;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id) => new(id, [""], []) { Style = style };
        var engine = new PdfEngine(new PdfEngineOptions(version, compressStreams: false), new FooterInkFonts());

        foreach (var mirror in new[] { false, true })
        {
            var offset = mirror ? .9999998 : 4.0000006;
            var inset = new PdfSection("inset", [new(Table("inside"), new(offset, 0, 5, 18))]);
            var row = mirror ? new PdfRow("row", [new(PdfColumn.Fixed(5), Table("full")),
                new(PdfColumn.Fixed(10), inset)]) :
                new PdfRow("row", [new(PdfColumn.Fixed(10), inset), new(PdfColumn.Fixed(5), Table("full"))]);
            var left = new PdfPlacement(Table("left"), new(0, 0, mirror ? x : x + offset, 18));
            var middle = new PdfPlacement(row, new(x, 0, 15, 18));
            var right = new PdfPlacement(Table("right"), new(mirror ? x + 10 + offset : x + 15, 0, 20, 18));
            var flow = new PdfPage(PdfPageSize.Letter, [left, right],
                Flow: new([row], new PdfInsets(0, 612 - x - 15, 0, x)));
            foreach (var page in new PdfPage[] { new(PdfPageSize.Letter, [left, middle, right]),
                new(PdfPageSize.Letter, [right, middle, left]), flow })
            {
                var rectangles = Paint(page);
                Assert.Equal(4, rectangles.Length);
                Assert.Equal(5, rectangles[1].Width);
                Assert.Equal(5, rectangles[2].Width);
                Assert.Equal(rectangles[0].X + rectangles[0].Width, rectangles[1].X);
                Assert.Equal(rectangles[2].X + rectangles[2].Width, rectangles[3].X);
                Assert.InRange(rectangles[2].X - rectangles[1].X - rectangles[1].Width, .999998m, 1.000001m);
            }
        }

        var section = new PdfSection("two-insets", [new(Table("a"), new(.0000005, 0, .000002, 18)),
            new(Table("b"), new(.0000035, 0, .000002, 18))]);
        var gap = new PdfRow("gap", [new(PdfColumn.Fixed(10), section), new(PdfColumn.Fixed(5), Table("ordinary"))]);
        var fixedGap = new PdfPage(PdfPageSize.Letter, [new(gap, new(x, 0, 15, 18))]);
        var flowingGap = new PdfPage(PdfPageSize.Letter, [],
            Flow: new([gap], new PdfInsets(0, 612 - x - 15, 0, x)));
        foreach (var page in new[] { fixedGap, flowingGap })
        {
            var rectangles = Paint(page);
            Assert.Equal(3, rectangles.Length);
            Assert.Equal((18.000003m, .000002m), rectangles[0]);
            Assert.Equal((18.000006m, .000002m), rectangles[1]);
        }

        (decimal X, decimal Width)[] Paint(PdfPage page)
        {
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Fractional row insets", "en", "report-font", [page]),
                output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            return [.. new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                .Select(op => (X: (decimal)PdfInspector.Number(op.Operands[0]),
                    Width: (decimal)PdfInspector.Number(op.Operands[2]))).OrderBy(op => op.X)];
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FractionalCellEdgesKeepTheirOwnRoundingAtAConstrainedNeighbor(PdfVersion version)
    {
        const double x = 18.0000025;
        const double unit = .000001;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id) => new(id, [""], []) { Style = style };
        PdfSection Inset(double offset, double width) => new("inset", [new(Table("inside"), new(offset, 0, width, 18))]);
        var engine = new PdfEngine(new PdfEngineOptions(version, compressStreams: false), new FooterInkFonts());

        foreach (var offset in new[] { 3.99999999979, 3.99999999985 })
        {
            var row = new PdfRow("row", [new(PdfColumn.Fixed(10), Inset(offset, 5)),
                new(PdfColumn.Fixed(5), Table("full-width"))]);
            Check(row, 15, [new(Table("left"), new(0, 0, x + offset, 18)), new(Table("right"), new(x + 15, 0, .6 * unit, 18))],
                [(0, 22.000002m), (22.000002m, 5), (28.000002m, 5), (33.000002m, .000001m)]);
        }

        foreach (var fraction in new[] { .1, .2, .3, .4 })
        {
            var row = new PdfRow("row", [new(PdfColumn.Fixed(unit), Inset(fraction * unit, (1 - fraction) * unit)),
                new(PdfColumn.Fixed(5 + unit), Table("full-width"))]);
            Check(row, 5 + 2 * unit, [new(Table("right"), new(x + (5 + 2 * unit), 0, .6 * unit, 18))],
                [(18.000003m, .000001m), (18.000004m, 5), (23.000004m, .000001m)]);
        }

        void Check(PdfRow row, double width, ImmutableArray<PdfPlacement> neighbors, (decimal X, decimal Width)[] expected)
        {
            var middle = new PdfPlacement(row, new(x, 0, width, 18));
            var flow = new PdfPage(PdfPageSize.Letter, neighbors,
                Flow: new([row], new PdfInsets(0, 612 - x - width, 0, x)));
            foreach (var page in new PdfPage[] { new(PdfPageSize.Letter, [.. neighbors, middle]),
                new(PdfPageSize.Letter, [middle, .. neighbors.Reverse()]), flow })
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Constrained table neighbor", "en", "report-font", [page]),
                    output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                    .Select(op => (X: (decimal)PdfInspector.Number(op.Operands[0]),
                        Width: (decimal)PdfInspector.Number(op.Operands[2]))).OrderBy(op => op.X).ToArray();
                Assert.Equal(expected, rectangles);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ExactTableSlotCanMeetItsNeighborWithUnrelatedFractionalGeometry(PdfVersion version)
    {
        const double x = 18.0000025;
        const double unit = .000001;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var left = new PdfPlacement(new PdfTable("left", [""], []) { Style = style }, new(x - .6 * unit, 0, .6 * unit, 18));
        var exact = new PdfTable("exact", ["", ""], []) { Style = style, Columns = [PdfColumn.Fixed(unit), PdfColumn.Fixed(unit)] };
        var distant = new PdfTable("distant", [""], []) { Style = style, Columns = [PdfColumn.Fixed(5)] };
        var engine = new PdfEngine(new PdfEngineOptions(version, compressStreams: false), new FooterInkFonts());

        var examples = new (double SlotWidth, double Offset, decimal DistantStart)[] {
            (2 * unit, .9999997, 19.000004m), (2 * unit, 1, 19.000005m), (2 * unit, 1.0000003, 19.000005m),
            (1, .9999997, 20.000002m), (1, 1.0000003, 20.000003m) };
        foreach (var (slotWidth, offset, start) in examples)
        foreach (var slack in new[] { 0, .1 * unit, 1 + .1 * unit })
        {
            PdfBlock[] containers = [new PdfSection("position", [new(distant, new(offset, 0, 5 + slack, 18))]),
                new PdfStack("padding", [distant]) { Style = new PdfStyle { Padding = new PdfInsets(0, 5 - offset - slack, 0, offset) } }];
            foreach (var container in containers)
            {
                var row = new PdfRow("row", [new(PdfColumn.Fixed(slotWidth), exact), new(PdfColumn.Fixed(10), container)]);
                var rowWidth = 10 + slotWidth;
                var placement = new PdfPlacement(row, new(x, 0, rowWidth, 18));
                PdfPage[] pages = [new(PdfPageSize.Letter, [left, placement]), new(PdfPageSize.Letter, [placement, left]),
                    new(PdfPageSize.Letter, [left], Flow: new([row], new PdfInsets(0, 612 - x - rowWidth, 0, x)))];
                foreach (var page in pages)
                {
                    using var output = new MemoryStream();
                    var result = engine.Render(new PdfDocument("Independent painted table slots", "en", "report-font", [page]),
                        output, TestContext.Current.CancellationToken);
                    Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                    Assert.Equal(output.Length, result.BytesWritten);
                    var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                        .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray())
                        .OrderBy(op => op[0]).ToArray();
                    Assert.Equal(new decimal[][] { [18.000002m, 774, .000001m, 18], [18.000003m, 774, .000001m, 18],
                        [18.000004m, 774, .000001m, 18], [start, 774, 5, 18] }, rectangles);
                }
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void DisjointGridBandsDoNotExhaustTheTableClearanceBudget(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        ImmutableArray<PdfPlacement> rows = [.. Enumerable.Range(0, 40).Select(index =>
        {
            var id = FormattableString.Invariant($"row-{index}");
            var inset = new PdfSection(id + "-inset",
                [new(new PdfTable(id + "-a", [""], []) { Style = style }, new(10, 0, 40, 18))]);
            var row = new PdfRow(id, [new(PdfColumn.Weight(), inset),
                new(PdfColumn.Weight(), new PdfTable(id + "-b", [""], []) { Style = style })]);
            return new PdfPlacement(row, new(18.0000025 + .001 * index, 18 * index, 100, 18));
        })];
        var tall = new PdfTable("tall", [""], [])
        {
            Style = style with { Padding = new PdfInsets(700, 0, 0, 0) }
        };
        foreach (var spans in new[] { rows, rows.Add(new(tall, new(400, 0, 100, 721))) })
        {
            var engine = new PdfEngine(new PdfEngineOptions(version, limits: new PdfLimits { MaxOperations = 500 }),
                new FooterInkFonts());
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Disjoint table bands", "en", "report-font",
                [new(PdfPageSize.Letter, spans)]), output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            Assert.Equal(spans.Length + 40, new PdfInspector(output.ToArray()).Operations(0).Count(op => op.Name == "re"));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void VerticallyArrangedTablesKeepTheWidthOfTheirRowCell(PdfVersion version)
    {
        const double unit = .000001;
        const double x = 18.0000025;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id) => new(id, [""], []) { Style = style };
        var top = Table("top");
        var bottom = Table("bottom");
        var stacked = new PdfStack("stack", [top, bottom]);
        var positioned = new PdfSection("positioned", [new(bottom, new(0, 18, unit, 18)), new(top, new(0, 0, unit, 18))]);
        var engine = new PdfEngine(new PdfEngineOptions(version, compressStreams: false), new FooterInkFonts());

        foreach (var cell in new PdfBlock[] { new PdfTable("single-table", [""], [[""]]) { Style = style }, stacked, positioned })
        {
            var row = new PdfRow("row", [new(PdfColumn.Weight(), cell), new(PdfColumn.Weight(), Table("second"))]);
            ImmutableArray<PdfPlacement> cells = [new(Table("left"), new(0, 0, x, 18)),
                new(row, new(x, 0, 2 * unit, 36)), new(Table("right"), new(x + 2 * unit, 0, 20, 18))];
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Stacked minimum-width table cells", "en", "report-font",
                [new(PdfPageSize.Letter, cells)]), output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray())
                .OrderByDescending(op => op[1]).ThenBy(op => op[0]).ToArray();
            Assert.Equal(new decimal[][] { [0, 774, 18.000003m, 18], [18.000003m, 774, .000001m, 18],
                [18.000004m, 774, .000001m, 18], [18.000005m, 774, 19.999999m, 18], [18.000003m, 756, .000001m, 18] },
                rectangles);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void EmbeddedTableRowsPreserveAllMinimumWidthColumns(PdfVersion version)
    {
        const double unit = .000001;
        const double x = 18.0000025;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id) => new(id, [""], []) { Style = style };
        var first = Table("first");
        var second = Table("second");
        var last = Table("last");
        var flat = new PdfRow("flat", [new(PdfColumn.Weight(), first), new(PdfColumn.Weight(), second), new(PdfColumn.Weight(), last)]);
        var pair = new PdfRow("pair", [new(PdfColumn.Weight(), first), new(PdfColumn.Weight(), second)]);
        var combined = new PdfTable("combined", ["", ""], []) { Style = style };
        var engine = new PdfEngine(new PdfEngineOptions(version, compressStreams: false), new FooterInkFonts());

        foreach (var row in new[] { flat, Grouped(pair), Grouped(combined) })
        {
            ImmutableArray<PdfPlacement> cells = [new(Table("left"), new(0, 0, x, 18)),
                new(row, new(x, 0, 3 * unit, 18)), new(Table("right"), new(x + 3 * unit, 0, 20, 18))];
            foreach (var placements in new ImmutableArray<PdfPlacement>[] { cells, [.. cells.Reverse()] })
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Three minimum-width cells in a nested row", "en", "report-font",
                    [new(PdfPageSize.Letter, placements)]), output, TestContext.Current.CancellationToken);
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                    .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray())
                    .OrderBy(op => op[0]).ToArray();
                Assert.Equal(new decimal[][] { [0, 774, 18.000003m, 18], [18.000003m, 774, .000001m, 18],
                    [18.000004m, 774, .000001m, 18], [18.000005m, 774, .000001m, 18], [18.000006m, 774, 20, 18] },
                    rectangles);
            }
        }

        PdfRow Grouped(PdfBlock pair) => new("grouped", [new(PdfColumn.Weight(2), pair), new(PdfColumn.Weight(), last)]);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ThreeMinimumWidthColumnsKeepTheirWidthsOnBothSidesOfAMidpoint(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var size = Size(300, 60);
        foreach (var (x, expected) in new[] {
            (Math.BitDecrement(.0000005), 0m), (.0000005, .000001m), (Math.BitIncrement(.0000005), .000001m) })
        foreach (var columns in new[] { default(ImmutableArray<PdfColumn>), [PdfColumn.Fixed(.000001), PdfColumn.Fixed(.000001), PdfColumn.Fixed(.000001)] })
        {
            var table = new PdfTable("table", ["", "", ""], [], Columns: columns) { Style = style };
            var page = new PdfPage(size, [new(table, new(x, 0, .000003, 18))]);
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Three minimum-width columns", "en", "report-font", [page]),
                output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray()).ToArray();
            Assert.Equal(3, rectangles.Length);
            for (var index = 0; index < rectangles.Length; index++)
                Assert.Equal(new[] { expected + index * .000001m, 42, .000001m, 18 }, rectangles[index]);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void SeparateMinimumWidthRunsMeetTheSameWideTableEdge(PdfVersion version)
    {
        const double unit = .000001;
        var x = Math.BitDecrement(18.0000025);
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var wide = new PdfTable("wide", [""], []) { Style = style with { FontSize = 36 } };
        var single = new PdfTable("single", [""], []) { Style = style };
        var pair = new PdfTable("pair", ["", ""], []) { Style = style };
        ImmutableArray<PdfPlacement> cells = [new(wide, new(x, 0, 20, 36)), new(single, new(x - unit, 0, unit, 18)),
            new(pair, new(x - 2 * unit, 18, 2 * unit, 18))];
        var size = Size(300, 60);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());

        foreach (var page in new PdfPage[] { new(size, cells), new(size, [.. cells.Reverse()]),
            new(size, [cells[0]], Flow: new([new PdfSection("narrow-runs", cells.RemoveAt(0))], new PdfInsets(0))) })
        {
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Two runs sharing a wider table edge", "en", "report-font", [page]),
                output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray()).ToArray();
            Assert.Equal(4, rectangles.Length);
            var wideLeft = Assert.Single(rectangles, rectangle => rectangle[3] == 36)[0];
            var upper = Assert.Single(rectangles, rectangle => rectangle[1] == 42);
            var lower = rectangles.Where(rectangle => rectangle[3] == 18 && rectangle[1] == 24)
                .OrderBy(rectangle => rectangle[0]).ToArray();
            Assert.Equal(new[] { wideLeft - .000001m, 42, .000001m, 18 }, upper);
            Assert.Equal(2, lower.Length);
            Assert.Equal(new[] { wideLeft - .000002m, 24, .000001m, 18 }, lower[0]);
            Assert.Equal(new[] { wideLeft - .000001m, 24, .000001m, 18 }, lower[1]);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void MidpointContactsResolveThroughBothWiderTables(PdfVersion version)
    {
        const double x = .0000175;
        const double unit = .000001;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id, double size) => new(id, [""], []) { Style = style with { FontSize = size } };
        ImmutableArray<PdfPlacement> cells = [new(Table("upper-left", 10), new(x - unit, 0, unit, 18)),
            new(Table("right", 36), new(x, 0, 20, 36)), new(Table("left", 36), new(0, 18, x, 36)),
            new(Table("lower-right", 10), new(x, 36, unit, 18))];
        var size = Size(300, 100);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());

        foreach (var placements in new ImmutableArray<PdfPlacement>[] { cells, [.. cells.Reverse()],
            [cells[1], cells[2], cells[0], cells[3]] })
        {
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Contact through two wider tables", "en", "report-font",
                [new(size, placements)]), output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray()).ToArray();
            Assert.Equal(4, rectangles.Length);
            var upperLeft = Assert.Single(rectangles, rectangle => rectangle[1] == 82);
            var right = Assert.Single(rectangles, rectangle => rectangle[1] == 64);
            var left = Assert.Single(rectangles, rectangle => rectangle[1] == 46 && rectangle[3] == 36);
            var lowerRight = Assert.Single(rectangles, rectangle => rectangle[1] == 46 && rectangle[3] == 18);
            Assert.Contains(right[0], new[] { .000017m, .000018m });
            Assert.Equal(.000001m, upperLeft[2]);
            Assert.Equal(.000001m, lowerRight[2]);
            Assert.Equal(right[0], upperLeft[0] + upperLeft[2]);
            Assert.Equal(right[0], left[0] + left[2]);
            Assert.Equal(right[0], lowerRight[0]);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AdjacentMinimumWidthsFitWhenBothEdgesAreNearTheirMidpoints(PdfVersion version)
    {
        const double unit = .000001;
        const double x = .000002500001;
        const double y = .000003499999;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id) => new(id, [""], []) { Style = style };
        var first = Table("first");
        var second = Table("second");
        var third = Table("third");
        var size = Size(300, 100);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());

        ImmutableArray<PdfPlacement> cells = [new(first, new(x - unit, 0, unit, 18)),
            new(second, new(x, 0, y - x, 18)), new(third, new(y, 0, unit, 18))];
        var row = new PdfRow("row", [new(PdfColumn.Fixed(unit), first), new(PdfColumn.Fixed(y - x), second),
            new(PdfColumn.Fixed(unit), third)]);
        var combined = new PdfTable("combined", ["", "", ""], [], Columns:
            [PdfColumn.Fixed(unit), PdfColumn.Fixed(y - x), PdfColumn.Fixed(unit)]) { Style = style };
        var box = new PdfBox(x - unit, 0, y - x + 2 * unit, 18);
        foreach (var page in new PdfPage[] { new(size, cells), new(size, [.. cells.Reverse()]),
            new(size, [cells[0]], Flow: new([new PdfSection("rest", cells.RemoveAt(0))], new PdfInsets(0))),
            new(size, [new(row, box)]), new(size, [new(combined, box)]) })
        {
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Minimum widths near their midpoints", "en", "report-font", [page]),
                output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray())
                .OrderBy(op => op[0]).ToArray();
            Assert.Equal(3, rectangles.Length);
            for (var index = 0; index < rectangles.Length; index++)
                Assert.Equal(new[] { (2 + index) * .000001m, 82, .000001m, 18 }, rectangles[index]);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void MidpointTableBoundarySearchRespectsTheOperationLimit(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var placements = Enumerable.Range(0, 40).Select(index => new PdfPlacement(
            new PdfTable(FormattableString.Invariant($"table-{index}"), [""], []) { Style = style },
            index % 2 == 0 ? new PdfBox(0, 20 * index, 48.00000049995, 18)
                : new PdfBox(48.00000050005, 20 * index, 6, 18)));
        var specimen = new PdfDocument("Disjoint table boundary candidates", "en", "report-font",
            [new(Size(300, 850), [.. placements])]);

        var limited = new PdfEngine(new PdfEngineOptions(version, limits: new() { MaxOperations = 220 }), new FooterInkFonts());
        using var rejected = new MemoryStream();
        var failure = limited.Render(specimen, rejected, TestContext.Current.CancellationToken);
        var diagnostic = Assert.Single(failure.Diagnostics);
        Assert.Equal("LAY003", diagnostic.Id);
        Assert.Equal(PdfDiagnosticStage.Layout, diagnostic.Stage);
        Assert.Equal(0, failure.BytesWritten);
        Assert.Equal(0, rejected.Length);
        Assert.True(rejected.CanWrite);

        var unrestricted = new PdfEngine(new PdfEngineOptions(version, limits: new() { MaxOperations = 2_000 }), new FooterInkFonts());
        using var output = new MemoryStream();
        var success = unrestricted.Render(specimen, output, TestContext.Current.CancellationToken);
        Assert.True(success.Succeeded, string.Join(", ", success.Diagnostics));
        Assert.Equal(40, new PdfInspector(output.ToArray()).Operations(0).Count(op => op.Name == "re"));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void IdenticalPhysicalTableOriginsUseTheSamePaintUnits(PdfVersion version)
    {
        var fill = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id) => new(id, [""], []) { Style = fill };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var token = TestContext.Current.CancellationToken;
        const double thin = .0000006;
        foreach (var (pageWidth, offset, localX, emittedX) in new[] {
            (300d, .1, 29.90000050001, 30.000001), (14400d, 1300.73642407, 12899.263577429989, 14200.000002) })
        {
            var size = Size(pageWidth, 50);
            var rowWidth = pageWidth - offset;
            var x = offset + localX;
            var row = new PdfRow("row", [new(PdfColumn.Fixed(localX), new PdfParagraph("anchor", "A")),
                new(PdfColumn.Fixed(20), new PdfSection("cell", [new(Table("thin"), new PdfBox(0, 0, thin, 18))]))]);
            var wrap = new PdfSection("wrapper", [new(row, new PdfBox(0, 0, rowWidth, 30))]);
            var margin = new PdfInsets(0, 0, 0, offset);
            foreach (var touches in new[] { false, true })
            {
                var neighbor = new PdfPlacement(Table("neighbor"), new PdfBox(touches ? x + thin : x + 7, 0, 6, 18));
                foreach (var page in new PdfPage[] {
                    new(size, [neighbor, new(row, new PdfBox(offset, 0, rowWidth, 30))]),
                    new(size, [neighbor], Flow: new([row], margin)),
                    new(size, [neighbor], Flow: new([wrap], margin)) })
                {
                    using var output = new MemoryStream();
                    var result = engine.Render(new PdfDocument("Identical table origins", "en", "report-font", [page]), output, token);
                    Assert.True(output.CanWrite);
                    if (touches)
                    {
                        Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                        Assert.Equal(0, output.Length);
                        continue;
                    }

                    Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
                    var rectangle = Assert.Single(new PdfInspector(output.ToArray()).Operations(0), op =>
                        op.Name == "re" && PdfInspector.Number(op.Operands[2]) == .000001);
                    Assert.Equal(emittedX, PdfInspector.Number(rectangle.Operands[0]));
                }
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, 47.0000005, .5000000000000036, 48.000001)]
    [InlineData(PdfVersion.Pdf20, 47.0000005, .5000000000000036, 48.000001)]
    [InlineData(PdfVersion.Pdf17, 2.000000499999999, .5000000000000004, 3.000001)]
    [InlineData(PdfVersion.Pdf20, 2.000000499999999, .5000000000000004, 3.000001)]
    public void TranslatedHeadingsKeepTheirLinkAndBookmarkCoordinates(PdfVersion version, double x, double offset, double emittedX)
    {
        const double width = 24;
        var flat = x + 2 * offset;
        var heading = new PdfHeading("heading", 1, "A") { Style = new PdfStyle { Padding = new PdfInsets(0) } };
        var title = new PdfPlacement(heading, new PdfBox(flat, 0, width, 24));
        var inner = new PdfSection("inner", [new(heading, new PdfBox(offset, 0, width, 24))]);
        var outer = new PdfSection("outer", [new(inner, new PdfBox(offset, 0, width + 1, 24))]);
        var wrapped = new PdfPlacement(outer, new PdfBox(x, 0, width + 2, 24));
        var link = new PdfPlacement(new PdfLink("link", "Open A", "heading"), new PdfBox(40, 48, 180, 22));
        var size = Size(300, 80);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var token = TestContext.Current.CancellationToken;
        foreach (var target in new[] { title, wrapped })
        foreach (var page in new PdfPage[] { new(size, [target, link]),
            new(size, [link], Flow: new([new PdfSection("flow", [target])], new PdfInsets(0))) })
        {
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Translated heading", "en", "report-font", [page]), output, token);
            Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
            var pdf = new PdfInspector(output.ToArray());
            Dictionary<string, object> Resolve(object item) => PdfInspector.Dictionary(pdf.Resolve(item));
            var outlines = Resolve(pdf.Catalog["Outlines"]);
            var bookmark = Resolve(outlines["First"]);
            var annotation = Resolve(Assert.Single(PdfInspector.Array(pdf.Pages[0]["Annots"])));
            var action = PdfInspector.Dictionary(annotation["A"]);
            AssertPoint(bookmark["Dest"]);
            AssertPoint(action["D"]);
            if (version == PdfVersion.Pdf20)
                AssertPoint(action["SD"]);
            else
                Assert.False(action.ContainsKey("SD"));

            void AssertPoint(object point)
            {
                var operands = PdfInspector.Array(point);
                Assert.Equal("/XYZ", operands[1]);
                Assert.Equal(new[] { emittedX, 80, 0 }, operands.Skip(2).Select(PdfInspector.Number));
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void SubMicropointTranslationKeepsTableCollisionResult(PdfVersion version)
    {
        const double start = 95.00000050001;
        const double shift = .5000000000000071;
        const double thin = .0000006;
        var flat = start + 2 * shift;
        Assert.Equal(2 * shift, flat - start);
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var table = new PdfTable("first", [""], []) { Style = style };
        var inner = new PdfSection("inner", [new(table, new PdfBox(shift, 0, thin, 18))]);
        var outer = new PdfSection("outer", [new(inner, new PdfBox(shift, 0, 3, 18))]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var token = TestContext.Current.CancellationToken;
        var size = Size(300, 50);
        foreach (var touch in new[] { false, true })
        foreach (var target in new PdfPlacement[] { new(table, new PdfBox(flat, 0, thin, 18)), new(outer, new PdfBox(start, 0, 5, 18)) })
        {
            var neighbor = new PdfPlacement(new PdfTable("neighbor", [""], []) { Style = style },
                new PdfBox(flat + (touch ? thin : 1), 0, 18, 18));
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Translated table collision", "en", "report-font", [new(size, [target, neighbor])]), output, token);
            Assert.True(output.CanWrite);
            if (touch)
            {
                Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
                continue;
            }

            Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
            var first = new PdfInspector(output.ToArray()).Operations(0).First(op => op.Name == "re");
            Assert.Equal(new[] { 96.000001, 32, .000001, 18 }, first.Operands.Select(PdfInspector.Number));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TableTranslationsKeepTheirSharedEdgeAtDefaultDepth(PdfVersion version)
    {
        var fill = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        PdfTable Table(string id) => new(id, [""], []) { Style = fill };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var token = TestContext.Current.CancellationToken;
        var unit = Math.BitIncrement(14_000d) - 14_000d;
        var left = 14_000.0000005 - 42 * unit;
        var right = left + 18 - unit;
        var leftStep = 63 * unit / 128;
        var rightStep = 65 * unit / 128;
        var flatLeft = left + 60 * leftStep;
        var flatRight = right + (60 * rightStep + unit / 16);
        Assert.Equal(flatLeft + 18, flatRight);

        PdfPlacement Nested(string id, double start, double step, double finalStep)
        {
            PdfBlock block = Table(id);
            for (var i = 0; i < 60; i++)
            {
                var box = new PdfBox(i == 0 ? finalStep : step, 0, i == 0 ? 18 : 20 + i * unit, 18);
                block = new PdfSection(FormattableString.Invariant($"{id}-{i}"), [new(block, box)]);
            }
            return new(block, new PdfBox(start, 0, 30, 18));
        }

        var size = Size(14_400, 50);
        var flat = new PdfPage(size, [new(Table("left"), new(flatLeft, 0, 18, 18)), new(Table("right"), new(flatRight, 0, 18, 18))]);
        var placements = ImmutableArray.Create(Nested("left", left, leftStep, leftStep),
            Nested("right", right, rightStep, rightStep + unit / 16));
        foreach (var page in new PdfPage[] { flat, new(size, placements),
            new(size, [], Flow: new([new PdfSection("all", placements)], new PdfInsets(0))) })
        {
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Aligned translated tables", "en", "report-font", [page]), output, token);
            Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
            var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                .Select(op => op.Operands.Select(PdfInspector.Number).ToArray()).ToArray();
            Assert.Equal(new double[][] { [14_000, 32, 18, 18], [14_018, 32, 18, 18] }, rectangles);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FractionalTableRowAllocationsAreIndependentOfTransparentWrappers(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var row = new PdfRow("row", [new(PdfColumn.Weight(), new PdfTable("left", [""], []) { Style = style }),
            new(PdfColumn.Weight(), new PdfTable("right", [""], []) { Style = style })]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var token = TestContext.Current.CancellationToken;
        foreach (var (x, width, starts) in new (double, double, double[])[] {
            (48.00000049985, .0000014, [48, 48.000001]),
            (48.00000050005, .0000014, []),
            (48.00000050015, .0000014, []),
            (48.00000050005, .0000024, [48.000001, 48.000002]) })
        {
            var size = Size(300, 80);
            var margins = new PdfInsets(0, 300 - x - width, 0, x);
            var section = new PdfSection("section", [new(row, new PdfBox(0, 0, width, 18))]);
            PdfPage InFlow(PdfBlock block) => new(size, [], Flow: new PdfPageFlow([block], margins));
            foreach (var page in new[] { InFlow(row), InFlow(new PdfStack("stack", [row])), InFlow(section),
                new PdfPage(size, [new(row, new PdfBox(x, 0, width, 18))]) })
            {
                using var output = new MemoryStream();
                var result = engine.Render(new PdfDocument("Narrow table row", "en", "report-font", [page]), output, token);
                Assert.True(output.CanWrite);
                if (starts.Length == 0)
                {
                    Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                    Assert.Equal(0, output.Length);
                    continue;
                }

                Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re");
                Assert.Equal(starts, rectangles.Select(op => PdfInspector.Number(op.Operands[0])));
            }
        }

        const double left = 48.00000049;
        const double twoColumnsWidth = .00000102;
        var twoColumns = new PdfTable("two-columns", ["", ""], []) { Style = style };
        var paper = Size(300, 60);
        var box = new PdfBox(left, 0, twoColumnsWidth, 18);
        var inset = new PdfInsets(0, 300 - left - twoColumnsWidth, 0, left);
        var singleCell = new PdfRow("single-cell", [new(PdfColumn.Weight(), twoColumns)]);
        foreach (var block in new PdfBlock[] { twoColumns, singleCell })
        foreach (var page in new PdfPage[] { new(paper, [new(block, box)]), new(paper, [], Flow: new([block], inset)) })
        {
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Two representable columns", "en", "report-font", [page]), output, token);
            Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
            var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re");
            Assert.Equal(new[] { 48, 48.000001 }, rectangles.Select(op => PdfInspector.Number(op.Operands[0])));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TranslatedPositionedTablesShareTheirAuthoredEdges(PdfVersion version)
    {
        var fill = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0, TableHeaderFill = new(0, 0, 0) };
        PdfPlacement Cell(string id, PdfBox box, double size = 10) =>
            new(new PdfTable(id, [""], []) { Style = fill with { FontSize = size } }, box);
        const double width = 18.0000005;
        const double height = 18.00000075;
        PdfPlacement Row(string id, double x, bool nested = false, double offset = 18.00000075, double cellWidth = width)
        {
            var right = nested
                ? new PdfPlacement(new PdfSection(id + "-right-section", [Cell(id + "-right", new(cellWidth, 0, 24, 18))]),
                    new PdfBox(x, 0, 50, 18))
                : Cell(id + "-right", new(x + cellWidth, 0, 24, 18));
            return new(new PdfSection(id, [Cell(id + "-left", new(x, 0, cellWidth, 18)), right]), new PdfBox(offset, 0, 200, 50));
        }
        PdfPlacement Vertical(bool nested)
        {
            var bottom = nested
                ? new PdfPlacement(new PdfSection("lower-section", [Cell("bottom", new(0, height, 300, height), height)]),
                    new PdfBox(0, 54.00000225, 300, 50))
                : Cell("bottom", new(0, 54.00000225 + height, 300, height), height);
            return new(new PdfSection("vertical", [Cell("top", new(0, 54.00000225, 300, height), height), bottom]),
                new PdfBox(0, 36.0000015, 300, 200));
        }
        const double edgeWidth = 300.0000003;
        var fullPage = new PdfBox(0, 0, edgeWidth, 50);
        var edge = Cell("edge", new(299.99999965, 0, .0000006, 18));
        var disjoint = Cell("disjoint", new(20, 25, 120, 18));
        var enclosing = new PdfSection("edge-section", [edge]);
        var singleCell = new PdfRow("edge-row", [new(PdfColumn.Weight(), enclosing)]);
        const double full = 18.0000025;
        const double leftX = 12.00000024995;
        const double leftWidth = 18.000001;
        var translatedRow = new PdfRow("translated-row", [new(PdfColumn.Fixed(leftWidth),
            Cell("row-cell", new(0, 0, leftWidth, 18)).Block)]);
        var translatedSections = new PdfSection("translated-row-pair", [new(translatedRow, new PdfBox(leftX, 0, 50, 18)),
            new(new PdfSection("row-neighbor", [Cell("neighbor", new(leftWidth, 0, 24, 18))]), new PdfBox(leftX, 0, 50, 18))]);
        var bleedRow = new PdfRow("bleed-row", [new(PdfColumn.Weight(), Cell("bleed-cell", new(0, 0, full, full), full).Block)]);
        PdfPage[] pages = [new(Size(300, 50), [Row("first", 12.00000225)]),
            new(Size(300, 50), [Row("first-nested", 12.00000225, nested: true)]),
            new(Size(300, 50), [Row("second", 54.00000225)]),
            new(Size(300, 50), [Row("second-nested", 54.00000225, nested: true)]),
            new(Size(300, 300), [Vertical(nested: false)]), new(Size(300, 300), [Vertical(nested: true)]),
            new(Size(edgeWidth, 50), [edge, disjoint]),
            new(Size(edgeWidth, 50), [edge, new(new PdfSection("disjoint-section", [disjoint]), fullPage)]),
            new(Size(edgeWidth, 50), [new(singleCell, fullPage)]),
            new(Size(edgeWidth, 50), [], Flow: new PdfPageFlow([singleCell], new PdfInsets(0))),
            new(Size(300, 50), [Row("near-midpoint", 12.0000002499, nested: true, offset: 18.00000025, cellWidth: 18.000001)]),
            new(Size(full, full), [Cell("full-page", new(0, 0, full, full), full)]),
            new(Size(full, full), [new(bleedRow, new PdfBox(0, 0, full, full))]),
            new(Size(300, 50), [new(translatedSections, new PdfBox(18.00000025, 0, 200, 50))]),
            new(Size(full, full), [], Flow: new PdfPageFlow([bleedRow], new PdfInsets(0)))];
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        for (var index = 0; index < pages.Length; index++)
        {
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Translated table edges", "en", "report-font", [pages[index]]),
                output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(operation => operation.Name == "re")
                .Select(operation => operation.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray()).ToArray();
            Assert.Equal(index is 8 or 9 or 11 or 12 or 14 ? 1 : 2, rectangles.Length);
            switch (index)
            {
                case < 4:
                    Assert.Equal(rectangles[1][0], rectangles[0][0] + rectangles[0][2]);
                    break;
                case 4 or 5:
                    Assert.Equal(rectangles[0][1], rectangles[1][1] + rectangles[1][3]);
                    break;
                case 10 or 13:
                    Assert.Equal(48.000001m, rectangles[1][0]);
                    Assert.Equal(rectangles[1][0], rectangles[0][0] + rectangles[0][2]);
                    break;
                case 11 or 12 or 14:
                    Assert.Equal(new[] { 0m, 0, 18.000003m, 18.000003m }, rectangles[0]);
                    break;
                default:
                    Assert.Equal(new[] { 299.999999m, 32, .000001m, 18 }, rectangles[0]);
                    if (index < 8)
                        Assert.Equal(new[] { 20m, 7, 120, 18 }, rectangles[1]);
                    break;
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void PageEdgeFallbackRespectsPaintAcrossWrappers(PdfVersion version)
    {
        const double pageWidth = 300.0000003;
        var fill = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0, TableHeaderFill = new(0, 0, 0) };
        PdfTable Table(string id) => new(id, [""], []) { Style = fill };
        var fullPage = new PdfBox(0, 0, pageWidth, 50);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());

        foreach (var group in new[] { "section", "stack", "row" })
        foreach (var overlap in new[] { false, true })
        foreach (var wrapEdge in new[] { false, true })
        foreach (var tight in wrapEdge ? new[] { false, true } : new[] { false })
        foreach (var reverse in new[] { false, true })
        {
            var other = new PdfPlacement(Table("other"), new PdfBox(20, 0, overlap ? 279.99999965 : 120, 18));
            var edge = new PdfPlacement(Table("edge"), new PdfBox(299.99999965, 0, .0000006, 18));
            var inner = new PdfSection("position", wrapEdge ? [tight ? edge with { Box = new PdfBox(0, 0, .0000006, 18) } : edge] : [other]);
            var wrapper = group switch
            {
                "stack" => (PdfBlock)new PdfStack("stack", [inner]),
                "row" => new PdfRow("row", [new(PdfColumn.Weight(), inner)]),
                _ => inner
            };
            var placed = new PdfPlacement(wrapper, tight ? edge.Box : fullPage);
            PdfPlacement[] placements = wrapEdge ? [other, placed] : [placed, edge];
            var page = new PdfPage(Size(pageWidth, 50), [.. (reverse ? placements.Reverse() : placements)]);
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Isolated page edge paint", "en", "report-font", [page]),
                output, TestContext.Current.CancellationToken);

            if (overlap)
            {
                Assert.False(result.Succeeded);
                Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
            }
            else
            {
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                    .Select(op => op.Operands.Select(PdfInspector.Number).ToArray()).OrderBy(rectangle => rectangle[0]).ToArray();
                Assert.Equal(new[] { 20, 32, 120d, 18 }, rectangles[0]);
                Assert.Equal(new[] { 299.999999, 32, .000001, 18 }, rectangles[1]);
            }
        }

    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void DirectTableContactsUseTheSharedAuthoredCoordinate(PdfVersion version)
    {
        var fill = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0, TableHeaderFill = new(0, 0, 0) };
        PdfPlacement Cell(string id, PdfBox box, double size = 10) =>
            new(new PdfTable(id, [""], []) { Style = fill with { FontSize = size } }, box);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());

        foreach (var (start, increment, x, y) in new[]
        {
            (.00000049999999, .000001, 48.000002m, 31.999998m),
            (.00000050000001, 0d, 48m, 32m),
            (.0000005000100001, 0d, 48m, 32m)
        })
        foreach (var horizontal in new[] { true, false })
        foreach (var wrappedIndex in new[] { -1, 0, 1 })
        foreach (var reverse in new[] { false, true })
        {
            var width = 48 + increment;
            var height = 18 + increment;
            var secondWidth = increment == 0 ? .0000006 : 24;
            PdfPlacement[] placements = horizontal
                ? [Cell("first", new(start, 0, width, 18)), Cell("second", new(start + width, 0, secondWidth, 18))]
                : [Cell("first", new(0, start, 300, height), height), Cell("second", new(0, start + height, 300, 18))];
            if (wrappedIndex >= 0)
                placements[wrappedIndex] = new(new PdfSection("wrapper", [placements[wrappedIndex]]), new PdfBox(0, 0, 300, 50));
            var page = new PdfPage(Size(300, 50), [.. (reverse ? placements.Reverse() : placements)]);
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Shared authored table coordinates", "en", "report-font", [page]),
                output, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var rectangles = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re")
                .Select(op => op.Operands.Select(value => (decimal)PdfInspector.Number(value)).ToArray()).ToArray();
            Assert.Equal(2, rectangles.Length);
            var (first, second) = reverse ? (rectangles[1], rectangles[0]) : (rectangles[0], rectangles[1]);
            if (horizontal)
            {
                Assert.Equal(x, first[0] + first[2]);
                Assert.Equal(x, second[0]);
                Assert.True(second[2] >= .000001m);
            }
            else
            {
                Assert.Equal(y, first[1]);
                Assert.Equal(y, second[1] + second[3]);
            }
        }

        foreach (var reverse in new[] { false, true })
        {
            PdfPlacement[] separated = [Cell("narrow", new(47.9999999, 0, .00000060002, 18)),
                Cell("lower", new(48.00000049998, 25, 24, 18))];
            var page = new PdfPage(Size(300, 60), [.. (reverse ? separated.Reverse() : separated)]);
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Disjoint table edges", "en", "report-font", [page]),
                output, TestContext.Current.CancellationToken);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var narrow = new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "re").ElementAt(reverse ? 1 : 0);
            Assert.Equal(new[] { 48m, 42, .000001m, 18 }, narrow.Operands.Select(value => (decimal)PdfInspector.Number(value)));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TablePaddingUsesTheAbsoluteInnerEdges(PdfVersion version)
    {
        var fill = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0),
            BorderWidth = 0, TableHeaderFill = new(0, 0, 0) };
        PdfStack Padded(string id, double pad) => new(id, [new PdfTable(id + "-table", [""], []) { Style = fill }])
            { Style = new PdfStyle { Padding = new PdfInsets(0, pad, 0, pad) } };
        List<PdfPage> pages = [];
        foreach (var (pad, width) in new[] { (.0000006, .0000022), (12.0000006, 24.0000022), (12.0000006, 25.0000012) })
        {
            var id = FormattableString.Invariant($"{pad}-{width}");
            var size = Size(300, 40);
            pages.Add(new(size, [new(Padded("alone-" + id, pad), new PdfBox(0, 0, width, 40))]));
            pages.Add(new(size, [new(new PdfRow("fixed-" + id, [new(PdfColumn.Weight(), Padded("fixed-pad-" + id, pad))]),
                new PdfBox(0, 0, width, 40))]));
            pages.Add(new(Size(width, 40), [], Flow: new PdfPageFlow(
                [new PdfRow("flow-" + id, [new(PdfColumn.Weight(), Padded("flow-pad-" + id, pad))])], new PdfInsets(0))));
        }

        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        using var output = new MemoryStream();
        var result = engine.Render(new PdfDocument("Absolute inset paint", "en", "report-font", [.. pages]),
            output, TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
        var pdf = new PdfInspector(output.ToArray());
        var expected = new[] { new[] { .000001m, 22, .000001m, 18 }, new[] { 12.000001m, 22, .000001m, 18 },
            new[] { 12.000001m, 22, 1, 18 } };
        for (var index = 0; index < pdf.Pages.Length; index++)
        {
            var rectangle = Assert.Single(pdf.Operations(index), operation => operation.Name == "re");
            Assert.Equal(expected[index / 3], rectangle.Operands.Select(value => (decimal)PdfInspector.Number(value)));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void APositionedTableCannotMoveToMakeRoomForAnAdjacentSlot(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0,
            Padding = new PdfInsets(0), BorderWidth = 0 };
        var section = new PdfSection("section",
            [new(new PdfTable("positioned", [""], []) { Style = style }, new PdfBox(.000001, 0, .000001, 18))]);
        var row = new PdfRow("row", [new(PdfColumn.Fixed(.0000022), section),
            new(PdfColumn.Weight(), new PdfTable("adjacent", ["", "", ""], []) { Style = style })]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());

        foreach (var width in new[] { .000004, .000005 })
        {
            var page = new PdfPage(Size(width, 40), [new(row, new PdfBox(0, 0, width, 40))]);
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Preserved manual table origin", "en", "report-font", [page]),
                output, TestContext.Current.CancellationToken);
            if (width == .000004)
            {
                Assert.False(result.Succeeded);
                Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
                continue;
            }
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var pdf = new PdfInspector(output.ToArray());
            var leftEdges = pdf.Operations(0).Where(operation => operation.Name == "re")
                .Select(operation => (decimal)PdfInspector.Number(operation.Operands[0]));
            Assert.Equal(new[] { .000001m, .000002m, .000003m, .000004m }, leftEdges);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TheEmittedTableSurfaceMustClearTheRaisedFooter(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0), BorderWidth = 0 };
        var footer = style with { Font = "raised", FontSize = 10.000002, LineSpacing = 1.5 };
        var theme = new PdfTheme { Roles = ImmutableDictionary<string, PdfStyle>.Empty.Add("Footer", footer) };
        var table = new PdfTable("table", ["V"], []) { Style = style };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        foreach (var block in new PdfBlock[] { table, new PdfStack("group", [table]) })
        {
            foreach (var (height, margin, fits) in new[]
            {
                (50.99999955, 8.3999948, true), (50.99999955, 8.39999508, false),
                (51d, 8.39999508, true), (51d, 8.3999952, true)
            })
            {
                var flow = new PdfPageFlow([block], new PdfInsets(margin, 0, 0, 0), Footer: "A");
                var page = new PdfPage(Size(100, height), [], Flow: flow);
                var document = new PdfDocument("Table surface and footer", "en", "report-font", [page], theme);
                using var output = new MemoryStream();
                var result = engine.Render(document, output, TestContext.Current.CancellationToken);
                if (!fits)
                {
                    Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                    Assert.Equal(0, output.Length);
                    continue;
                }
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                var rectangle = Assert.Single(new PdfInspector(output.ToArray()).Operations(0), op => op.Name == "re");
                Assert.Equal(24.600005, PdfInspector.Number(rectangle.Operands[1]));
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ARowThatRoundingWouldClipMovesWithItsRepeatedHeader(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var seed = new PdfParagraph("seed", "V") { Style = style with { ParagraphSpacing = 12.57999675 } };
        var table = new PdfTable("table", ["V"], [["V"], ["A"]]) { Style = style with { FontSize = 18.000001 } };
        var page = new PdfPage(Size(100, 80), [], Flow: new PdfPageFlow([seed, table], new PdfInsets(0)));
        var document = new PdfDocument("Repeated table origin rounding", "en", "report-font", [page]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(overhang: true)));
        using var output = new MemoryStream();
        var result = engine.Render(document, output, TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
        Assert.Equal(2, result.PageCount);
        var baselines = new PdfInspector(output.ToArray()).Operations(1).Where(op => op.Name == "Tm")
            .Select(op => PdfInspector.Number(op.Operands[5]));
        Assert.Equal(new[] { 61.999999, 43.999998 }, baselines);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void HeadingInkClearsBothHorizontalPageEdges(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(overhang: true)));
        var token = TestContext.Current.CancellationToken;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, Padding = new PdfInsets(0) };
        foreach (var x in new[] { 0d, 94d })
        {
            var heading = new PdfHeading("edge", 1, "A") { Style = style };
            using var rejected = new MemoryStream();
            var fixedPage = new PdfPage(Size(100, 40), [new(heading, new PdfBox(x, 5, 6, 10))]);
            var result = engine.Render(Document(fixedPage), rejected, token);
            Assert.False(result.Succeeded);
            Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
            Assert.Equal(0, rejected.Length);

            using var flowed = new MemoryStream();
            var flow = new PdfPageFlow([heading], new PdfInsets(5, 94 - x, 0, x));
            Assert.Equal(1, engine.Render(Document(new PdfPage(Size(100, 40), [], Flow: flow)), flowed, token).PageCount);
            var matrix = Assert.Single(new PdfInspector(flowed.ToArray()).Operations(0), op => op.Name == "Tm");
            Assert.Equal(x == 0 ? 1 : 93, PdfInspector.Number(matrix.Operands[4]));
        }

        static PdfDocument Document(PdfPage page) => new("Horizontal heading edge", "en", "report-font", [page]);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void KeepWithNextAndNestedParagraphsUsePhysicalInkClearance(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(overhang: true)));
        var token = TestContext.Current.CancellationToken;
        using var headed = new MemoryStream();
        Assert.Equal(2, engine.Render(Document(30, new PdfHeading("heading", 1, "V") { Style = style }, Paragraph("following", "A")),
            headed, token).PageCount);
        var headingPages = new PdfInspector(headed.ToArray());
        Assert.Single(headingPages.Operations(0), op => op.Name == "Tm");
        Assert.Equal(2, headingPages.Operations(1).Count(op => op.Name == "Tm"));

        using var atomic = new MemoryStream();
        Assert.Equal(2, engine.Render(Document(20, new PdfStack("atomic", [Paragraph("nested", "A")])), atomic, token).PageCount);
        var atomicPages = new PdfInspector(atomic.ToArray());
        Assert.Equal(10, PdfInspector.Number(Assert.Single(atomicPages.Operations(1), op => op.Name == "Tm").Operands[5]));

        PdfParagraph Paragraph(string id, string text) => new(id, text) { Style = style };

        PdfDocument Document(double height, params PdfBlock[] tail) => new("Physical fragment", "en", "report-font",
            [new(Size(100, height), [], Flow: new PdfPageFlow([Paragraph("seed", "V"), .. tail], new PdfInsets(0)))]);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void RaisedOriginalAndRepeatedTableHeadersFitTheirRows(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(raisedA: true)));
        var token = TestContext.Current.CancellationToken;
        using var tooShort = new MemoryStream();
        var rejected = engine.Render(Document(36), tooShort, token);
        Assert.False(rejected.Succeeded);
        Assert.Equal("LAY005", Assert.Single(rejected.Diagnostics).Id);
        Assert.Equal(0, tooShort.Length);

        using var taller = new MemoryStream();
        Assert.Equal(2, engine.Render(Document(46), taller, token).PageCount);
        var pdf = new PdfInspector(taller.ToArray());
        Assert.Single(TagInspector.Validate(pdf), role => role == "/TH");
        for (var page = 0; page < 2; page++)
        {
            var baseline = PdfInspector.Number(pdf.Operations(page).First(op => op.Name == "Tm").Operands[5]);
            Assert.Equal(26.4, baseline);
            Assert.InRange(baseline + 19.6, 0, 46);
        }

        using var tiny = new MemoryStream();
        Assert.Equal(2, engine.Render(Document(37, 1), tiny, token).PageCount);
        var tinyPdf = new PdfInspector(tiny.ToArray());
        for (var page = 0; page < 2; page++)
            Assert.Equal(35.04, PdfInspector.Number(tinyPdf.Operations(page).First(op => op.Name == "Tm").Operands[5]));

        PdfDocument Document(double height, double pointSize = 10)
        {
            var table = new PdfTable("table", ["A"], [["V"], ["V"]], [PdfColumn.Weight()])
                { Style = new PdfStyle { FontSize = pointSize, Padding = new PdfInsets(0) } };
            return new("Tall header", "en", "report-font",
                [new PdfPage(Size(120, height), [], Flow: new PdfPageFlow([table], new PdfInsets(0)))]);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AutomaticStackAndDirectFlowHonorTheSameTableInkClearance(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var token = TestContext.Current.CancellationToken;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var heading = new PdfHeading("heading", 1, "A") { Style = style };
        var plain = new PdfTable("header", ["V"], []) { Style = style };
        var wrapped = new PdfStack("wrapper", [plain]);
        Assert.Equal(new double[] { 18, 8 }, Baselines(Document(28, heading, plain)));
        Assert.Equal(new double[] { 18, 8 }, Baselines(Document(28, heading, wrapped)));
        using var shortPage = new MemoryStream();
        var rejected = engine.Render(Document(27.999999, heading, wrapped), shortPage, token);
        Assert.Equal("LAY005", Assert.Single(rejected.Diagnostics).Id);
        Assert.Equal(0, shortPage.Length);

        var paragraph = new PdfParagraph("previous", "A") { Style = style };
        var raised = new PdfTable("raised", ["A"], []) { Style = style with { Font = "raised" } };
        Assert.Equal(new double[] { 30, 8.5 }, Baselines(Document(40, paragraph, raised)));
        Assert.Equal(new double[] { 30, 8.5 }, Baselines(Document(40, new PdfStack("stack", [paragraph, raised]))));

        var raisedAfterTable = paragraph with { Style = style with { Font = "raised", Padding = new PdfInsets(0, 0, 0, 40) } };
        foreach (var (header, height, expected) in new (string, double, double[])[]
                 { ("", 28, [0]), ("V", 29.6, [19.6, 0]) })
        {
            var narrow = new PdfTable("narrow", [header], [], [PdfColumn.Fixed(8)]) { Style = style };
            var stack = new PdfStack("inner", [narrow]);
            var row = new PdfRow("row", [new(PdfColumn.Weight(), stack)]);
            Assert.Equal(expected, Baselines(Document(height, narrow, raisedAfterTable)));
            Assert.Equal(expected, Baselines(Document(height, stack, raisedAfterTable)));
            Assert.Equal(expected, Baselines(Document(height, new PdfStack("outer", [row, raisedAfterTable]))));
        }

        var opaque = new PdfTable("opaque", ["V"], [])
        {
            Style = style with { FontSize = 8, TextColor = new(255, 255, 255), TableHeaderFill = new(0, 0, 0) }
        };
        Assert.Equal(new double[] { 29.6, 0 }, Baselines(Document(37.6, opaque, raisedAfterTable)));
        Assert.Equal(new double[] { 29.6, 0 }, Baselines(Document(37.6, new PdfStack("both", [opaque, raisedAfterTable]))));
        using var tightened = new MemoryStream();
        Assert.Equal(2, engine.Render(Document(37.599999, opaque, raisedAfterTable), tightened, token).PageCount);
        using var tightStack = new MemoryStream();
        var rejectedStack = engine.Render(Document(37.599999, new PdfStack("both", [opaque, raisedAfterTable])), tightStack, token);
        Assert.Equal("LAY005", Assert.Single(rejectedStack.Diagnostics).Id);
        Assert.Equal(0, tightStack.Length);

        double[] Baselines(PdfDocument document)
        {
            using var output = new MemoryStream();
            Assert.Equal(1, engine.Render(document, output, token).PageCount);
            return new PdfInspector(output.ToArray()).Operations(0).Where(op => op.Name == "Tm")
                .Select(op => PdfInspector.Number(op.Operands[5])).ToArray();
        }

        static PdfDocument Document(double height, params PdfBlock[] content) => new("Table clearance", "en", "report-font",
            [new(Size(100, height), [], Flow: new PdfPageFlow([.. content], new PdfInsets(0, 0, 0, 5)))]);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TableSurfacesStayBehindInkFromNeighboringCellsAndPriorBlocks(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var token = TestContext.Current.CancellationToken;
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var table = new PdfTable("table", ["A", ""], [["V", ""], ["V", ""]], [PdfColumn.Fixed(6), PdfColumn.Weight()])
            { Style = style };
        var flow = new PdfPageFlow([table], new PdfInsets(10));
        using var twoPages = new MemoryStream();
        Assert.Equal(2, engine.Render(Document(new(Size(100, 60), [], Flow: flow)), twoPages, token).PageCount);
        var pdf = new PdfInspector(twoPages.ToArray());
        for (var page = 0; page < 2; page++)
        {
            var paints = pdf.Operations(page).Where(op => op.Name is "re" or "Tm").ToArray();
            Assert.Equal("re", paints[0].Name);
            Assert.Equal(new double[] { 16, 32, 74, 18 }, paints[1].Operands.Select(PdfInspector.Number).ToArray());
            Assert.Equal("Tm", paints[2].Name);
        }

        var tall = new PdfParagraph("previous", "A") { Style = style with { FontSize = 140 } };
        var empty = new PdfTable("blank", [""], [[""]]) { Style = style };
        using var underlay = new MemoryStream();
        var pageFlow = new PdfPageFlow([tall, empty], new PdfInsets(0, 0, 0, 5));
        Assert.Equal(1, engine.Render(Document(new(Size(200, 200), [], Flow: pageFlow)), underlay, token).PageCount);
        var masked = new PdfInspector(underlay.ToArray());
        var sequence = masked.Operations(0).Where(op => op.Name is "re" or "Tm").ToArray();
        Assert.Equal(new[] { "Tm", "re", "re" }, sequence.Select(op => op.Name).ToArray());
        Assert.Equal(new[] { 24d, 42d }, sequence.Skip(1).Select(op => PdfInspector.Number(op.Operands[1])).Order().ToArray());
        Assert.True(HasGlyphProtection(masked));

        static PdfDocument Document(PdfPage page) => new("Table paint order", "en", "report-font", [page]);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TablesAndNestedParagraphsClearRaisedFooterInk(PdfVersion version)
    {
        var fonts = new FooterInkFonts();
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var footer = new PdfStyle { Font = "raised", FontSize = 10, LineSpacing = 1.25 };
        var engine = new PdfEngine(new PdfEngineOptions(version), fonts);
        var token = TestContext.Current.CancellationToken;
        var table = new PdfTable("header", ["V"], []) { Style = style };
        var seed = new PdfParagraph("seed", "V") { Style = style };
        using var rejected = new MemoryStream();
        var failure = engine.Render(Document(31, table), rejected, token);
        Assert.False(failure.Succeeded);
        Assert.Equal("LAY005", Assert.Single(failure.Diagnostics).Id);
        Assert.Equal(0, rejected.Length);

        using var fitting = new MemoryStream();
        Assert.Equal(1, engine.Render(Document(40.1, table), fitting, token).PageCount);

        var wrapped = new PdfStack("wrapped", [table]);
        using var wrappedFit = new MemoryStream();
        Assert.Equal(1, engine.Render(Document(40.1, wrapped), wrappedFit, token).PageCount);
        using var wrappedShort = new MemoryStream();
        var wrappedFailure = engine.Render(Document(40.099999, wrapped), wrappedShort, token);
        Assert.Equal("LAY005", Assert.Single(wrappedFailure.Diagnostics).Id);
        Assert.Equal(0, wrappedShort.Length);

        using var tableFlow = new MemoryStream();
        Assert.Equal(2, engine.Render(Document(41, seed, table), tableFlow, token).PageCount);

        using var stackFlow = new MemoryStream();
        var stack = new PdfStack("atomic", [new PdfParagraph("nested", "A") { Style = style }]);
        Assert.Equal(2, engine.Render(Document(39, seed, stack), stackFlow, token).PageCount);

        PdfDocument Document(double height, params PdfBlock[] blocks) => new("Raised footer", "en", "report-font",
            [new(Size(100, height), [], Flow: new PdfPageFlow([.. blocks], new PdfInsets(0), Footer: "A"))])
        {
            Theme = new PdfTheme { Roles = ImmutableDictionary<string, PdfStyle>.Empty.Add("Footer", footer) }
        };
    }


    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void KeepWithNextAccountsForClearanceBetweenFragments(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var flow = new PdfPageFlow(
            [new PdfParagraph("seed", "V") { Style = style }, new PdfHeading("heading", 1, "A") { Style = style },
                new PdfParagraph("raised-text", "A") { Style = style with { Font = "raised" } }],
            new PdfInsets(0, 0, 0, 5));
        var page = new PdfPage(Size(100, 35), [], Flow: flow);
        var source = new PdfDocument("Consecutive fragment clearance", "en", "report-font", [page]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        using var output = new MemoryStream();
        Assert.Equal(2, engine.Render(source, output, TestContext.Current.CancellationToken).PageCount);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal(new[] { 25d }, Baselines(0));
        Assert.Equal(new[] { 25d, 3.5 }, Baselines(1));

        IEnumerable<double> Baselines(int index) => pdf.Operations(index).Where(op => op.Name == "Tm")
            .Select(op => PdfInspector.Number(op.Operands[5]));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FlowingLinksAndStackTextRetainPaintNearTableAndFooter(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var token = TestContext.Current.CancellationToken;
        var link = new PdfLink("adjacent", "A", "https://example.com", true) { Style = style };
        var stack = new PdfStack("stack", [new PdfParagraph("nested", "A") { Style = style }]);
        var list = new PdfList("list", [new PdfListItem("V", "A")], PdfListNumbering.Disc) { Style = style with { FontSize = 20 } };
        foreach (var first in new PdfBlock[] { link, stack, list })
        {
            var table = new PdfTable("next", ["V"], []) { Style = style };
            var flow = new PdfPageFlow([first, table], new PdfInsets(0, 0, 0, 5));
            var source = new PdfDocument("Flowing descender next to a table", "en", "report-font",
                [new PdfPage(Size(100, 40), [], Flow: flow)]);
            using var output = new MemoryStream();
            Assert.Equal(1, engine.Render(source, output, token).PageCount);
            var pdf = new PdfInspector(output.ToArray());
            var paint = pdf.Operations(0).Where(op => op.Name is "re" or "Tm").ToArray();
            Assert.True(HasGlyphProtection(pdf));
            Assert.Contains(paint, op => op.Name == "re" && Math.Abs(PdfInspector.Number(op.Operands[1]) - (first == list ? 1.1 : 12)) < .000001);
            Assert.Equal(first == list ? 3 : 2, paint.Count(op => op.Name == "Tm"));
        }

        using var rejected = new MemoryStream();
        var result = engine.Render(Footer(36.199999), rejected, token);
        Assert.False(result.Succeeded);
        Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
        Assert.Equal(0, rejected.Length);

        using var exact = new MemoryStream();
        Assert.Equal(1, engine.Render(Footer(36.2), exact, token).PageCount);
        var operations = new PdfInspector(exact.ToArray()).Operations(0);
        var rule = Assert.Single(operations, op => op.Name == "re");
        Assert.Equal(24.6, PdfInspector.Number(rule.Operands[1]));
        Assert.Equal(.6, PdfInspector.Number(rule.Operands[3]));

        PdfDocument Footer(double height)
        {
            var raised = style with { Font = "raised", LineSpacing = 1.5 };
            var flow = new PdfPageFlow([link with { Text = "V", Style = raised }], new PdfInsets(0), Footer: "A");
            return new PdfDocument("Link underline and footer", "en", "report-font",
                [new PdfPage(Size(100, height), [], Flow: flow)])
            {
                Theme = new PdfTheme { Roles = ImmutableDictionary<string, PdfStyle>.Empty.Add("Footer", raised) }
            };
        }
    }


    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TablesPreserveTextThroughBlankAndStackedPlacements(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var paragraph = new PdfParagraph("leading", "A") { Style = style };
        var blank = new PdfParagraph("blank", "") { Style = style with { FontSize = 1 } };
        var table = new PdfTable("header", ["V"], []) { Style = style };
        var heading = new PdfHeading("leading", 1, "A") { Style = style };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        Check(40, [paragraph, blank, table], [30, 19]);
        Check(40, [new PdfStack("container", [paragraph, table])], [30, 20]);
        Check(28, [heading, table], [18, 8]);

        void Check(double height, ImmutableArray<PdfBlock> content, double[] baselines)
        {
            var flow = new PdfPageFlow(content, new PdfInsets(0, 0, 0, 5));
            var source = new PdfDocument("Adjacent text and table surface", "en", "report-font",
                [new PdfPage(Size(100, height), [], Flow: flow)]);
            using var output = new MemoryStream();
            Assert.Equal(1, engine.Render(source, output, TestContext.Current.CancellationToken).PageCount);
            var pdf = new PdfInspector(output.ToArray());
            var paint = pdf.Operations(0).Where(op => op.Name is "re" or "Tm").ToArray();
            Assert.Equal("Tm", paint[0].Name);
            Assert.True(HasGlyphProtection(pdf));
            Assert.Equal(baselines, paint.Where(op => op.Name == "Tm").Select(op => PdfInspector.Number(op.Operands[5])));
        }
    }

    private static bool HasGlyphProtection(PdfInspector pdf, int page = 0)
    {
        var resources = PdfInspector.Dictionary(pdf.Pages[page]["Resources"]);
        if (!resources.TryGetValue("XObject", out var objects))
            return false;
        foreach (var reference in PdfInspector.Dictionary(objects).Values)
        {
            var form = PdfInspector.Dictionary(pdf.Resolve(reference));
            if (form["Subtype"] is not "/Form" || !form.TryGetValue("Resources", out var rawResources))
                continue;
            var formResources = PdfInspector.Dictionary(rawResources);
            if (formResources.TryGetValue("ExtGState", out var states) && PdfInspector.Dictionary(states).Values.Any(state =>
                    PdfInspector.Dictionary(pdf.Resolve(state)).ContainsKey("SMask")))
                return true;
        }
        return false;
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FlowingListInkFitsThePageBeforePaint(PdfVersion version)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0, Padding = new PdfInsets(0) };
        var list = new PdfList("edge-list", [new PdfListItem("A", "V")], PdfListNumbering.Disc)
        { Style = style with { FontSize = 20 } };
        var engine = new PdfEngine(new PdfEngineOptions(version), new FooterInkFonts());
        var token = TestContext.Current.CancellationToken;
        using var rejected = new MemoryStream();
        var result = engine.Render(Document(43.399999, "A", list), rejected, token);
        Assert.False(result.Succeeded);
        Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
        Assert.Equal(0, rejected.Length);

        using var exact = new MemoryStream();
        Assert.Equal(1, engine.Render(Document(43.4, "A", list), exact, token).PageCount);
        var ops = new PdfInspector(exact.ToArray()).Operations(0).Where(op => op.Name == "Tm").ToArray();
        Assert.Equal(23.4, PdfInspector.Number(ops[0].Operands[5]), precision: 6);
        Assert.Equal(0, PdfInspector.Number(ops[^1].Operands[5]), precision: 6);

        using var continued = new MemoryStream();
        Assert.Equal(2, engine.Render(Document(30, null, new PdfParagraph("previous", "V") { Style = style }, list),
            continued, token).PageCount);

        PdfDocument Document(double height, string? footer, params PdfBlock[] content) =>
            new("Physical list ink", "en", "report-font",
                [new PdfPage(Size(100, height), [], Flow: new PdfPageFlow([.. content], new PdfInsets(0, 0, 0, 5), Footer: footer))])
            {
                Theme = new PdfTheme { Roles = ImmutableDictionary<string, PdfStyle>.Empty.Add("Footer", style with { Font = "raised" }) }
            };
    }

    private sealed class FooterInkFonts : IPdfAssetResolver
    {
        public ReadOnlyMemory<byte>? Resolve(string name, CancellationToken token) => name switch
        {
            "report-font" => TrueTypeFixture.Create(overhang: true),
            "raised" => TrueTypeFixture.Create(raisedA: true),
            "red-pixel" => new byte[] { 234, 20, 40 },
            _ => null
        };

        public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string name, CancellationToken token) =>
            ValueTask.FromResult(Resolve(name, token));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FlowDecorationsKeepInkOnThePageWithoutChargingBlankLineSpaceTwice(PdfVersion version)
    {
        var fonts = new FooterInkFonts();
        var engine = new PdfEngine(new PdfEngineOptions(version), fonts);
        var token = TestContext.Current.CancellationToken;
        Check(Document(40, "raised", 1, "V", header: "A"), [20.4, 20]);
        Check(Document(40, "report-font", 1, "V", footer: "A"), [30, 1.9]);
        Check(Document(36, "raised", 1, "A", header: "V"), [26, 6.4]);
        Check(Document(36, "raised", 1.5, "V", footer: "A"), [26, 5]);
        Check(Document(34.6, "raised", 1.5, "V", footer: "A"), [24.6, 5]);
        using var rejected = new MemoryStream();
        var failure = engine.Render(Document(34.599999, "raised", 1.5, "V", footer: "A"), rejected, token);
        Assert.False(failure.Succeeded);
        Assert.Equal("LAY005", Assert.Single(failure.Diagnostics).Id);
        Assert.Equal(0, rejected.Length);

        using var neighbors = new MemoryStream();
        var paragraph = new PdfParagraph("paragraph", "A");
        var table = new PdfTable("neighbor", ["V"], []);
        var theme = new PdfTheme { Defaults = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0 } };
        var adjacent = new PdfDocument("Flow decoration neighbors", "en", "report-font",
            [new(Size(100, 40), [], Flow: new PdfPageFlow([paragraph, table], new PdfInsets(0, 0, 0, 5)))], theme);
        Assert.Equal(1, engine.Render(adjacent, neighbors, token).PageCount);
        var adjacentPdf = new PdfInspector(neighbors.ToArray());
        var neighborOps = adjacentPdf.Operations(0);
        Assert.Equal(12, PdfInspector.Number(neighborOps.First(op => op.Name == "re").Operands[1]));
        Assert.Equal("Tm", neighborOps.First(op => op.Name is "re" or "Tm").Name);
        Assert.True(HasGlyphProtection(adjacentPdf));

        using var headingInk = new MemoryStream();
        var heading = new PdfHeading("raised-heading", 1, "A")
            { Style = new PdfStyle { Font = "raised", FontSize = 10, LineSpacing = 1, Padding = new PdfInsets(0) } };
        var headingPage = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([heading], new PdfInsets(0, 0, 0, 5)));
        Assert.Equal(1, engine.Render(adjacent with { Pages = [headingPage] }, headingInk, token).PageCount);
        var headingOps = new PdfInspector(headingInk.ToArray()).Operations(0);
        Assert.Equal(20.4, PdfInspector.Number(Assert.Single(headingOps, op => op.Name == "Tm").Operands[5]));

        using var tableInk = new MemoryStream();
        var raisedTable = new PdfTable("raised-table", ["A"], [])
            { Style = new PdfStyle { Font = "raised", FontSize = 10, LineSpacing = 1, Padding = new PdfInsets(0) } };
        var tablePage = new PdfPage(Size(100, 40), [], Flow: new PdfPageFlow([raisedTable], new PdfInsets(0, 0, 0, 5), Header: "A"));
        Assert.Equal(1, engine.Render(adjacent with { Pages = [tablePage] }, tableInk, token).PageCount);
        var tableOps = new PdfInspector(tableInk.ToArray()).Operations(0);
        Assert.Equal(new[] { 30d, 8.5 }, tableOps.Where(op => op.Name == "Tm").Select(op => PdfInspector.Number(op.Operands[5])));

        using var repeated = new MemoryStream();
        var repeatedTable = new PdfTable("repeated-table", ["V"], [["V"], ["V"]])
            { Style = new PdfStyle { FontSize = 10, LineSpacing = 1, Padding = new PdfInsets(0) } };
        var repeatedPage = new PdfPage(Size(100, 50), [],
            Flow: new PdfPageFlow([repeatedTable], new PdfInsets(0, 0, 0, 5), Header: "A"));
        Assert.Equal(2, engine.Render(adjacent with { Pages = [repeatedPage] }, repeated, token).PageCount);
        var repeatPdf = new PdfInspector(repeated.ToArray());
        for (var index = 0; index < 2; index++)
        {
            Assert.Equal("Tm", repeatPdf.Operations(index).First(op => op.Name is "re" or "Tm").Name);
            Assert.True(HasGlyphProtection(repeatPdf, index));
        }

        var preceding = new PdfParagraph("preceding", "V");
        var raisedBody = new PdfParagraph("raised-body", "A") { Style = new PdfStyle { Font = "raised" } };
        var followingPage = new PdfPage(Size(100, 36), [], Flow: new PdfPageFlow([preceding, raisedBody], new PdfInsets(0)));
        Check(adjacent with { Pages = [followingPage] }, [26, 6.4]);

        void Check(PdfDocument document, double[] baselines)
        {
            using var output = new MemoryStream();
            Assert.Equal(1, engine.Render(document, output, token).PageCount);
            var pdf = new PdfInspector(output.ToArray());
            Assert.Equal(baselines, pdf.Operations(0).Where(op => op.Name == "Tm").Select(op => PdfInspector.Number(op.Operands[5])));
        }

        static PdfDocument Document(double height, string font, double spacing, string text,
            string? header = null, string? footer = null) => new("Flow decoration ink", "en", font,
                [new(Size(100, height), [], Flow: new PdfPageFlow([new PdfParagraph("body", text)], new PdfInsets(0), header, footer))],
                new PdfTheme { Defaults = new PdfStyle { FontSize = 10, LineSpacing = spacing, ParagraphSpacing = 0 } });
    }

    [Fact]
    public void NestedFlowResolvesFixedWeightedAndStyledGeometry()
    {
        var styled = new PdfParagraph("left", "A")
        {
            StyleName = "strong",
            Style = new PdfStyle { FontSize = 12, Alignment = PdfTextAlignment.Right, Padding = new PdfInsets(2) }
        };
        var row = new PdfRow("row", [new(PdfColumn.Fixed(50), styled),
            new(PdfColumn.Weight(), new PdfParagraph("middle", "B")),
            new(PdfColumn.Weight(3), new PdfParagraph("right", "V"))]);
        var theme = new PdfTheme
        {
            Defaults = new PdfStyle { FontSize = 11 },
            Roles = ImmutableDictionary<string, PdfStyle>.Empty.Add("P", new PdfStyle { FontSize = 13 }),
            Named = ImmutableDictionary<string, PdfStyle>.Empty.Add("strong",
                new PdfStyle { FontSize = 15, TextColor = new PdfColor(255, 0, 0) })
        };
        var document = new PdfDocument("Grid", "en", "report-font",
            [new(PdfPageSize.Letter, [new(new PdfStack("stack", [row]), new(25, 30, 200, 100))])], theme);
        var engine = new PdfEngine(new PdfEngineOptions(defaultStyle: new PdfStyle { FontSize = 9, LineSpacing = 1.5 }),
            new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        var layout = engine.InspectLayout(document, token);
        Assert.Empty(layout.Diagnostics);
        Assert.Single(layout.Pages);
        var first = Assert.Single(layout.Items, item => item.ElementId == "left");
        var middle = Assert.Single(layout.Items, item => item.ElementId == "middle");
        var right = Assert.Single(layout.Items, item => item.ElementId == "right");
        Assert.Equal(new PdfBox(25, 30, 50, 22), first.Bounds);
        Assert.Equal(new PdfBox(75, 30, 37.5, 19.5), middle.Bounds);
        Assert.Equal(new PdfBox(112.5, 30, 112.5, 19.5), right.Bounds);
        Assert.Equal(12, first.Style.FontSize);
        Assert.Equal(13, middle.Style.FontSize);
        Assert.Equal(new PdfColor(255, 0, 0), first.Style.TextColor);
        Assert.True(first.DrawingOrder < middle.DrawingOrder);
        Assert.True(middle.DrawingOrder < right.DrawingOrder);
        using var output = new MemoryStream();
        Assert.True(engine.Render(document, output, token).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal(["/Document", "/Sect", "/Sect", "/P", "/P", "/P"], TagInspector.Validate(pdf));
        var firstMatrix = pdf.Operations(0).First(operation => operation.Name == "Tm");
        Assert.Equal([1, 0, 0, 1, 65.8, 748], firstMatrix.Operands.Select(PdfInspector.Number));
        var color = pdf.Operations(0).First(operation => operation.Name == "rg");
        Assert.Equal([1, 0, 0], color.Operands.Select(PdfInspector.Number));

        var recolored = document with
        {
            Theme = theme with { Named = theme.Named.SetItem("strong", theme.Named["strong"] with { TextColor = new PdfColor(0, 255, 0) }) }
        };
        var recoloredLayout = engine.InspectLayout(recolored, token);
        Assert.Equal(layout.Items.Select(item => item.Bounds), recoloredLayout.Items.Select(item => item.Bounds));
        using var recoloredOutput = new MemoryStream();
        Assert.True(engine.Render(recolored, recoloredOutput, token).Succeeded);
        var recoloredPdf = new PdfInspector(recoloredOutput.ToArray());
        Assert.Equal([0, 1, 0], recoloredPdf.Operations(0).First(op => op.Name == "rg").Operands.Select(PdfInspector.Number));
        Assert.Equal(TagInspector.Validate(pdf), TagInspector.Validate(recoloredPdf));

        var larger = styled with { Style = styled.Style! with { FontSize = 14 } };
        var enlargedRow = row with { Cells = row.Cells.SetItem(0, row.Cells[0] with { Content = larger }) };
        var page = document.Pages[0];
        var stack = ((PdfStack)page.Content[0].Block) with { Content = [enlargedRow] };
        var enlarged = document with { Pages = [page with { Content = [page.Content[0] with { Block = stack }] }] };
        Assert.Equal(new PdfBox(25, 30, 50, 25), Assert.Single(engine.InspectLayout(enlarged, token).Items,
            item => item.ElementId == "left").Bounds);
        using var enlargedOutput = new MemoryStream();
        Assert.True(engine.Render(enlarged, enlargedOutput, token).Succeeded);
        var enlargedPdf = new PdfInspector(enlargedOutput.ToArray());
        Assert.Equal([1, 0, 0, 1, 64.6, 746], enlargedPdf.Operations(0).First(op => op.Name == "Tm").Operands.Select(PdfInspector.Number));
        Assert.Equal(TagInspector.Validate(pdf), TagInspector.Validate(enlargedPdf));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void PaginationKeepsHeadingWithNextAndRepeatsVisualTableHeaders(PdfVersion version)
    {
        var pageSize = Size(150, 100);
        var body = new PdfPageFlow(
            [new PdfParagraph("intro", "A\nB\nC\nD\nE"),
             new PdfHeading("heading", 1, "Heading"), new PdfParagraph("body", "F\nG\nH\nI\nJ\nK\nL\nM\nN"),
             new PdfTable("table", ["Name", "Qty"], [["a", "1"], ["b", "2"], ["c", "3"], ["d", "4"]],
                [PdfColumn.Weight(2), PdfColumn.Weight()]),
             new PdfPageBreak("page-break"), new PdfParagraph("end", "End")], new PdfInsets(10));
        var document = new PdfDocument("Flow", "en", "report-font",
            [new(pageSize, [new(new PdfArtifact("decoration", new PdfVectorPath(
                [PdfVectorStep.Move(0, 0), PdfVectorStep.Line(8, 2), PdfVectorStep.Line(0, 4), PdfVectorStep.Close()],
                Fill: new PdfColor(10, 10, 10))), new(130, 4, 9, 5))], Flow: body),
             new(PdfPageSize.Letter.Rotate(), [])]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        var layout = engine.InspectLayout(document, token);
        Assert.Empty(layout.Diagnostics);
        Assert.Equal(7, layout.Pages.Length);
        Assert.Equal(PdfPageSize.Letter.Rotate(), layout.Pages[6]);
        Assert.Equal(1, Assert.Single(layout.Items, item => item.ElementId == "heading").PageIndex);
        Assert.Equal([1, 2], layout.Items.Where(item => item.ElementId == "body").Select(item => item.PageIndex));
        Assert.Equal([3, 3, 3, 3, 4], layout.Items.Where(item => item.ElementId == "table").Select(item => item.PageIndex));
        Assert.Equal(5, Assert.Single(layout.Items, item => item.ElementId == "end").PageIndex);
        using var output = new MemoryStream();
        Assert.True(engine.Render(document, output, token).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        var logical = new List<(int Page, int Mark)>();
        var roles = TagInspector.Validate(pdf, logical);
        Assert.Equal(5, roles.Count(role => role == "/TR"));
        Assert.Equal(2, roles.Count(role => role == "/TH"));
        var text = CompositionTests.MarkedText(pdf);
        Assert.Equal(["A", "B", "C", "D", "E", "Heading", "F", "G", "H", "I", "J", "K", "L", "M", "N",
            "Name", "Qty", "a", "1", "b", "2", "c", "3", "d", "4", "End"], logical.Select(mark => text[mark]));
        Assert.Equal("NameQtyd4", WholePageText(pdf, 4));
        Assert.Equal(new PdfBox(10, 10, 130, 20), Assert.Single(layout.Items, item => item.ElementId == "heading").Bounds);
    }

    [Fact]
    public void LargeFiniteProportionsMatchTheirNormalizedScaleInRowsAndTables()
    {
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(Render(2, 1), Render(1.3e308, 6.5e307));

        byte[] Render(double first, double second)
        {
            var columns = new[] { PdfColumn.Fixed(30), PdfColumn.Weight(first), PdfColumn.Weight(second) };
            var row = new PdfRow("row", [new(columns[0], new PdfParagraph("x", "X")),
                new(columns[1], new PdfParagraph("y", "Y")), new(columns[2], new PdfParagraph("z", "Z"))]);
            var table = new PdfTable("t", ["X", "Y", "Z"], [["1", "2", "3"]], [.. columns]);
            var page = new PdfPage(PdfPageSize.Letter,
                [new(row, new(25, 30, 240, 30)), new(table, new(25, 65, 240, 80))]);
            using var output = new MemoryStream();
            Assert.True(engine.Render(new PdfDocument("Proportions", "en", "report-font", [page]), output, token).Succeeded);
            return output.ToArray();
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void MultilineListItemsReserveTheirFullHeightInFixedAndFlowLayout(PdfVersion version)
    {
        var list = new PdfList("fixed", [new("1", "A\r\nB"), new("2", "C")], PdfListNumbering.Decimal)
            { Style = new PdfStyle { FontSize = 10, LineSpacing = 1 } };
        var fixedPage = new PdfPage(PdfPageSize.Letter, [new(list, new(20, 20, 160, 36))]);
        var flowPage = new PdfPage(PdfPageSize.Letter, [], Flow: new PdfPageFlow(
            [list with { Id = "flow" }, new PdfParagraph("next", "End")], new PdfInsets(20)));
        var doc = new PdfDocument("List items", "en", "report-font", [fixedPage, flowPage]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(56, Assert.Single(engine.InspectLayout(doc, token).Items, item => item.ElementId == "next").Bounds.Y);
        using var output = new MemoryStream();
        Assert.True(engine.Render(doc, output, token).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal(4, TagInspector.Validate(pdf).Count(role => role == "/LI"));
        Assert.Equal("1AB2C", WholePageText(pdf, 0));
        Assert.Equal("1AB2CEnd", WholePageText(pdf, 1));
    }

    [Fact]
    public void TableAlignmentSurvivesArchiveRoundTripAndRepeatedHeaders()
    {
        var table = new PdfTable("fixed", ["Label", "Qty"], [["Long", "1"], ["X", "123"], ["End", "7"]],
            [PdfColumn.Fixed(60), PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right }]);
        var fixedPage = new PdfPage(Size(150, 100), [new(table, new(10, 10, 130, 80))]);
        var flowTable = table with { Id = "flow" };
        var flowPage = new PdfPage(Size(150, 76), [], Flow: new PdfPageFlow([flowTable], new PdfInsets(10)));
        var saved = new PdfSavedDocument(new PdfDocument("Columns", "en", "report-font", [fixedPage, flowPage]),
            new PdfRenderSettings());
        var token = TestContext.Current.CancellationToken;
        var roundTrip = PdfArchive.LoadDocument(PdfArchive.SaveDocument(saved, cancellationToken: token), cancellationToken: token);
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        Assert.True(engine.Render(roundTrip.Document, output, token).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal(3, pdf.Pages.Length);
        var fixedX = TextStarts(0);
        Assert.Equal(8, fixedX.Length);
        Assert.Equal([13, 13, 13, 13], fixedX.Where((_, i) => i % 2 == 0));
        Assert.True(fixedX[3] > fixedX[5]);
        Assert.Equal(fixedX[3], fixedX[7]);
        Assert.Equal(fixedX[..6], TextStarts(1));
        Assert.Equal(fixedX[..2].Concat(fixedX[^2..]), TextStarts(2));

        double[] TextStarts(int page)
        {
            var starts = new List<double>();
            var firstGlyph = false;
            foreach (var operation in pdf.Operations(page))
            {
                if (operation.Name == "BT")
                    firstGlyph = true;
                if (firstGlyph && operation.Name == "Tm")
                {
                    starts.Add(PdfInspector.Number(operation.Operands[4]));
                    firstGlyph = false;
                }
            }
            return [.. starts];
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void NestedFixedAndFlowingTablesAgreeAtTheirFitBoundary(PdfVersion version)
    {
        var table = new PdfTable("matrix", ["ITEM\nCODE", "QTY"], [["ONE\nTWO\nTHREE", "1"]],
            [PdfColumn.Fixed(42), PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right }])
        {
            Style = new PdfStyle { Padding = new PdfInsets(0), LineSpacing = 1.2, BorderWidth = .25 }
        };
        var following = new PdfParagraph("after", "FOLLOW");
        var theme = new PdfTheme { Defaults = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0 } };
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        const string tableText = "ITEMCODEQTYONETWOTHREE1";

        // At 12 points per line the header and row use 24 and 36 points. The next paragraph uses 10.
        foreach (var delta in new[] { -.000001, 0, .000001 })
        {
            var group = new PdfStack("outer", [new PdfStack("inner", [table]), following]);
            var fixedPage = new PdfPage(Size(150, 120), [new(group, new(10, 10, 130, 70 + delta))]);
            var flowingPage = new PdfPage(Size(150, 90 + delta), [],
                Flow: new PdfPageFlow([table, following], new PdfInsets(10)));
            var document = new PdfDocument("Table fit", "en", "report-font", [fixedPage], theme);
            using var fixedOutput = new MemoryStream();
            using var flowingOutput = new MemoryStream();
            var fixedResult = engine.Render(document, fixedOutput, token);
            var flowingResult = engine.Render(document with { Pages = [flowingPage] }, flowingOutput, token);
            Assert.True(flowingResult.Succeeded, flowingResult.Diagnostics.FirstOrDefault()?.Message);
            var flowingPdf = new PdfInspector(flowingOutput.ToArray());

            if (delta < 0)
            {
                Assert.False(fixedResult.Succeeded);
                Assert.Equal("LAY005", Assert.Single(fixedResult.Diagnostics).Id);
                Assert.Equal(0, fixedOutput.Length);
                Assert.Equal(2, flowingResult.PageCount);
                Assert.Equal(tableText, WholePageText(flowingPdf, 0));
                Assert.Equal("FOLLOW", WholePageText(flowingPdf, 1));
                continue;
            }

            Assert.True(fixedResult.Succeeded, fixedResult.Diagnostics.FirstOrDefault()?.Message);
            Assert.Equal(1, fixedResult.PageCount);
            Assert.Equal(1, flowingResult.PageCount);
            var fixedPdf = new PdfInspector(fixedOutput.ToArray());
            Assert.Equal(tableText + "FOLLOW", WholePageText(fixedPdf, 0));
            Assert.Equal(tableText + "FOLLOW", WholePageText(flowingPdf, 0));
            Assert.Equal(2, TagInspector.Validate(fixedPdf).Count(role => role == "/TH"));
            Assert.Equal(2, TagInspector.Validate(flowingPdf).Count(role => role == "/TH"));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TaggedCellReadbackDetectsAnEqualTotalAmountSwap(PdfVersion version)
    {
        var expected = new[] { (Id: "S-01", Amount: "71.20"), (Id: "S-0I", Amount: "58.60") };
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;

        foreach (var swap in new[] { false, true })
        {
            var table = new PdfTable("ledger", ["Record", "EUR"],
                [[expected[0].Id, expected[swap ? 1 : 0].Amount], [expected[1].Id, expected[swap ? 0 : 1].Amount]]);
            var document = new PdfDocument("Allocation control", "en", "report-font",
                [new(Size(210, 120), [], Flow: new PdfPageFlow([table], new PdfInsets(10)))]);
            using var output = new MemoryStream();
            Assert.True(engine.Render(document, output, token).Succeeded);
            var pdf = new PdfInspector(output.ToArray());
            var logical = new List<(int Page, int Mark)>();
            Assert.Equal(3, TagInspector.Validate(pdf, logical).Count(role => role == "/TR"));
            var marked = CompositionTests.MarkedText(pdf);
            var values = logical.Select(mark => marked[mark]).ToArray();
            Assert.Equal(["Record", "EUR"], values[..2]);
            var rows = values.Skip(2).Chunk(2).Select(cells => (Id: cells[0], Amount: cells[1])).ToArray();
            Assert.Equal(expected.Select(row => row.Id), rows.Select(row => row.Id));
            Assert.Equal(129.80m, rows.Sum(row => decimal.Parse(row.Amount, System.Globalization.CultureInfo.InvariantCulture)));
            if (swap)
                Assert.Equal(new[] { (expected[0].Id, expected[1].Amount), (expected[1].Id, expected[0].Amount) }, rows);
            Assert.Equal(!swap, expected.SequenceEqual(rows));
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TableCellLanguagesRoundTripInFixedAndFlowLayouts(PdfVersion version)
    {
        var table = new PdfTable("fixed", ["Nom", "Qty"], [["Lait\nFrais", "7"], ["", "Dansk"], ["Names", "5"]])
        {
            CellLanguages = [new(0, 0, "fr-FR"), new(1, 0, "fr-CA"), new(2, 0, "de-DE"), new(2, 1, "da-DK"), new(3, 0, "en-GB")],
            Style = new PdfStyle { FontSize = 9, LineSpacing = 1.2 }
        };
        var fixedPage = new PdfPage(Size(150, 110), [new(table, new(10, 10, 130, 90))]);
        var flowPage = new PdfPage(Size(150, 70), [], Flow: new PdfPageFlow([table with { Id = "flow" }], new PdfInsets(10)));
        var document = new PdfDocument("Languages", "en-GB", "report-font", [fixedPage, flowPage]);
        var settings = new PdfRenderSettings(version);
        var token = TestContext.Current.CancellationToken;
        var saved = PdfArchive.SaveDocument(new PdfSavedDocument(document, settings), cancellationToken: token);
        var loaded = PdfArchive.LoadDocument(saved, cancellationToken: token);
        Assert.Equal(saved, PdfArchive.SaveDocument(loaded, cancellationToken: token));

        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        Assert.Equal(4, engine.Render(loaded.Document, output, token).PageCount);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal(4, TagInspector.Validate(pdf).Count(role => role == "/TH"));
        Assert.Equal("NomQtyLaitFrais7", WholePageText(pdf, 1));
        Assert.Equal("NomQtyDansk", WholePageText(pdf, 2));
        Assert.Equal("NomQtyNames5", WholePageText(pdf, 3));

        var structure = Element(pdf.Catalog["StructTreeRoot"]);
        var root = Assert.Single(Children(structure));
        string?[] expected = ["fr-FR", null, "fr-CA", null, "de-DE", "da-DK", "en-GB", null];
        Assert.Collection(Children(root), AssertLanguages, AssertLanguages);

        Dictionary<string, object> Element(object reference) => PdfInspector.Dictionary(pdf.Resolve(reference));
        IEnumerable<Dictionary<string, object>> Children(Dictionary<string, object> element)
            => PdfInspector.Array(element["K"]).Select(Element);

        void AssertLanguages(Dictionary<string, object> element)
        {
            Assert.Equal("/Table", element["S"]);
            var cells = Children(element).SelectMany(Children).ToArray();
            Assert.Equal(expected, cells.Select(cell => cell.TryGetValue("Lang", out var language)
                ? Encoding.ASCII.GetString(Assert.IsType<byte[]>(language)) : null));
            Assert.Empty(PdfInspector.Array(cells[4]["K"]));
        }
    }

    [Theory]
    [InlineData("row", "DEF001")]
    [InlineData("column", "DEF001")]
    [InlineData("duplicate", "DEF001")]
    [InlineData("empty", "DEF009")]
    [InlineData("malformed", "DEF009")]
    [InlineData("missing", "DEF009")]
    public void InvalidTableCellLanguageIsRejectedWithoutWriting(string scenario, string diagnostic)
    {
        ImmutableArray<PdfTableCellLanguage> languages = scenario switch
        {
            "row" => [new(2, 0, "en-GB")],
            "column" => [new(0, -1, "en-GB")],
            "duplicate" => [new(1, 0, "fr-FR"), new(1, 0, "da-DK")],
            "empty" => [new(0, 0, "")],
            "malformed" => [new(1, 0, "en_GB")],
            _ => [default]
        };
        var table = new PdfTable("t", ["Nom"], [["Lait"]]) { CellLanguages = languages };
        var document = new PdfDocument("Languages", "en-GB", "report-font",
            [new(Size(150, 90), [], Flow: new PdfPageFlow([table], new PdfInsets(10)))]);
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        var result = engine.Render(document, output, TestContext.Current.CancellationToken);
        Assert.Equal(diagnostic, Assert.Single(result.Diagnostics).Id);
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void PaginationConvergesAcrossADigitBoundaryAndPassLimitRejectsWithoutWriting()
    {
        var page = new PdfPage(Size(34, 90), [],
            Flow: new PdfPageFlow([new PdfParagraph("body", string.Join("\n", Enumerable.Repeat("A", 55)))],
                new PdfInsets(0), Header: "Pages {pages}"));
        var document = new PdfDocument("Page count", "en", "report-font", [page]);
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        foreach (var cap in new[] { 1, 2 })
        {
            var limited = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPaginationPasses = cap }), new CompositionTests.CountingFont());
            Assert.Equal("LAY007", Assert.Single(limited.Render(document, output, token).Diagnostics).Id);
            Assert.Equal(0, output.Length);
            Assert.True(output.CanWrite);
        }
        var bounded = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPaginationPasses = 3 }), new CompositionTests.CountingFont());
        var inspection = bounded.InspectLayout(document, token);
        Assert.Empty(inspection.Diagnostics);
        Assert.Equal(11, inspection.Pages.Length);
        Assert.Equal(11, bounded.Render(document, output, token).PageCount);
        using var above = new MemoryStream();
        var sparePass = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPaginationPasses = 4 }), new CompositionTests.CountingFont());
        Assert.Equal(11, sparePass.Render(document, above, token).PageCount);
        Assert.Equal(output.ToArray(), above.ToArray());
        var pdf = new PdfInspector(output.ToArray());
        var reading = new List<(int Page, int Mark)>();
        TagInspector.Validate(pdf, reading);
        Assert.Equal(55, reading.Count);
        Assert.All(Enumerable.Range(0, 11), pageIndex => Assert.Equal(2, pdf.Operations(pageIndex).Count(op =>
            op.Name == "BDC" && op.Operands[0] is "/Artifact")));
    }

    [Fact]
    public void LayoutRejectsOverflowAndHonorsPageAndCancellationLimits()
    {
        var sizes = Size(40, 60);
        var options = new PdfEngineOptions(limits: new() { MaxPages = 2 });
        var engine = new PdfEngine(options, new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        var tooWide = Source(new PdfParagraph("p", "aaaaaaaaaaaaaaaaaaaa"));
        Assert.Equal("LAY005", Assert.Single(engine.Render(tooWide, output, token).Diagnostics).Id);
        var tooTall = Source(new PdfTable("t", ["One"], [[string.Join("\n", Enumerable.Repeat("A", 10))]]));
        Assert.Equal("LAY005", Assert.Single(engine.Render(tooTall, output, token).Diagnostics).Id);
        var tooMany = Source(new PdfParagraph("p", string.Join("\n", Enumerable.Repeat("B", 10))));
        Assert.Equal("LAY002", Assert.Single(engine.Render(tooMany, output, token).Diagnostics).Id);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => engine.InspectLayout(tooMany, cancelled.Token));
        Assert.Equal(0, output.Length);
        Assert.True(engine.Render(Source(new PdfParagraph("p", "A")), output, token).Succeeded);

        PdfDocument Source(PdfBlock block) => new("Limits", "en", "report-font",
            [new(sizes, [], Flow: new PdfPageFlow([block], new PdfInsets(5)))]);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(-0.000001, true)]
    [InlineData(0.000001, false)]
    public void AbsolutePlacementHonorsThePhysicalPageEdge(double beyond, bool fits)
    {
        var size = Size(144, 72);
        var page = new PdfPage(size, [new(new PdfParagraph("p", "A"), new(72 + beyond, 52, 72, 20))]);
        var definition = new PdfDocument("Edge", "en", "report-font", [page]);
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        var inspected = engine.InspectLayout(definition, token);
        var rendered = engine.Render(definition, output, token);
        Assert.Equal(fits, rendered.Succeeded);
        if (fits)
        {
            Assert.Empty(inspected.Diagnostics);
            Assert.Equal(page.Content[0].Box, Assert.Single(inspected.Items).Bounds);
        }
        else
        {
            Assert.Equal("LAY005", Assert.Single(inspected.Diagnostics).Id);
            Assert.Equal(inspected.Diagnostics.ToArray(), rendered.Diagnostics.ToArray());
            Assert.Equal(0, output.Length);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void SignedVectorOperandsMeetTheLimitOnBothAxes(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        foreach (var limit in new[] { -32767.0, 32767.0 })
        {
            var inner = limit - Math.Sign(limit) * 2;
            var shift = -Math.Min(limit, inner);
            foreach (var horizontal in new[] { true, false })
            {
                var transform = horizontal ? new PdfTransform(1, 0, 0, 1, shift, 0)
                    : new PdfTransform(1, 0, 0, 1, 0, shift);
                foreach (var delta in new[] { -.000001, 0, .000001 })
                {
                    var edge = limit + Math.Sign(limit) * delta;
                    var steps = horizontal
                        ? ImmutableArray.Create(PdfVectorStep.Move(edge, 0), PdfVectorStep.Line(inner, 0),
                            PdfVectorStep.Line(inner, 2), PdfVectorStep.Line(edge, 2), PdfVectorStep.Close())
                        : [PdfVectorStep.Move(0, edge), PdfVectorStep.Line(0, inner),
                            PdfVectorStep.Line(2, inner), PdfVectorStep.Line(2, edge), PdfVectorStep.Close()];
                    var path = new PdfVectorPath(steps, Fill: new PdfColor(0, 0, 0), Transform: transform);
                    var page = new PdfPage(Size(144, 72), [new(new PdfArtifact("mark", path), new(0, 0, 4, 4))]);
                    var document = new PdfDocument("Signed coordinate proof", "en", "report-font", [page]);
                    using var output = new MemoryStream();
                    var result = engine.Render(document, output, token);
                    if (delta > 0)
                    {
                        Assert.False(result.Succeeded);
                        Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                        Assert.Equal(0, output.Length);
                        continue;
                    }

                    Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
                    Assert.Equal(1, result.PageCount);
                    var pdf = new PdfInspector(output.ToArray());
                    var ops = pdf.Operations(0);
                    Assert.Equal(horizontal ? [edge, 0] : new[] { 0, edge },
                        Assert.Single(ops, op => op.Name == "m").Operands.Select(PdfInspector.Number));
                    var transforms = ops.Where(op => op.Name == "cm").ToArray();
                    Assert.Collection(transforms,
                        pageCoordinates => Assert.Equal([1, 0, 0, -1, 0, 72], pageCoordinates.Operands.Select(PdfInspector.Number)),
                        local => Assert.Equal([1, 0, 0, 1, transform.X, transform.Y], local.Operands.Select(PdfInspector.Number)));
                    Assert.Equal([0, 0, 4, 4], Assert.Single(ops, op => op.Name == "re").Operands.Select(PdfInspector.Number));
                    Assert.Equal(["/Document"], TagInspector.Validate(pdf));
                }
            }
        }
    }

    [Fact]
    public void SeededGeometryTerminatesWithContainedBoundsOrAStableRejection()
    {
        var random = new Random(70301);
        const int knownFitSample = 9; // Five short lines on a 133 by 113 pt page with 10 pt margins.
        var engine = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPages = 4 }), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        var rejected = 0;
        for (var sample = 0; sample < 45; sample++)
        {
            var width = random.Next(15, 160);
            var height = random.Next(25, 230);
            var margin = random.Next(0, 20);
            var lines = random.Next(1, 55);
            var flow = new PdfPageFlow([new PdfParagraph("p", string.Join('\n', Enumerable.Repeat("Ab", lines)))], new(margin));
            var definition = new PdfDocument("Seeded geometry", "en", "report-font", [new(Size(width, height), [], Flow: flow)]);
            var inspected = engine.InspectLayout(definition, token);
            using var output = new MemoryStream();
            var rendered = engine.Render(definition, output, token);
            if (sample == knownFitSample)
                Assert.True(rendered.Succeeded, "The known-fit sample for seed 70301 must render.");
            if (!rendered.Succeeded)
            {
                Assert.Contains(Assert.Single(rendered.Diagnostics).Id, new[] { "LAY002", "LAY005" });
                Assert.Equal(rendered.Diagnostics.ToArray(), inspected.Diagnostics.ToArray());
                Assert.Equal(rendered.Diagnostics.ToArray(), engine.Validate(definition, token).ToArray());
                Assert.Equal(0, output.Length);
                rejected++;
                continue;
            }
            Assert.Empty(inspected.Diagnostics);
            Assert.Equal(rendered.PageCount, inspected.Pages.Length);
            Assert.InRange(rendered.PageCount, 1, 4);
            Assert.NotEmpty(inspected.Items);
            Assert.True(output.Length > 0);
            Assert.All(inspected.Items, item =>
            {
                Assert.InRange(item.PageIndex, 0, inspected.Pages.Length - 1);
                Assert.True(item.Bounds.Width > 0);
                Assert.True(item.Bounds.Height > 0);
                Assert.InRange(item.Bounds.X, margin, width);
                Assert.InRange(item.Bounds.Y, margin, height);
                Assert.InRange(item.Bounds.X + item.Bounds.Width, margin, width - margin);
                Assert.InRange(item.Bounds.Y + item.Bounds.Height, margin, height - margin);
            });
            using var duplicate = new MemoryStream();
            Assert.True(engine.Render(definition, duplicate, token).Succeeded);
            Assert.Equal(output.ToArray(), duplicate.ToArray());
        }
        Assert.True(rejected > 0, "Seed 70301 must exercise at least one rejection.");
    }

    [Fact]
    public void PaginationDetectsAPageCountCycle()
    {
        var bytes = TrueTypeFixture.Create();
        foreach (var (digit, glyph) in new[] { ('0', 5), ('1', 5), ('9', 3) })
            SetFixtureGlyph(bytes, digit, (uint)glyph);
        var hmtx = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(TrueTypeFixture.TableOffset(bytes, "hmtx") + 8));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(hmtx + 12), 900);
        var body = ImmutableArray.Create<PdfBlock>(new PdfParagraph("body", string.Join('\n', Enumerable.Repeat("A", 50))));
        var flow = new PdfPageFlow(body, new PdfInsets(0), Header: "Pages {pages}");
        var definition = new PdfDocument("Page-count cycle", "en", "report-font", [new(Size(34, 90), [], Flow: flow)]);
        var engine = new PdfEngine(assets: new LayoutFont(bytes));
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(9, engine.InspectLayout(WithHeader("Pages 10"), token).Pages.Length);
        Assert.Equal(10, engine.InspectLayout(WithHeader("Pages 9"), token).Pages.Length);
        using var output = new MemoryStream();
        Assert.Equal("LAY007", Assert.Single(engine.Render(definition, output, token).Diagnostics).Id);
        Assert.Equal(0, output.Length);
        Assert.True(engine.Render(WithHeader("Pages 10"), output, token).Succeeded);

        PdfDocument WithHeader(string text) => definition with { Pages = [definition.Pages[0] with { Flow = flow with { Header = text } }] };
    }

    [Fact]
    public void LayoutObservesCancellationDuringPositionedTextMeasurement()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var font = TrueTypeFont.Parse(TrueTypeFixture.Create());
        var fonts = new Dictionary<string, IReadOnlyList<TrueTypeFont>>
        {
            ["report-font"] = new CancellingFontStack(font, cancellation)
        };
        var definition = new PdfDocument("Cancelled layout", "en", "report-font",
            [new(Size(150, 100), [], Flow: new PdfPageFlow([new PdfParagraph("body", "AB")], new PdfInsets(5)))]);
        var layout = new PdfFixedLayout(new PdfEngineOptions(), fonts, cancellation.Token, 1);
        Assert.False(cancellation.IsCancellationRequested);
        Assert.Throws<OperationCanceledException>(() => layout.Compose(definition));
        Assert.True(cancellation.IsCancellationRequested);
    }

    [Fact]
    public void LayoutInspectionAndRenderSharePageAndDrawingLimits()
    {
        var table = new PdfTable("table", ["A", "B"], []) { Style = new PdfStyle { BorderWidth = 1 } };
        var engine = new PdfEngine(new PdfEngineOptions(limits: new() { MaxOperations = 8 }), new CompositionTests.CountingFont());
        var page = new PdfPage(PdfPageSize.Letter, [new(table, new(20, 20, 200, 36))]);
        var source = new PdfDocument("Limits", "en", "report-font", [page]);
        using var output = new MemoryStream();
        var token = TestContext.Current.CancellationToken;
        Assert.Equal("LAY003", Assert.Single(engine.InspectLayout(source, token).Diagnostics).Id);
        Assert.Equal("LAY003", Assert.Single(engine.Render(source, output, token).Diagnostics).Id);
        Assert.Equal(0, output.Length);
        var invalidPage = source with { Pages = [page with { Size = Size(14400.000001, 400) }] };
        Assert.Equal("LAY004", Assert.Single(engine.InspectLayout(invalidPage, token).Diagnostics).Id);
        Assert.Equal("LAY004", Assert.Single(engine.Render(invalidPage, output, token).Diagnostics).Id);
        Assert.Equal(0, output.Length);
        var noBorder = source with { Pages = [page with { Content = [page.Content[0] with { Block = table with { Style = null } }] }] };
        Assert.Empty(engine.InspectLayout(noBorder, token).Diagnostics);
        Assert.True(engine.Render(noBorder, output, token).Succeeded);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(101)]
    [InlineData(102)]
    public void EqualWeightsFitWithoutAccumulatingAnOverflow(double width)
    {
        var row = new PdfRow("row", [.. Enumerable.Range(1, 5).Select(i =>
            new PdfRowCell(PdfColumn.Weight(), new PdfParagraph(FormattableString.Invariant($"c{i}"), "A")))]);
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        var definition = FlowSource(width, 180, row);
        var token = TestContext.Current.CancellationToken;
        var items = engine.InspectLayout(definition, token).Items.Skip(1).ToArray();
        Assert.Equal(5, items.Length);
        for (var i = 0; i < items.Length; i++)
        {
            Assert.Equal(i * width / 5, items[i].Bounds.X, precision: 9);
            Assert.Equal(width / 5, items[i].Bounds.Width, precision: 9);
        }
        using var output = new MemoryStream();
        Assert.True(engine.Render(definition, output, token).Succeeded);
    }

    [Fact]
    public void MixedContentReadingOrderIncludesFlowAndFixedSiblings()
    {
        var source = FlowSource(150, 150, new PdfParagraph("flow", "Flowing"));
        var page = source.Pages[0] with
        {
            Content = [new(new PdfParagraph("fixed", "Positioned"), new(10, 100, 130, 15))],
            ReadingOrder = ["flow", "fixed"]
        };
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        Assert.True(engine.Render(source with { Pages = [page] }, output, token).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        var order = new List<(int Page, int Mark)>();
        TagInspector.Validate(pdf, order);
        var marks = CompositionTests.MarkedText(pdf);
        Assert.Equal("PositionedFlowing", WholePageText(pdf, 0));
        Assert.Equal(["Flowing", "Positioned"], order.Select(mark => marks[mark]));
    }

    [Fact]
    public void InvalidSectionAndUnrepresentableBorderAreDiagnosedInLayout()
    {
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        var invalidSection = FlowSource(150, 150, new PdfSection("empty", [null!]));
        Assert.Equal("DEF001", Assert.Single(engine.InspectLayout(invalidSection, token).Diagnostics).Id);
        Assert.Equal("DEF001", Assert.Single(engine.Render(invalidSection, output, token).Diagnostics).Id);
        var border = new PdfTable("table", ["A"], []) { Style = new PdfStyle { BorderWidth = 0.0000001 } };
        var invalidBorder = FlowSource(150, 150, border);
        Assert.Equal("STY002", Assert.Single(engine.InspectLayout(invalidBorder, token).Diagnostics).Id);
        Assert.Equal("STY002", Assert.Single(engine.Render(invalidBorder, output, token).Diagnostics).Id);
        Assert.Equal(0, output.Length);
        Assert.True(engine.Render(FlowSource(150, 150, border with { Style = new PdfStyle { BorderWidth = 0.000001 } }),
            output, token).Succeeded);
    }

    [Fact]
    public void OnlyEffectiveStyleFontsRequireAssetLookups()
    {
        var source = FlowSource(150, 180, new PdfParagraph("p", "A")) with
        {
            Theme = new PdfTheme { Defaults = new PdfStyle { Font = "report-font", FontSize = 11 } }
        };
        var resolver = new CompositionTests.CountingFont();
        var options = new PdfEngineOptions(defaultStyle: new PdfStyle { Font = "shadowed", FontSize = 9 });
        var engine = new PdfEngine(options, resolver);
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(11, Assert.Single(engine.InspectLayout(source, token).Items).Style.FontSize);
        using var output = new MemoryStream();
        Assert.True(engine.Render(source, output, token).Succeeded);
        Assert.Equal(2, resolver.SyncCalls);
    }

    [Fact]
    public void HeadingChainMovesTogetherAndTheTablePeekDoesNotShapeItTwice()
    {
        var token = TestContext.Current.CancellationToken;
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        var chain = FlowSource(150, 90, new PdfParagraph("intro", "A\nB\nC"), new PdfHeading("h1", 1, "Heading"),
            new PdfHeading("h2", 2, "Section"), new PdfParagraph("p", "A"));
        var layout = engine.InspectLayout(chain, token);
        Assert.Empty(layout.Diagnostics);
        Assert.Equal([0, 1, 1, 1], layout.Items.Select(item => item.PageIndex));
        var table = FlowSource(150, 90, new PdfHeading("h1", 1, "A"), new PdfTable("t", ["AAA"], [["AAA"]]));
        var bounded = new PdfEngine(new PdfEngineOptions(limits: new() { MaxOperations = 8 }), new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        Assert.True(bounded.Render(table, output, token).Succeeded);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TightTableRowsIncludeVisibleDescendersInFlowAndNestedLayout(PdfVersion version)
    {
        var table = new PdfTable("t", ["A"], [["A\nA"], ["A"]])
        {
            Style = new PdfStyle { Padding = new PdfInsets(0), FontSize = 10, LineSpacing = 1 }
        };
        var engine = new PdfEngine(new PdfEngineOptions(version), new LayoutFont(TrueTypeFixture.Create(overhang: true)));
        var token = TestContext.Current.CancellationToken;
        var flow = FlowSource(160, 100, new PdfHeading("head", 1, "A"), table);
        var measured = engine.InspectLayout(flow, token);
        Assert.Empty(measured.Diagnostics);
        var rows = measured.Items.Where(item => item.ElementId == "t").ToArray();
        Assert.Equal(3, rows.Length);
        Assert.Equal(21.9, rows[1].Bounds.Height, 6);
        Assert.Equal(rows[1].Bounds.Y + 21.9, rows[2].Bounds.Y, 6);
        using var output = new MemoryStream();
        Assert.True(engine.Render(FlowSource(160, 100, new PdfStack("stack", [table])), output, token).Succeeded);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void HeadingLookaheadReportsTheBlockThatFailsMeasurement(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        var heading = new PdfHeading("heading", 1, "Quote");
        var paragraph = FlowSource(150, 150, heading, new PdfParagraph("sku", "SKU 水"));
        var table = FlowSource(150, 150, heading, new PdfTable("items", [], []));
        using var output = new MemoryStream();
        var unsupported = Assert.Single(engine.Render(paragraph, output, token).Diagnostics);
        Assert.Equal("TXT002", unsupported.Id);
        Assert.Equal("pages[0].flow[1]", unsupported.Path);
        var malformed = Assert.Single(engine.Render(table, output, token).Diagnostics);
        Assert.Equal("DEF001", malformed.Id);
        Assert.Equal("pages[0].flow[1]", malformed.Path);
        Assert.Equal(0, output.Length);
    }

    [Theory]
    [InlineData(-0.000001, 2)]
    [InlineData(0, 1)]
    [InlineData(0.000001, 1)]
    public void FractionalLineHeightsFitAnExactLetterPage(double extraHeight, int expected)
    {
        var text = new PdfParagraph("p", string.Join('\n', Enumerable.Repeat("A", 60)))
        {
            Style = new PdfStyle { FontSize = 9.88 }
        };
        var page = new PdfPage(new PdfPageSize(PdfLength.FromInches(8.5), PdfLength.FromPoints(792 + extraHeight)), [],
            Flow: new PdfPageFlow([text], new PdfInsets(25.5)));
        var source = new PdfDocument("Lines", "en", "report-font", [page]);
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        var layout = engine.InspectLayout(source, token);
        Assert.Equal(expected, layout.Pages.Length);
        Assert.Equal(25.5, layout.Items[0].Bounds.X);
        Assert.Equal(25.5, layout.Items[0].Bounds.Y);
        Assert.Equal(561, layout.Items[0].Bounds.Width);
        using var output = new MemoryStream();
        Assert.Equal(expected, engine.Render(source, output, token).PageCount);
    }

    [Fact]
    public void BlankTableCellsHitWorkBudgetBeforeAllocatingAllLines()
    {
        var blank = new string('\n', 20_000);
        var headers = Enumerable.Repeat(blank, 20).ToImmutableArray();
        var page = new PdfPage(PdfPageSize.Letter, [new(new PdfTable("t", headers, []), new(0, 0, 500, 700))]);
        var document = new PdfDocument("Limits", "en", "report-font", [page]);
        var engine = new PdfEngine(new PdfEngineOptions(limits: new() { MaxOperations = 20 }), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        _ = engine.Validate(document, token);
        using var output = new MemoryStream();
        var start = GC.GetAllocatedBytesForCurrentThread();
        var rejected = engine.Render(document, output, token);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - start, 0, 512 * 1024);
        Assert.Equal("LAY003", Assert.Single(rejected.Diagnostics).Id);
        Assert.Equal(0, output.Length);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void LanguageSpanAndNumberedArtifactsSurvivePageBreaks(PdfVersion version)
    {
        var page = new PdfPage(Size(100, 66), [], Flow: new PdfPageFlow(
            [new PdfParagraph("p", [new("A\n"), new("B\nC\nD", "da-DK"), new("\nE")])],
            new PdfInsets(5), "Header {page}", "Page {page} of {pages}"));
        var doc = new PdfDocument("Language span", "en", "report-font", [page]);
        using var output = new MemoryStream();
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(3, engine.Render(doc, output, token).PageCount);
        var pdf = new PdfInspector(output.ToArray());
        var order = new List<(int Page, int Mark)>();
        Assert.Equal(["/Document", "/P", "/Span"], TagInspector.Validate(pdf, order));
        var marks = CompositionTests.MarkedText(pdf);
        Assert.Equal(["A", "B", "C", "D", "E"], order.Select(mark => marks[mark]));
        Assert.Equal([0, 0, 1, 1, 2], order.Select(mark => mark.Page));
        Assert.Equal("Header 1ABPage 1 of 3", WholePageText(pdf, 0));
        Assert.Equal("Header 2CDPage 2 of 3", WholePageText(pdf, 1));
        Assert.Equal("Header 3EPage 3 of 3", WholePageText(pdf, 2));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void MovesShortParagraphsTogetherAndKeepsTwoLinesInLongContinuations(PdfVersion version)
    {
        var size = Size(110, 66);
        var source = new PdfDocument("Paragraph fragments", "en", "report-font", [
            new PdfPage(size, [], Flow: new PdfPageFlow([new PdfParagraph("seed", "Seed"),
                new PdfParagraph("short", "A\nB\nC")], new PdfInsets(5), "Header", "Page {page}")),
            new PdfPage(Size(110, 70), [], Flow: new PdfPageFlow([new PdfParagraph("long", "A\nB\nC\nD\nE")],
                new PdfInsets(5), "Header", "Page {page}"))
        ], new PdfTheme { Defaults = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0 } });
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        Assert.Equal(4, engine.Render(source, output, token).PageCount);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal("HeaderSeedPage 1", WholePageText(pdf, 0));
        Assert.Equal("HeaderABCPage 2", WholePageText(pdf, 1));
        Assert.Equal("HeaderABCPage 3", WholePageText(pdf, 2));
        Assert.Equal("HeaderDEPage 4", WholePageText(pdf, 3));
        Assert.Equal(["/Document", "/P", "/P", "/P"], TagInspector.Validate(pdf));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, "heading and wrapping folios")]
    [InlineData(PdfVersion.Pdf20, "heading and wrapping folios")]
    [InlineData(PdfVersion.Pdf17, "shorter continuation")]
    [InlineData(PdfVersion.Pdf20, "shorter continuation")]
    [InlineData(PdfVersion.Pdf17, "taller continuation")]
    [InlineData(PdfVersion.Pdf20, "taller continuation")]
    [InlineData(PdfVersion.Pdf17, "two-page budget")]
    [InlineData(PdfVersion.Pdf20, "two-page budget")]
    [InlineData(PdfVersion.Pdf17, "page count changes the header")]
    [InlineData(PdfVersion.Pdf20, "page count changes the header")]
    public void ParagraphPreferencesUseActualPageCapacityAndKeepTightDocumentsRenderable(PdfVersion version, string scenario)
    {
        var bytes = TrueTypeFixture.Create();
        SetFixtureGlyph(bytes, scenario == "taller continuation" ? '1' : '2', 3);
        var blocks = scenario switch
        {
            "heading and wrapping folios" => ImmutableArray.Create<PdfBlock>(new PdfParagraph("seed", "A"),
                new PdfHeading("middle", 1, "A") { Style = new PdfStyle { FontSize = 6 } },
                new PdfParagraph("body", "A\nA")),
            "taller continuation" => [new PdfParagraph("seed", "A") { Style = new PdfStyle { FontSize = 2 } },
                new PdfHeading("middle", 1, "A") { Style = new PdfStyle { FontSize = 6 } }, new PdfParagraph("body", "A\nA")],
            "shorter continuation" => [new PdfParagraph("body", "A\nA\nA\nA")],
            _ => [new PdfParagraph("seed", "A\nA"), new PdfParagraph("body", "A\nA\nA\nA")]
        };
        var height = scenario switch
        {
            "heading and wrapping folios" => 68, "taller continuation" => 80, "two-page budget" => 38, _ => 63
        };
        var running = scenario is "heading and wrapping folios" or "shorter continuation" or "taller continuation" ? "A {page}" : null;
        var header = scenario == "page count changes the header" ? "A {pages}" : running;
        var maxPages = scenario == "two-page budget" ? 2 : 3;
        var document = new PdfDocument("Tiny pages", "en", "fixture", [
            new PdfPage(Size(14, height), [], Flow: new PdfPageFlow(blocks, new PdfInsets(0), header, running))]);
        var engine = new PdfEngine(new PdfEngineOptions(version, limits: new PdfLimits { MaxPages = maxPages },
            defaultStyle: new PdfStyle { ParagraphSpacing = 0 }), new LayoutFont(bytes));
        var token = TestContext.Current.CancellationToken;
        var layout = engine.InspectLayout(document, token);
        Assert.Empty(layout.Diagnostics);
        Assert.Equal(2, layout.Pages.Length);
        var body = layout.Items.Where(item => item.ElementId == "body").ToArray();
        Assert.Equal(scenario == "taller continuation" ? [1] : [0, 1], body.Select(item => item.PageIndex));
        var expected = scenario switch
        {
            "heading and wrapping folios" => new[] { 12.5, 12.5 },
            "shorter continuation" => [37.5, 12.5],
            "taller continuation" => [25.0],
            _ => [12.5, 37.5]
        };
        Assert.Equal(expected, body.Select(item => item.Bounds.Height));
        using var output = new MemoryStream();
        var rendered = engine.Render(document, output, token);
        Assert.True(rendered.Succeeded, rendered.Diagnostics.FirstOrDefault()?.Message);
        Assert.Equal(2, rendered.PageCount);
    }

    [Fact]
    public void PaginationRetriesWhenTheInitialCountDoesNotFitTheHeader()
    {
        var bytes = TrueTypeFixture.Create();
        SetFixtureGlyph(bytes, '1', 1);
        var page = new PdfPage(Size(5.5, 28), [], Flow: new PdfPageFlow([new PdfParagraph("body", "B\nB")],
            new PdfInsets(0), "{pages}"));
        var source = new PdfDocument("Count fallback", "en", "report-font", [page]);
        var engine = new PdfEngine(assets: new LayoutFont(bytes));
        var token = TestContext.Current.CancellationToken;
        var invalid = source with { Pages = [page with { Flow = page.Flow! with { Header = "1" } }] };
        Assert.Equal("LAY005", Assert.Single(engine.InspectLayout(invalid, token).Diagnostics).Id);
        using var output = new MemoryStream();
        Assert.Equal(2, engine.Render(source, output, token).PageCount);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal("2B", WholePageText(pdf, 0));
        Assert.Equal("2B", WholePageText(pdf, 1));
        var partial = (byte[])bytes.Clone();
        SetFixtureGlyph(partial, '1', 0);
        var partialEngine = new PdfEngine(assets: new LayoutFont(partial));
        using var partialOutput = new MemoryStream();
        Assert.Equal(2, partialEngine.Render(source, partialOutput, token).PageCount);
        Assert.Equal("2B", WholePageText(new PdfInspector(partialOutput.ToArray()), 1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PaginationRetriesWhenTheInitialCountExhaustsAProvisionalLimit(bool pageLimit)
    {
        var bytes = TrueTypeFixture.Create();
        SetFixtureGlyph(bytes, '1', 3);
        var page = new PdfPage(Size(14, 50), [], Flow: new PdfPageFlow(
            [new PdfParagraph("body", "A\nA\nA\nA\nA\nA")], new PdfInsets(0), "A {pages}"));
        var source = new PdfDocument("Count fallback", "en", "report-font", [page]);
        var limits = pageLimit ? new PdfLimits { MaxPages = 2 } : new PdfLimits { MaxOperations = 12 };
        var engine = new PdfEngine(new PdfEngineOptions(limits: limits), new LayoutFont(bytes));
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        Assert.Equal(2, engine.Render(source, output, token).PageCount);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal("A 2AAA", WholePageText(pdf, 0));
        Assert.Equal("A 2AAA", WholePageText(pdf, 1));
    }

    [Fact]
    public void AHeadingAndTableCanMoveToAPageWithAShorterHeader()
    {
        var bytes = TrueTypeFixture.Create();
        SetFixtureGlyph(bytes, '1', 3);
        var blocks = ImmutableArray.Create<PdfBlock>(new PdfParagraph("intro", "A"),
            new PdfHeading("heading", 1, "A") { Style = new PdfStyle { FontSize = 3.2 } },
            new PdfTable("t", ["A"], [["A\nA"]]));
        var page = new PdfPage(Size(14, 64), [], Flow: new PdfPageFlow(blocks, new PdfInsets(0), "A {page}"));
        var source = new PdfDocument("Header lengths", "en", "report-font", [page]);
        var engine = new PdfEngine(assets: new LayoutFont(bytes));
        var token = TestContext.Current.CancellationToken;
        var layout = engine.InspectLayout(source, token);
        Assert.Empty(layout.Diagnostics);
        Assert.Equal([0, 1, 1, 1], layout.Items.Select(item => item.PageIndex));
        using var output = new MemoryStream();
        Assert.Equal(2, engine.Render(source, output, token).PageCount);
        Assert.Equal("A 2AAAA", WholePageText(new PdfInspector(output.ToArray()), 1));
    }

    [Fact]
    public void DecimalExtentsAndAdvancesUseTheSameFitPolicy()
    {
        var left = new PdfParagraph("left", "A");
        var right = new PdfParagraph("right", "B");
        var row = new PdfRow("row", [new(PdfColumn.Fixed(50.1), left), new(PdfColumn.Fixed(50.2), right)]);
        var options = new PdfEngineOptions();
        var token = TestContext.Current.CancellationToken;
        var engine = new PdfEngine(options, new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        Assert.Equal("LAY005", Assert.Single(engine.Render(FlowSource(100.299999, 180, row), output, token).Diagnostics).Id);
        Assert.Equal(0, output.Length);
        Assert.True(engine.Render(FlowSource(100.3, 180, row), output, token).Succeeded);
        using var fixedOutput = new MemoryStream();
        var styled = new PdfStyle { FontSize = 9.88 };
        var page = new PdfPage(Size(100.3, 180),
            [new(new PdfHeading("heading", 1, "A") { Style = styled }, new(50.1, 0, 50.2, 12.35)),
             new(left with { Style = styled }, new(50.1, 15, 5.928, 12.35))]);
        Assert.True(engine.Render(new PdfDocument("Exact", "en", "report-font", [page]), fixedOutput, token).Succeeded);
    }

    [Fact]
    public void NestedTableProjectionsRejectHugeCellsWithinTheLayoutBudget()
    {
        var longCell = new string('A', 1024 * 1024);
        PdfBlock block = new PdfTable("t", [longCell], []);
        for (var i = 0; i < 48; i++)
            block = new PdfStack(FormattableString.Invariant($"stack{i}"), [block]);
        var source = FlowSource(150, 180, block);
        var engine = new PdfEngine(new PdfEngineOptions(limits: new() { MaxOperations = 64 }), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        var rejected = engine.Render(source, output, token);
        Assert.Equal("LAY003", Assert.Single(rejected.Diagnostics).Id);
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void FractionalInsetsReuseTheSameMeasuredParagraph()
    {
        var stack = new PdfStack("s", [new PdfParagraph("p", "AAAAAAAA")])
        {
            Style = new PdfStyle { Padding = new PdfInsets(0, 0.1, 0, 0.1) }
        };
        var engine = new PdfEngine(new PdfEngineOptions(limits: new() { MaxOperations = 8 }),
            new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        Assert.True(engine.Render(FlowSource(100, 180, stack), output, TestContext.Current.CancellationToken).Succeeded);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf20, false)]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, true)]
    public void EquivalentMultilingualLineBreaksShareTheLayoutBudget(PdfVersion version, bool flowing)
    {
        var intact = Document([new("\r\n", "fr-FR"), new("\r\n", "da-DK"), new("A", "en-GB")]);
        var split = Document([new("\r", "fr-FR"), new("\n\r", "da-DK"), new("\nA", "en-GB")]);
        var token = TestContext.Current.CancellationToken;
        var exact = new PdfEngine(new PdfEngineOptions(version, limits: new() { MaxOperations = 3 }),
            new CompositionTests.CountingFont());
        var normalized = Render(intact, 5);
        Assert.Equal(normalized, Render(split, 4));
        Assert.Equal(normalized, Render(intact, 4));
        Assert.Equal(normalized, Render(split, 3));
        Assert.Equal(normalized, Render(intact, 3));

        using var rejected = new MemoryStream();
        var fourLines = Document([new("\r\n", "fr-FR"), new("\r\n", "da-DK"), new("\nA", "en-GB")]);
        Assert.Equal("LAY003", Assert.Single(exact.Render(fourLines, rejected, token).Diagnostics).Id);
        Assert.Equal(0, rejected.Length);

        byte[] Render(PdfDocument document, int limit)
        {
            var engine = new PdfEngine(new PdfEngineOptions(version, limits: new() { MaxOperations = limit }),
                new CompositionTests.CountingFont());
            using var output = new MemoryStream();
            var result = engine.Render(document, output, token);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics.Select(diagnostic => diagnostic.Id)));
            Assert.Equal(flowing ? 2 : 1, result.PageCount);
            return output.ToArray();
        }

        PdfDocument Document(ImmutableArray<PdfRun> runs)
        {
            var paragraph = new PdfParagraph("p", runs);
            var page = flowing
                ? new PdfPage(Size(250, 55), [], ReadingOrder: ["p"], Flow: new PdfPageFlow([paragraph], new PdfInsets(12)))
                : new PdfPage(Size(250, 120), [new(paragraph, new(12, 12, 226, 96))]);
            var theme = new PdfTheme { Defaults = new PdfStyle { FontSize = 12, LineSpacing = 1.25, ParagraphSpacing = 0 } };
            return new PdfDocument("Localized line limit", "en-GB", "report-font", [page], theme);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf20, false)]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, true)]
    public void LongLineSequencesDoNotDependOnTheLanguageOfTheBreak(PdfVersion version, bool longPrefix)
    {
        var emptyLines = new string('\n', 131_071);
        var first = longPrefix ? "B" + emptyLines : "B";
        var last = longPrefix ? "A" : emptyLines + "A";
        var theme = new PdfTheme { Defaults = new PdfStyle { FontSize = 12, LineSpacing = 1.25, ParagraphSpacing = 0 } };
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        using var intact = new MemoryStream();
        using var split = new MemoryStream();
        Render(first + "\r\n", last, intact);
        Render(first + "\r", "\n" + last, split);
        Assert.Equal(intact.ToArray(), split.ToArray());

        void Render(string french, string danish, Stream destination)
        {
            var paragraph = new PdfParagraph("p", [new(french, "fr-FR"), new(danish, "da-DK")]);
            var flow = new PdfPageFlow([paragraph], new PdfInsets(12));
            var source = new PdfDocument("Localized line limit", "en-GB", "report-font",
                [new(Size(250, 10_000), [], Flow: flow)], theme);
            var result = engine.Render(source, destination, token);
            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics.Select(diagnostic => diagnostic.Id)));
            Assert.Equal(198, result.PageCount);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TextLengthLimitUsesTheSegmentAfterCrLfNormalization(PdfVersion version)
    {
        // The unsupported first scalar proves shaping reached the exact-size segment without expanding millions of lines.
        var exact = "\u0081" + new string('\n', TextShaper.MaxTextCodeUnits - 1);
        var engine = new PdfEngine(new PdfEngineOptions(version, limits: new() { MaxOperations = 9_000_000 }),
            new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;

        Check("TXT002", [new(exact, "fr-FR"), new("\r\nA", "da-DK")]);
        Check("TXT002", [new(exact, "fr-FR"), new("\r", "fr-FR"), new("\nA", "da-DK")]);
        Check("TXT005", [new(exact, "fr-FR"), new("\r", "fr-FR"), new("A", "da-DK")]);
        Check("TXT005", [new(exact, "fr-FR"), new("\r", "fr-FR")]);

        void Check(string diagnostic, ImmutableArray<PdfRun> runs)
        {
            var paragraph = new PdfParagraph("p", runs);
            var page = new PdfPage(Size(100, 100), [new(paragraph, new(1, 1, 98, 98))]);
            var source = new PdfDocument("Localized segment limit", "en-GB", "report-font", [page]);
            using var output = new MemoryStream();
            var result = engine.Render(source, output, token);
            Assert.Equal(diagnostic, Assert.Single(result.Diagnostics).Id);
            Assert.Equal(0, output.Length);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, false)]
    public void FlowDecorationsRetainTheStandaloneTextLineLimit(PdfVersion version, bool header)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var theme = new PdfTheme { Defaults = new PdfStyle { FontSize = 0.00001, LineSpacing = 1 } };
        var token = TestContext.Current.CancellationToken;
        using var valid = new MemoryStream();
        using var rejected = new MemoryStream();
        Assert.True(engine.Render(Document(TextShaper.DefaultMaxLines - 1), valid, token).Succeeded);
        Assert.Equal("TXT005", Assert.Single(engine.Render(Document(TextShaper.DefaultMaxLines), rejected, token).Diagnostics).Id);
        Assert.Equal(0, rejected.Length);

        PdfDocument Document(int breaks)
        {
            var decoration = "A" + new string('\n', breaks);
            var flow = new PdfPageFlow([new PdfParagraph("p", "A")], new PdfInsets(1),
                Header: header ? decoration : null, Footer: header ? null : decoration);
            return new PdfDocument("Decoration limit", "en-GB", "report-font",
                [new(Size(100, 100), [], Flow: flow)], theme);
        }
    }

    [Fact]
    public void AccumulatedFractionalWidthsAndHeightsFitExactly()
    {
        var row = new PdfRow("r", [.. Enumerable.Range(0, 795).Select(index =>
            new PdfRowCell(PdfColumn.Fixed(18.1), new PdfParagraph(FormattableString.Invariant($"c{index}"), "A")))]);
        var table = new PdfTable("t", ["A"], [.. Enumerable.Repeat(ImmutableArray.Create("A"), 794)])
        {
            Style = new PdfStyle { Padding = new PdfInsets(0), FontSize = 14.48 }
        };
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(796, engine.InspectLayout(FlowSource(14389.5, 180, row), token).Items.Length);
        Assert.Single(engine.InspectLayout(FlowSource(100, 14389.5, table), token).Pages);
        Assert.Equal(2, engine.InspectLayout(FlowSource(100, 14389.499999, table), token).Pages.Length);
    }

    [Fact]
    public void DistinctProjectedCellsShareAnAggregateScanBudget()
    {
        var headers = Enumerable.Range(0, 130).Select(_ => new string('A', 2500)).ToImmutableArray();
        var source = FlowSource(14400, 150, new PdfStack("s", [new PdfTable("t", headers, [])]));
        using var output = new MemoryStream();
        var engine = new PdfEngine(new PdfEngineOptions(limits: new() { MaxOperations = 200 }),
            new CompositionTests.CountingFont());
        var rejected = engine.Render(source, output, TestContext.Current.CancellationToken);
        Assert.Equal("LAY003", Assert.Single(rejected.Diagnostics).Id);
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void AFailedCountDoesNotPreventTryingAnotherCountWithinBudget()
    {
        var bytes = TrueTypeFixture.Create();
        SetFixtureGlyph(bytes, '1', 0);
        SetFixtureGlyph(bytes, '3', 3);
        var flow = new PdfPageFlow([new PdfParagraph("p", "A\nA\nA")], new PdfInsets(0), "A {pages}", "A {pages}");
        var source = new PdfDocument("Count alternatives", "en", "report-font", [new(Size(14, 62.5), [], Flow: flow)]);
        var engine = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPages = 3 }), new LayoutFont(bytes));
        using var output = new MemoryStream();
        Assert.Equal(3, engine.Render(source, output, TestContext.Current.CancellationToken).PageCount);
    }

    [Fact]
    public void ProvisionalDecorationRunsCanExceedTheFinalBudget()
    {
        var bytes = TrueTypeFixture.Create();
        SetFixtureGlyph(bytes, '1', 3);
        var runs = Enumerable.Range(0, 11).Select(index => new PdfRun(index % 2 == 0 ? "A" : "\n")).ToImmutableArray();
        var flow = new PdfPageFlow([new PdfParagraph("p", runs)], new PdfInsets(0), "A {pages}");
        var source = new PdfDocument("Count alternatives", "en", "report-font", [new(Size(14, 50), [], Flow: flow)]);
        var engine = new PdfEngine(new PdfEngineOptions(limits: new() { MaxOperations = 13 }), new LayoutFont(bytes));
        using var output = new MemoryStream();
        Assert.Equal(2, engine.Render(source, output, TestContext.Current.CancellationToken).PageCount);
    }

    [Fact]
    public void ProvisionalDecorationWorkCanExhaustALaterPageBudget()
    {
        var bytes = TrueTypeFixture.Create();
        SetFixtureGlyph(bytes, '2', 3);
        var body = new PdfPageFlow([new PdfParagraph("body", "A\nA\nA\nA\nA")], new PdfInsets(0), "A {pages}");
        var extraRuns = ImmutableArray.Create(new PdfRun("A")).AddRange(Enumerable.Repeat(new PdfRun(""), 16));
        var fixedPage = new PdfPage(PdfPageSize.Letter, [new(new PdfParagraph("fixed", extraRuns), new(20, 20, 100, 20))]);
        var page = new PdfPage(Size(14, 50), [], Flow: body);
        var source = new PdfDocument("Later layout budget", "en", "report-font", [page, fixedPage]);
        var engine = new PdfEngine(new PdfEngineOptions(limits: new() { MaxOperations = 20 }), new LayoutFont(bytes));
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        using var control = new MemoryStream();
        var fixedCount = source with { Pages = [page with { Flow = body with { Header = "A 3" } }, fixedPage] };
        Assert.Equal(3, engine.Render(source, output, token).PageCount);
        Assert.Equal(3, engine.Render(fixedCount, control, token).PageCount);
        Assert.Equal(output.ToArray(), control.ToArray());
    }

    [Fact]
    public void FlowCanContinueAfterPositionedContentFillsTheFirstBody()
    {
        var bytes = TrueTypeFixture.Create();
        SetFixtureGlyph(bytes, '1', 3);
        var fixedText = new PdfHeading("fixed", 1, "A") { Style = new PdfStyle { FontSize = 3 } };
        var flow = new PdfPageFlow([new PdfParagraph("p", "A")], new PdfInsets(0), "A {page}");
        var source = new PdfDocument("Positioned first page", "en", "report-font",
            [new(Size(14, 31.25), [new(fixedText, new(0, 25, 14, 6.25))], Flow: flow)]);
        var engine = new PdfEngine(assets: new LayoutFont(bytes));
        var token = TestContext.Current.CancellationToken;
        Assert.Equal([0, 1], engine.InspectLayout(source, token).Items.Select(item => item.PageIndex));
        using var output = new MemoryStream();
        Assert.Equal(2, engine.Render(source, output, token).PageCount);
    }

    private static void SetFixtureGlyph(byte[] bytes, char ascii, uint glyph)
    {
        var cmapEntry = TrueTypeFixture.TableOffset(bytes, "cmap");
        var cmap = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(cmapEntry + 8));
        var groups = cmap + (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(cmap + 16)) + 16;
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(groups + (ascii - ' ') * 12 + 8), glyph);
    }

    private static PdfDocument FlowSource(double width, double height, params PdfBlock[] blocks)
        => new("Flow verification", "en", "report-font",
            [new(Size(width, height), [], Flow: new PdfPageFlow([.. blocks], new PdfInsets(0)))]);

    internal static string WholePageText(PdfInspector pdf, int index)
    {
        var fonts = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Pages[index]["Resources"])["Font"]);
        var decoding = fonts.ToDictionary(entry => "/" + entry.Key, entry => TypographyTests.UnicodeMapping(pdf, entry.Value));
        Dictionary<ushort, string>? selected = null;
        var result = new StringBuilder();
        foreach (var operation in pdf.Operations(index))
        {
            if (operation.Name == "Tf")
                selected = decoding[Assert.IsType<string>(operation.Operands[0])];
            if (operation.Name == "Tj")
                result.Append(selected![BinaryPrimitives.ReadUInt16BigEndian(Assert.IsType<byte[]>(Assert.Single(operation.Operands)))]);
        }
        return result.ToString();
    }

    private sealed class LayoutFont(byte[] font) : IPdfAssetResolver
    {
        public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken cancellationToken) => font;
        public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken cancellationToken)
            => ValueTask.FromResult<ReadOnlyMemory<byte>?>(font);
    }

    private sealed class CancellingFontStack(TrueTypeFont font, CancellationTokenSource source) : IReadOnlyList<TrueTypeFont>
    {
        public int Count => 1;
        public TrueTypeFont this[int index] => index == 0 ? font : throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<TrueTypeFont> GetEnumerator()
        {
            source.Cancel();
            yield return font;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static PdfPageSize Size(double width, double height)
        => new(PdfLength.FromPoints(width), PdfLength.FromPoints(height));
}
