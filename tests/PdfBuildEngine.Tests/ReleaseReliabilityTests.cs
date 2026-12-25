using System.Collections.Immutable;

namespace PdfBuildEngine.Tests;

public sealed class ReleaseReliabilityTests
{
    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void DefinitionDepthCountsAuthoredBlocksIndependentlyOfTagsAndJson(PdfVersion version)
    {
        var token = TestContext.Current.CancellationToken;
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty);
        foreach (var (limit, depth) in new[] { (1, 1), (1, 2), (64, 63), (64, 64), (64, 65), (512, 257) })
        foreach (var flow in new[] { false, true })
        {
            var limits = new PdfLimits { MaxDepth = limit };
            var engine = new PdfEngine(new PdfEngineOptions(version, limits: limits), new CompositionTests.CountingFont());
            var box = new PdfBox(0, 0, 240, 24);
            PdfBlock block = new PdfList("item", [new("1", "Stock status")], PdfListNumbering.Decimal);
            for (var level = 1; level < depth; level++)
                block = new PdfSection(FormattableString.Invariant($"group-{level}"), [new(block, box)]);
            var page = flow
                ? new PdfPage(PdfPageSize.Letter, [], Flow: new PdfPageFlow([block], new PdfInsets(0)))
                : new PdfPage(PdfPageSize.Letter, [new(block, box)]);
            var document = new PdfDocument("Definition nesting", "en-GB", "report-font", [page]);
            var template = new PdfTemplate(document, [], []);
            using var output = new MemoryStream();
            var result = engine.Render(document, output, token);
            if (depth > Math.Min(limit, 256))
            {
                Assert.Equal("DEF008", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
                Assert.Equal("TPL002", Assert.Throws<PdfPersistenceException>(() =>
                    PdfTemplateBinder.Bind(template, data, limits, token)).Diagnostic.Id);
                continue;
            }

            Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
            var pdf = new PdfInspector(output.ToArray());
            Assert.Equal(depth - 1, TagInspector.Validate(pdf).Count(role => role == "/Sect"));
            Assert.Contains("Stock status", CompositionTests.MarkedText(pdf).Values);
            var bound = PdfTemplateBinder.Bind(template, data, limits, token);
            using var boundOutput = new MemoryStream();
            Assert.True(engine.Render(bound.Document, boundOutput, token).Succeeded);
            Assert.Equal(output.ToArray(), boundOutput.ToArray());
        }

        var scalar = new PdfTemplateData(data.Values.Add("label", new PdfTemplateText("Stock status")));
        var jsonLimits = new PdfLimits { MaxDepth = 4 };
        var json = PdfArchive.SaveTemplateData(scalar, jsonLimits, token);
        Assert.Equal("Stock status", Assert.IsType<PdfTemplateText>(PdfArchive.LoadTemplateData(json, jsonLimits, token).Values["label"]).Value);
        var tooShallow = jsonLimits with { MaxDepth = 3 };
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() => PdfArchive.LoadTemplateData(json, tooShallow, token)).Diagnostic.Id);
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() => PdfArchive.SaveTemplateData(scalar, tooShallow, token)).Diagnostic.Id);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void RenderingAtTheDepthCeilingEitherSucceedsOrReturnsAStackDiagnostic(PdfVersion version)
    {
        var limits = new PdfLimits { MaxDepth = 512 };
        var engine = new PdfEngine(new PdfEngineOptions(version, limits: limits), new CompositionTests.CountingFont());
        var box = new PdfBox(0, 0, 240, 24);
        PdfBlock block = new PdfParagraph("notice", "Stock status");
        for (var level = 1; level < 256; level++)
            block = new PdfSection(FormattableString.Invariant($"group-{level}"), [new(block, box)]);

        foreach (var page in new PdfPage[] { new(PdfPageSize.Letter, [new(block, box)]),
            new(PdfPageSize.Letter, [], Flow: new([block], new PdfInsets(0))) })
        {
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Definition nesting", "en-GB", "report-font", [page]),
                output, TestContext.Current.CancellationToken);
            Assert.True(output.CanWrite);
            if (result.Succeeded)
                Assert.Equal(255, TagInspector.Validate(new PdfInspector(output.ToArray())).Count(role => role == "/Sect"));
            else
            {
                Assert.Equal("DEF008", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
            }
        }
    }

    [Fact]
    public void ArchiveDepthRemainsBoundedWhenTheConfiguredLimitIsHigher()
    {
        var token = TestContext.Current.CancellationToken;
        var limits = new PdfLimits { MaxDepth = 512 };
        var box = new PdfBox(0, 0, 240, 24);

        PdfSavedDocument Nested(int sections)
        {
            PdfBlock block = new PdfParagraph("notice", "Stock status");
            for (var index = 0; index < sections; index++)
                block = new PdfSection(FormattableString.Invariant($"group-{index}"), [new(block, box)]);
            var document = new PdfDocument("Archive nesting", "en-GB", "report-font", [new(PdfPageSize.Letter, [new(block, box)])]);
            return new PdfSavedDocument(document, new(PdfVersion.Pdf17));
        }

        var saved = PdfArchive.SaveDocument(Nested(82), limits, token);
        var loaded = PdfArchive.LoadDocument(saved, limits, token);
        Assert.Equal(saved, PdfArchive.SaveDocument(loaded, limits, token));
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.LoadDocument(saved, limits with { MaxDepth = 255 }, token)).Diagnostic.Id);
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.SaveDocument(Nested(83), limits, token)).Diagnostic.Id);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void MalformedProjectedTableCoordinatesRejectWithoutWriting(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var token = TestContext.Current.CancellationToken;
        foreach (var x in new[] { double.NaN, double.PositiveInfinity, 1e14, -1.0, 48.0 })
        foreach (var flow in new[] { true, false })
        {
            var table = new PdfTable("table", ["Status"], []);
            var section = new PdfSection("section", [new(table, new PdfBox(x, 0, 100, 24))]);
            var page = flow
                ? new PdfPage(PdfPageSize.Letter, [], Flow: new PdfPageFlow([section], new PdfInsets(18)))
                : new PdfPage(PdfPageSize.Letter, [new(new PdfStack("stack", [section]), new PdfBox(18, 18, 240, 48))]);
            using var output = new MemoryStream();
            var result = engine.Render(new PdfDocument("Projected table", "en-GB", "report-font", [page]), output, token);
            if (x == 48.0)
            {
                Assert.True(result.Succeeded, string.Join(", ", result.Diagnostics));
                Assert.Contains("Status", CompositionTests.MarkedText(new PdfInspector(output.ToArray())).Values);
            }
            else
            {
                Assert.Equal("LAY005", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
                Assert.True(output.CanWrite);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void MissingProjectedChildrenReturnDiagnosticsBeforeWriting(PdfVersion version)
    {
        var token = TestContext.Current.CancellationToken;
        var engine = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont());
        var box = new PdfBox(0, 0, 120, 24);
        foreach (var missing in new PdfPlacement[] { null!, new(null!, box) })
        {
            var inner = new PdfSection("inner", [missing]);
            var outer = new PdfSection("outer", [new(inner, box)]);
            foreach (var page in new PdfPage[] {
                new(PdfPageSize.Letter, [], Flow: new PdfPageFlow([inner], new PdfInsets(0))),
                new(PdfPageSize.Letter, [], Flow: new PdfPageFlow([outer], new PdfInsets(0))),
                new(PdfPageSize.Letter, [new(outer, box)]) })
            {
                var document = new PdfDocument("Missing projected child", "en-GB", "report-font", [page]);
                using var output = new MemoryStream();
                var result = engine.Render(document, output, token);
                Assert.Equal("DEF001", Assert.Single(result.Diagnostics).Id);
                Assert.Equal(0, output.Length);
                Assert.True(output.CanWrite);
            }
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, 19717)]
    [InlineData(PdfVersion.Pdf20, 19720)]
    public void SeededMalformedInputsFailBeforeTheDestinationCopy(PdfVersion version, int seed)
    {
        const string privateValue = "Private fixture value";
        var token = TestContext.Current.CancellationToken;
        var random = new Random(seed);
        var font = TrueTypeFixture.Create();
        var assets = new Dictionary<string, byte[]> { ["seed-font"] = font, ["pixels"] = [8, 9, 10] };
        var engine = new PdfEngine(new PdfEngineOptions(version), new ImageTests.ImageAssets(assets));
        var paragraph = Document(new PdfParagraph("text", privateValue), new PdfBox(20, 20, 400, 30));
        var raw = Document(new PdfImage("image", "pixels", PdfImageFormat.RawRgb, "One test pixel.", Width: 1, Height: 1),
            new PdfBox(20, 20, 120, 100));
        var chart = ChartTests.Example(PdfChartKind.Line, "en-GB");
        var template = new PdfTemplate(paragraph, [new("value", PdfTemplateType.Decimal)], [new PdfBindText("text", "value")]);
        var data = ImmutableDictionary<string, PdfTemplateValue>.Empty;
        var json = PdfArchive.SaveDocument(new(paragraph, new PdfRenderSettings(version)), cancellationToken: token);
        using var baseline = new MemoryStream();
        Assert.True(engine.Render(paragraph, baseline, token).Succeeded);
        var expectedPdf = baseline.ToArray();
        Assert.Equal(["/Document", "/P"], TagInspector.Validate(new PdfInspector(expectedPdf)));

        for (var index = 0; index < 12; index++)
        {
            var malformedPdf = (byte[])expectedPdf.Clone();
            malformedPdf[^random.Next(2, 7)] = (byte)'X';
            Assert.Throws<InvalidDataException>(() => new PdfInspector(malformedPdf));
            assets["seed-font"] = font[..random.Next(1, 12)];
            Reject(paragraph, "FNT001");
            assets["seed-font"] = font;
            assets["pixels"] = new byte[random.Next(4, 24)];
            Reject(raw, "IMG001");
            var axis = random.Next(20, 200);
            Reject(Document(chart with { AxisMinimum = axis, AxisMaximum = axis + 5 }, new(20, 20, 430, 320)), "CHT001");
            Reject(Document(new PdfParagraph("text", privateValue), new(610 + random.Next(3, 50), 20, 25, 20)), "LAY005");
            var incompleteJson = json.AsMemory(0, random.Next(1, json.Length - 1));
            Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
                PdfArchive.LoadDocument(incompleteJson, cancellationToken: token)).Diagnostic.Id);
            var bindingError = Assert.Throws<PdfPersistenceException>(() => PdfTemplateBinder.Bind(template,
                new PdfTemplateData(data.Add("value", new PdfTemplateText(privateValue + random.Next()))), cancellationToken: token));
            Assert.Equal("TPL001", bindingError.Diagnostic.Id);
            Assert.DoesNotContain(privateValue, bindingError.Message, StringComparison.Ordinal);
        }

        using var retry = new MemoryStream();
        Assert.True(engine.Render(paragraph, retry, token).Succeeded);
        Assert.Equal(expectedPdf, retry.ToArray());

        void Reject(PdfDocument source, string code)
        {
            using var sink = new MemoryStream();
            var diagnostic = Assert.Single(engine.Render(source, sink, token).Diagnostics);
            Assert.Equal(code, diagnostic.Id);
            Assert.DoesNotContain(privateValue, diagnostic.Message, StringComparison.Ordinal);
            Assert.Equal(0, sink.Length);
        }
    }

    private static PdfDocument Document(PdfBlock block, PdfBox box)
        => new("Seeded inputs", "en-GB", "seed-font", [new(PdfPageSize.Letter, [new(block, box)])]);
}
