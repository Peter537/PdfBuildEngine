using System.Collections.Immutable;
using System.Text;

namespace PdfBuildEngine.Tests;

public sealed class StressRegressionTests
{
    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FillOnlyFlowUsesNonDegenerateSegments(PdfVersion version)
    {
        var fill = new PdfColor(0, 0, 255);
        var triangle = new PdfVectorPath([PdfVectorStep.Move(10, 20), PdfVectorStep.Line(40, 10),
            PdfVectorStep.Line(10, 10)], Fill: fill);
        var follow = new PdfVectorPath([PdfVectorStep.Move(10, 0), PdfVectorStep.Line(40, 0),
            PdfVectorStep.Line(40, 10), PdfVectorStep.Line(10, 10), PdfVectorStep.Close()], Fill: new(255, 0, 0));
        PdfVectorPath[] paths = [triangle,
            triangle with { Steps = [PdfVectorStep.Move(70, 90), .. triangle.Steps, PdfVectorStep.Move(80, 95)] },
            triangle with { Steps = [.. triangle.Steps, PdfVectorStep.Move(70, 90), PdfVectorStep.Close()] },
            triangle with { Steps = [.. triangle.Steps, PdfVectorStep.Move(78, 93), PdfVectorStep.Line(78, 93)] },
            triangle with { Steps = [.. triangle.Steps, PdfVectorStep.Move(78, 93),
                PdfVectorStep.Cubic(78.0000002, 93.0000001, 78.0000002, 93, 78, 93)] }];
        var size = new PdfPageSize(PdfLength.FromPoints(180), PdfLength.FromPoints(50));
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        PdfDocument Document(PdfVectorPath path)
        {
            var page = new PdfPage(size, [], Flow: new PdfPageFlow([
                new PdfArtifact("filled-triangle", path), new PdfArtifact("next-fill", follow)], new PdfInsets(10)));
            return new PdfDocument("Fill-only path extent", "en-GB", "report-font", [page]);
        }

        foreach (var path in paths)
        {
            var document = Document(path);
            var layout = engine.InspectLayout(document, token);
            Assert.Empty(layout.Diagnostics);
            Assert.Single(layout.Pages);
            Assert.Collection(layout.Items, first => Assert.Equal(20, first.Bounds.Height),
                next => Assert.Equal(30, next.Bounds.Y));
            using var output = new MemoryStream();
            Assert.True(engine.Render(document, output, token).Succeeded);
            var operands = new PdfInspector(output.ToArray()).Operations(0)
                .Where(op => op.Name == "re").Select(op => PdfInspector.Number(op.Operands[3]));
            Assert.Equal(new[] { 20d, 10d }, operands);
        }

        var loop = triangle with { Steps = [.. triangle.Steps, PdfVectorStep.Move(78, 35),
            PdfVectorStep.Cubic(110, 93, 110, 60, 78, 35)] };
        using var rejected = new MemoryStream();
        Assert.Equal("LAY005", Assert.Single(engine.Render(Document(loop), rejected, token).Diagnostics).Id);
        Assert.Equal(0, rejected.Length);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FlowVectorUsesTheEmittedAngleAtTheDefaultMiterLimit(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        var follow = new PdfVectorPath([PdfVectorStep.Move(10, 0), PdfVectorStep.Line(40, 0),
            PdfVectorStep.Line(40, 10), PdfVectorStep.Line(10, 10), PdfVectorStep.Close()], Fill: new(255, 0, 0));
        foreach (var curves in new[] { false, true })
        {
            foreach (var outside in new[] { 28.398999, 28.399 })
            {
                var source = Document(outside, curves, 100);
                var layout = engine.InspectLayout(source, token);
                Assert.Empty(layout.Diagnostics);
                Assert.Collection(layout.Items, stroke => Assert.Equal(60.6, stroke.Bounds.Height, precision: 6),
                    next => Assert.Equal(70.6, next.Bounds.Y, precision: 6));
                using var output = new MemoryStream();
                Assert.True(engine.Render(source, output, token).Succeeded);
                Assert.Equal(new[] { 60.6, 10d }, new PdfInspector(output.ToArray()).Operations(0)
                    .Where(op => op.Name == "re").Select(op => PdfInspector.Number(op.Operands[3])));
            }

            var inside = Document(28.399001, curves, 100);
            using var rejected = new MemoryStream();
            Assert.Equal("LAY005", Assert.Single(engine.Render(inside, rejected, token).Diagnostics).Id);
            Assert.Equal(0, rejected.Length);
            using var tall = new MemoryStream();
            Assert.True(engine.Render(Document(28.399001, curves, 170), tall, token).Succeeded);
        }

        PdfDocument Document(double y, bool curves, double height)
        {
            var steps = curves
                ? new[] { PdfVectorStep.Move(76.82398, y), PdfVectorStep.Cubic(76.82398, y, 76.82398, y, 80, 60),
                    PdfVectorStep.Cubic(83.17602, y, 83.17602, y, 83.17602, y) }
                : new[] { PdfVectorStep.Move(76.82398, y), PdfVectorStep.Line(80, 60), PdfVectorStep.Line(83.17602, y) };
            var drawing = new PdfVectorPath([.. steps], Stroke: new(0, 0, 255), StrokeWidth: 12);
            var page = new PdfPage(new(PdfLength.FromPoints(180), PdfLength.FromPoints(height)), [], Flow:
                new PdfPageFlow([new PdfArtifact("angled-stroke", drawing), new PdfArtifact("next-fill", follow)], new PdfInsets(10)));
            return new PdfDocument("Miter limit", "en-GB", "report-font", [page]);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FlowVectorHeightIncludesPaintedStrokeAndPreservesButtCapExactFit(PdfVersion version)
    {
        var horizontal = new PdfVectorPath([PdfVectorStep.Move(10, 30), PdfVectorStep.Line(100, 30)],
            Stroke: new PdfColor(140, 60, 10), StrokeWidth: 12);
        var cases = new (PdfVectorPath Path, double Height)[]
        {
            (horizontal, 36),
            (horizontal with { Transform = new PdfTransform(1, 0, 0, 2) }, 72),
            (horizontal with { Steps = [PdfVectorStep.Move(20, 0), PdfVectorStep.Line(20, 100)] }, 100),
            (horizontal with { Steps = [PdfVectorStep.Move(20, 0), PdfVectorStep.Cubic(20, 20, 20, 90, 20, 100)] }, 100),
            (horizontal with { Steps = [PdfVectorStep.Move(10, 0), PdfVectorStep.Cubic(10, 50, 20, 60, 20, 100)] }, 100),
            (horizontal with { Steps = [PdfVectorStep.Move(20, 20), PdfVectorStep.Line(40, 40), PdfVectorStep.Line(60, 20)] },
                40 + 6 * Math.Sqrt(2)),
            (horizontal with { Steps = [PdfVectorStep.Move(39, 34), PdfVectorStep.Line(40, 30), PdfVectorStep.Line(41, 34)] },
                34 + 6 / Math.Sqrt(17)),
            (horizontal with { Steps = [PdfVectorStep.Move(29.90000049, 49.005015), PdfVectorStep.Line(30, 50),
                PdfVectorStep.Line(30.09999951, 49.005015)] }, 50 + 6 * double.Hypot(0.1, 0.994985) / 0.1)
        };
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        foreach (var (path, height) in cases)
        {
            var page = new PdfPage(new PdfPageSize(PdfLength.FromPoints(160), PdfLength.FromPoints(height + 20)), [],
                Flow: new PdfPageFlow([new PdfArtifact("stroke", path)], new PdfInsets(10)));
            var document = new PdfDocument("Flowed strokes", "en-GB", "report-font", [page]);
            var layout = engine.InspectLayout(document, token);
            Assert.Empty(layout.Diagnostics);
            Assert.Equal(height, Assert.Single(layout.Items).Bounds.Height, precision: 6);
            using var output = new MemoryStream();
            Assert.True(engine.Render(document, output, token).Succeeded);
            var pdf = new PdfInspector(output.ToArray());
            Assert.Single(pdf.Pages);
            Assert.Equal(["/Document"], TagInspector.Validate(pdf));
            var clip = Assert.Single(pdf.Operations(0), operation => operation.Name == "re");
            Assert.Equal(height, PdfInspector.Number(clip.Operands[3]), precision: 6);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void AutoHeightUsesCurveInkAndOnlyThePaintedPortionsOfDashes(PdfVersion version)
    {
        var amber = new PdfColor(193, 105, 23);
        var curve = new PdfVectorPath([PdfVectorStep.Move(10, 0), PdfVectorStep.Cubic(10, 100, 110, 0, 110, 100)],
            Stroke: amber, StrokeWidth: 12);
        var parabola = curve with { Steps = [PdfVectorStep.Move(15, 20), PdfVectorStep.Cubic(15, 100, 115, 100, 115, 20)] };
        var arch = curve with { Steps = [PdfVectorStep.Move(15, 20), PdfVectorStep.Cubic(15, 52, 47, 52, 47, 20)], Dashes = [19, 26] };
        var corner = new PdfVectorPath([PdfVectorStep.Move(20, 20), PdfVectorStep.Line(80, 100), PdfVectorStep.Line(140, 20)],
            Stroke: amber, StrokeWidth: 10);
        var ring = corner with { Steps = [PdfVectorStep.Move(80, 100), PdfVectorStep.Line(20, 20), PdfVectorStep.Line(140, 20),
            PdfVectorStep.Close()] };
        var clipped = corner with
        {
            Steps = [PdfVectorStep.Move(40, 0), PdfVectorStep.Line(40, 100)],
            Transform = new PdfTransform(1, 0, 0, 100),
            Clip = new PdfBox(0, 0, 120, 20.00000051)
        };
        var cases = new (PdfVectorPath Path, double Height)[]
        {
            (curve, 100),
            (parabola, 86),
            (parabola with { Fill = amber }, 86),
            // The stroke extremum occurs where the curve's radius of curvature equals the stroke radius.
            (curve with { Steps = [PdfVectorStep.Move(20, 20), PdfVectorStep.Cubic(26, 24, 29, 28, 29, 32)],
                StrokeWidth = 31.25 }, 35.375),
            (curve with { Steps = [PdfVectorStep.Move(20, 1600), PdfVectorStep.Cubic(20, 1601, 20, 1102, 20.000001, 103)],
                StrokeWidth = 10 }, 1605.0015),
            (curve with { Steps = [PdfVectorStep.Move(24, 24), PdfVectorStep.Cubic(36, 32, 24, 32, 36, 24)],
                StrokeWidth = 15.625 }, 33.1875),
            (arch, 41.6),
            (arch with { Fill = amber }, 44),
            (arch with { Transform = new PdfTransform(1, 0, 0, 2, 0, 3) }, 86.2),
            (corner with { Dashes = [50, 170] }, 63),
            (corner with { Dashes = [100, 200] }, 103),
            (corner with { Dashes = [100, 0] }, 103),
            (corner with { Dashes = [101, 200] }, 100 + 5 / 0.6),
            (corner with { Dashes = [0, 500] }, 1),
            (corner with { Dashes = [100, 200, 50] }, 103),
            (corner with { Steps = [PdfVectorStep.Move(20, 20), PdfVectorStep.Cubic(80, 100, 80, 100, 80, 100)],
                Dashes = [100, 200] }, 103),
            (corner with { Steps = [PdfVectorStep.Move(20, 20), PdfVectorStep.Cubic(20, 20, 20, 20, 80, 100),
                PdfVectorStep.Line(140, 20)], Dashes = [50, 50] }, 103),
            (corner with { Steps = [PdfVectorStep.Move(100, 80), PdfVectorStep.Cubic(88, 64, 72, 76, 84, 92),
                PdfVectorStep.Line(144, 12)], Dashes = [20, 20] }, 95),
            (corner with { Steps = [PdfVectorStep.Move(20, 20), PdfVectorStep.Cubic(21, 20, 22, 22, 19, 26)],
                StrokeWidth = 2, Dashes = [3.5, 3.5] }, 23.29479534105042),
            (ring with { Dashes = [80, 80] }, 103),
            (ring with { Dashes = [400, 10] }, 100 + 5 / 0.6),
            (ring, 100 + 5 / 0.6),
            (clipped, 2000.0001),
            (corner with { Steps = [PdfVectorStep.Move(20, 20), PdfVectorStep.Line(30, 20),
                PdfVectorStep.Move(20, 70), PdfVectorStep.Line(80, 70)], Dashes = [5, 100] }, 75)
        };
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        foreach (var (path, height) in cases)
        {
            var page = FlowPage(path, height);
            var document = new PdfDocument("Exact-fit stroke", "en-GB", "report-font", [page]);
            var layout = engine.InspectLayout(document, token);
            Assert.Empty(layout.Diagnostics);
            Assert.Equal(height, Assert.Single(layout.Items).Bounds.Height, precision: 8);
            using var output = new MemoryStream();
            var rendered = engine.Render(document, output, token);
            Assert.True(rendered.Succeeded, rendered.Diagnostics.FirstOrDefault()?.Message);
            var pdf = new PdfInspector(output.ToArray());
            Assert.Single(pdf.Pages);
            Assert.Equal(["/Document"], TagInspector.Validate(pdf));
            var clip = pdf.Operations(0).First(operation => operation.Name == "re");
            Assert.Equal(height, PdfInspector.Number(clip.Operands[3]), precision: 6);
            Assert.Equal(path.Dashes.IsDefaultOrEmpty ? 0 : 1, pdf.Operations(0).Count(op => op.Name == "d"));
        }

        // The segment spans fifty million dash cycles.
        var micro = corner with { Steps = [PdfVectorStep.Move(20, 20), PdfVectorStep.Line(80, 100)],
            Dashes = [0.000001, 0.000001] };
        var dense = engine.InspectLayout(new PdfDocument("Dense dash pattern", "en-GB", "report-font", [FlowPage(micro, 103)]), token);
        Assert.Empty(dense.Diagnostics);
        Assert.Equal(103 - 0.0000008, Assert.Single(dense.Items).Bounds.Height, precision: 8);

        var nearlyCollinear = curve with
        {
            Steps = [PdfVectorStep.Move(1100, 1100), PdfVectorStep.Cubic(2100, 2100.000001,
                1100.000001, 1100.000001, 100.000002, 100.000001)],
            StrokeWidth = 10
        };
        const double nearLineHeight = 1519.2135630195417;
        var nearLinePage = FlowPage(nearlyCollinear, nearLineHeight) with { Size = new PdfPageSize(
            PdfLength.FromPoints(2200), PdfLength.FromPoints(nearLineHeight + 20)) };
        var nearLine = engine.InspectLayout(new PdfDocument("Small regular turn", "en-GB", "report-font", [nearLinePage]), token);
        Assert.Empty(nearLine.Diagnostics);
        Assert.Equal(nearLineHeight, Assert.Single(nearLine.Items).Bounds.Height, precision: 8);

        var tooShort = new PdfDocument("Undersized frame", "en-GB", "report-font", [FlowPage(parabola, 85.99)]);
        using var rejected = new MemoryStream();
        Assert.Equal("LAY005", Assert.Single(engine.Render(tooShort, rejected, token).Diagnostics).Id);
        Assert.Equal(0, rejected.Length);

        var figure = new PdfFigure("figure", parabola, "A stroked arch.", "Arch");
        var stack = new PdfStack("stack", [figure]);
        var nested = new PdfDocument("Measured child figure", "en-GB", "report-font",
            [new(PdfPageSize.Letter, [new(stack, new PdfBox(10, 10, 160, 100))])]);
        using var nestedOutput = new MemoryStream();
        Assert.True(engine.Render(nested, nestedOutput, token).Succeeded);
        Assert.Equal(["/Document", "/Sect", "/Figure", "/Caption"], TagInspector.Validate(new PdfInspector(nestedOutput.ToArray())));

        static PdfPage FlowPage(PdfVectorPath path, double height) => new(
            new PdfPageSize(PdfLength.FromPoints(180), PdfLength.FromPoints(height + 20)), [],
            Flow: new PdfPageFlow([new PdfArtifact("stroke", path)], new PdfInsets(10)));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, false, false)]
    [InlineData(PdfVersion.Pdf17, false, true)]
    [InlineData(PdfVersion.Pdf17, true, false)]
    [InlineData(PdfVersion.Pdf17, true, true)]
    [InlineData(PdfVersion.Pdf20, false, false)]
    [InlineData(PdfVersion.Pdf20, false, true)]
    [InlineData(PdfVersion.Pdf20, true, false)]
    [InlineData(PdfVersion.Pdf20, true, true)]
    public void MultilineGraphicCaptionRemainsOneOrderedCaption(PdfVersion version, bool image, bool flow)
    {
        PdfBlock graphic = image
            ? new PdfImage("graphic", "pixel", PdfImageFormat.RawRgb, "One pixel.", "First line\r\nSecond line",
                Width: 1, Height: 1, FlowHeight: 65)
            : new PdfFigure("graphic", new PdfVectorPath([
                PdfVectorStep.Move(5, 5), PdfVectorStep.Line(60, 5), PdfVectorStep.Line(60, 40), PdfVectorStep.Close()],
                Fill: new PdfColor(0, 70, 70)), "A triangle.", "First line\nSecond line");
        var page = flow
            ? new PdfPage(PdfPageSize.Letter, [], Flow: new PdfPageFlow(
                [graphic, new PdfParagraph("following", "After the graphic.")], new PdfInsets(36)))
            : new PdfPage(PdfPageSize.Letter, [new(graphic, new(36, 36, 250, 150)),
                new(new PdfParagraph("following", "After the graphic."), new(36, 195, 250, 30))]);
        var document = new PdfDocument("Multiline caption", "en-GB", "report-font", [page]);
        var assets = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["pixel"] = [14, 100, 90] });
        var engine = new PdfEngine(new PdfEngineOptions(version), assets);
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        var result = engine.Render(document, output, token);
        Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
        var pdf = new PdfInspector(output.ToArray());
        var order = new List<(int Page, int Mark)>();
        Assert.Equal(["/Document", "/Figure", "/Caption", "/P"], TagInspector.Validate(pdf, order));
        var text = CompositionTests.MarkedText(pdf);
        Assert.Equal(["First line", "Second line", "After the graphic."],
            order.Where(text.ContainsKey).Select(mark => text[mark]).Where(line => line.Length != 0));
        if (flow)
        {
            var layout = engine.InspectLayout(document, token);
            Assert.Empty(layout.Diagnostics);
            var bounds = Assert.Single(layout.Items, item => item.ElementId == "graphic").Bounds;
            var next = Assert.Single(layout.Items, item => item.ElementId == "following").Bounds;
            Assert.Equal(image ? 90 : 65, bounds.Height, precision: 6);
            Assert.Equal(bounds.Y + bounds.Height, next.Y, precision: 6);
        }
        else
        {
            var tooShort = document with
            {
                Pages = [page with { Content = [new PdfPlacement(graphic, new PdfBox(36, 36, 250, 15))] }]
            };
            using var rejected = new MemoryStream();
            Assert.Equal("LAY005", Assert.Single(engine.Render(tooShort, rejected, token).Diagnostics).Id);
            Assert.Equal(0, rejected.Length);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public async Task CrossLanguageCrlfHasTheSameLayoutAndTagsAsAnIntactPair(PdfVersion version)
    {
        PdfDocument Document(params PdfRun[] runs) => new("Run boundaries", "en-GB", "report-font",
            [new(PdfPageSize.Letter, [new(new PdfParagraph("paragraph", [.. runs]), new(36, 36, 350, 100))])]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        using var intact = new MemoryStream();
        Assert.True(engine.Render(Document(new("Before\r\n"), new("Efter", "da-DK")), intact, token).Succeeded);
        var split = Document(new("Before\r"), new("", "de-DE"), new("\nEfter", "da-DK"));
        Assert.Empty(engine.Validate(split, token));
        using var sync = new MemoryStream();
        using var asyncOutput = new MemoryStream();
        Assert.True(engine.Render(split, sync, token).Succeeded);
        Assert.True((await engine.RenderAsync(split, asyncOutput, token)).Succeeded);
        Assert.Equal(intact.ToArray(), sync.ToArray());
        Assert.Equal(sync.ToArray(), asyncOutput.ToArray());

        using var loneCr = new MemoryStream();
        Assert.Equal("TXT002", Assert.Single(engine.Render(Document(new("Before\r"), new("Efter", "da-DK")), loneCr, token).Diagnostics).Id);
        Assert.Equal(0, loneCr.Length);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void LocalizedTemplateValuesCarryTheirOwnLanguageInThePdf(PdfVersion version)
    {
        var document = new PdfDocument("Localized values", "en-GB", "report-font",
            [new(PdfPageSize.Letter, [
                new(new PdfParagraph("date", "Placeholder"), new(36, 36, 400, 25)),
                new(new PdfParagraph("flag", "Placeholder"), new(36, 75, 400, 25)),
                new(new PdfParagraph("amount", "Placeholder"), new(36, 110, 400, 25))])]);
        var template = new PdfTemplate(document,
            [new("date", PdfTemplateType.Date), new("flag", PdfTemplateType.Boolean), new("amount", PdfTemplateType.Decimal)],
            [new PdfBindText("date", "date", "dd MMMM yyyy", Prefix: "Period ending ", Suffix: "."),
                new PdfBindText("flag", "flag", Prefix: "Ready: ", Suffix: "."),
                new PdfBindText("amount", "amount", "0.00", Prefix: "Amount: ")], "da-DK");
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("date", new PdfTemplateDate(new DateOnly(2025, 7, 31)))
            .Add("flag", new PdfTemplateFlag(true))
            .Add("amount", new PdfTemplateNumber(123.5m)));
        var token = TestContext.Current.CancellationToken;
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        var rendered = engine.RenderRecorded(new PdfSavedTemplate(template, new PdfRenderSettings(version)), data, output, token);
        Assert.True(rendered.Render.Succeeded, rendered.Render.Diagnostics.FirstOrDefault()?.Message);
        var pdf = new PdfInspector(output.ToArray());
        var order = new List<(int Page, int Mark)>();
        Assert.Equal(["/Document", "/P", "/Span", "/P", "/Span", "/P"], TagInspector.Validate(pdf, order));
        var text = CompositionTests.MarkedText(pdf);
        Assert.Equal(["Period ending ", "31 juli 2025", ".", "Ready: ", "ja", ".", "Amount: 123,50"],
            order.Select(mark => text[mark]));
        var root = PdfInspector.Dictionary(pdf.Resolve(pdf.Catalog["StructTreeRoot"]));
        var parents = PdfInspector.Dictionary(pdf.Resolve(root["ParentTree"]));
        var owners = PdfInspector.Array(PdfInspector.Array(parents["Nums"])[1]);
        Assert.Equal(new string?[] { null, "da-DK", null, null, "da-DK", null, null },
            order.Select(mark => PdfInspector.Dictionary(pdf.Resolve(owners[mark.Mark])).GetValueOrDefault("Lang") is byte[] language
                ? Encoding.UTF8.GetString(language) : null));
    }
}
