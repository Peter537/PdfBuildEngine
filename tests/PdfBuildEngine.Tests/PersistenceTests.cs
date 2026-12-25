using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PdfBuildEngine.Samples;

namespace PdfBuildEngine.Tests;

public sealed class PersistenceTests
{
    [Fact]
    public void TableCellLanguagesAreOptionalInVersionOneArchives()
    {
        var token = TestContext.Current.CancellationToken;
        var table = new PdfTable("table", ["Note", "Status"], [["Betaling", "Paid"], ["Invoice", "Envoyé"]]);
        var settings = new PdfRenderSettings();
        var original = PdfArchive.SaveDocument(new(Definition(table), settings), cancellationToken: token);
        var untagged = PdfArchive.LoadDocument(original, cancellationToken: token);
        Assert.DoesNotContain("\"cellLanguages\"", Encoding.UTF8.GetString(original), StringComparison.Ordinal);
        Assert.True(Assert.IsType<PdfTable>(untagged.Document.Pages[0].Content[0].Block).CellLanguages.IsDefault);
        Assert.Equal(original, PdfArchive.SaveDocument(untagged, cancellationToken: token));

        var tagged = table with { CellLanguages = [new(0, 1, "en-GB"), new(1, 0, "da-DK"), new(2, 1, "fr")] };
        var archive = PdfArchive.SaveDocument(new(Definition(tagged), settings), cancellationToken: token);
        var restored = PdfArchive.LoadDocument(archive, cancellationToken: token);
        var restoredTable = Assert.IsType<PdfTable>(restored.Document.Pages[0].Content[0].Block);
        Assert.Equal(tagged.CellLanguages.ToArray(), restoredTable.CellLanguages.ToArray());
        Assert.Equal(archive, PdfArchive.SaveDocument(restored, cancellationToken: token));
        var json = Encoding.UTF8.GetString(archive);
        var missingRow = json.Replace("\"language\":\"da-DK\",\"row\":1", "\"language\":\"da-DK\"", StringComparison.Ordinal);
        Assert.NotEqual(json, missingRow);
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.LoadDocument(Encoding.UTF8.GetBytes(missingRow), cancellationToken: token)).Diagnostic.Id);

        static PdfDocument Definition(PdfTable block) => new("Languages", "en", "report-font",
            [new(PdfPageSize.Letter, [new(block, new(20, 20, 180, 75))])]);
    }

    [Fact]
    public void HandAuthoredSchemaLoadsAndRendersCanonically()
    {
        const string json = """
            {"schemaVersion":1,"kind":"document","value":{
              "settings":{"version":"pdf17","compressStreams":false},
              "document":{"title":"Hand-authored","language":"en-GB","font":"report-font","pages":[
                {"size":{"width":612,"height":792},"content":[
                  {"block":{"$kind":"paragraph","id":"text","runs":[{"text":"A"}]},
                   "box":{"x":20,"y":20,"width":100,"height":20}}
                ]}
              ]}
            }}
            """;
        var token = TestContext.Current.CancellationToken;
        var saved = PdfArchive.LoadDocument(Encoding.UTF8.GetBytes(json), cancellationToken: token);
        var first = PdfArchive.SaveDocument(saved, cancellationToken: token);
        Assert.Equal(first, PdfArchive.SaveDocument(PdfArchive.LoadDocument(first, cancellationToken: token), cancellationToken: token));
        Assert.False(saved.Settings.CompressStreams);
        Assert.Equal(PdfPageSize.Letter, saved.Document.Pages[0].Size);
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        var result = engine.RenderRecorded(saved, output, token);
        Assert.True(result.Render.Succeeded, result.Render.Diagnostics.FirstOrDefault()?.Message);
        Assert.False(result.Record!.Settings.CompressStreams);
        Assert.Equal(["/Document", "/P"], TagInspector.Validate(new PdfInspector(output.ToArray())));
        Assert.Equal(Hash(output.ToArray()), result.Record.PdfSha256);
        var recordJson = PdfArchive.SaveReproduction(result.Record, cancellationToken: token);
        var parsedRecord = PdfArchive.LoadReproduction(recordJson, cancellationToken: token);
        Assert.Equal(recordJson, PdfArchive.SaveReproduction(parsedRecord, cancellationToken: token));
        using var duplicate = new MemoryStream();
        Assert.True(engine.Reproduce(saved, parsedRecord, duplicate, token).Render.Succeeded);
        Assert.Equal(output.ToArray(), duplicate.ToArray());
        using var mismatched = new MemoryStream();
        var altered = parsedRecord with { Settings = parsedRecord.Settings with { CompressStreams = true } };
        Assert.Equal("REP001", Assert.Single(engine.Reproduce(saved, altered, mismatched, token).Render.Diagnostics).Id);
        Assert.Equal(0, mismatched.Length);
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.SaveReproduction(parsedRecord with { Runtime = parsedRecord.Runtime with { EngineModuleId = Guid.Empty } },
                cancellationToken: token)).Diagnostic.Id);
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.SaveReproduction(parsedRecord with { Settings = new PdfRenderSettings(Limits: new PdfLimits { MaxPages = -1 }) },
                cancellationToken: token)).Diagnostic.Id);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void RecordedEntryPointsRejectInvalidSavedLimitsWithoutWriting(PdfVersion version)
    {
        var (source, data, raw) = Template("en-GB");
        var token = TestContext.Current.CancellationToken;
        var template = source with { Settings = new PdfRenderSettings(version) };
        var bound = PdfTemplateBinder.Bind(template.Template, data, cancellationToken: token);
        var document = new PdfSavedDocument(bound.Document, template.Settings, bound.Assets);
        var assets = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["swatch"] = raw });
        var engine = new PdfEngine(assets: assets);
        using var baseline = new MemoryStream();
        var fromTemplate = Assert.IsType<PdfReproductionRecord>(engine.RenderRecorded(template, data, baseline, token).Record);
        baseline.SetLength(0);
        var fromDocument = Assert.IsType<PdfReproductionRecord>(engine.RenderRecorded(document, baseline, token).Record);
        assets.Reads.Clear();

        var invalid = template.Settings with { Limits = new PdfLimits { MaxPages = 0 } };
        var invalidDocument = document with { Settings = invalid };
        var invalidTemplate = template with { Settings = invalid };
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.SaveDocument(invalidDocument, cancellationToken: token)).Diagnostic.Id);
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.SaveTemplate(invalidTemplate, cancellationToken: token)).Diagnostic.Id);

        using var sink = new MemoryStream();
        AssertRejected(engine.RenderRecorded(invalidDocument, sink, token));
        AssertRejected(engine.RenderRecorded(invalidTemplate, data, sink, token));
        AssertRejected(engine.Reproduce(invalidDocument, fromDocument, sink, token));
        AssertRejected(engine.Reproduce(invalidTemplate, data, fromTemplate, sink, token));
        Assert.Empty(assets.Reads);

        void AssertRejected(PdfRecordedRender result)
        {
            Assert.False(result.Render.Succeeded);
            Assert.Null(result.Record);
            var diagnostic = Assert.Single(result.Render.Diagnostics);
            Assert.Equal("PST002", diagnostic.Id);
            Assert.Equal("settings", diagnostic.Path);
            Assert.Equal(0, result.Render.BytesWritten);
            Assert.Equal(0, sink.Length);
            Assert.Equal(0, sink.Position);
            Assert.True(sink.CanWrite);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TypedFluentSavedAndBoundDefinitionsRenderTheSameAuthoredDocument(PdfVersion version)
    {
        var token = TestContext.Current.CancellationToken;
        var settings = new PdfRenderSettings(version);
        var typed = FixedDocument.Typed();
        var archived = PdfArchive.LoadDocument(PdfArchive.SaveDocument(new(typed, settings), cancellationToken: token),
            cancellationToken: token);
        var template = new PdfSavedTemplate(new PdfTemplate(typed, [new("title", PdfTemplateType.Text)],
            [new PdfBindText("heading", "title")]), settings);
        var loaded = PdfArchive.LoadTemplate(PdfArchive.SaveTemplate(template, cancellationToken: token),
            cancellationToken: token);
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("title", new PdfTemplateText("Inventory")));
        var bound = PdfTemplateBinder.Bind(loaded.Template, data, cancellationToken: token);
        var engine = new PdfEngine(settings.ToOptions(), new CompositionTests.CountingFont());
        byte[]? baseline = null;
        foreach (var document in new[] { typed, FixedDocument.Fluent(), archived.Document, bound.Document })
        {
            using var output = new MemoryStream();
            var render = engine.Render(document, output, token);
            Assert.True(render.Succeeded, render.Diagnostics.FirstOrDefault()?.Message);
            var bytes = output.ToArray();
            CompositionTests.AssertSample(version, new PdfInspector(bytes));
            baseline ??= bytes;
            Assert.Equal(baseline, bytes);
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FullModelAndOptionsRoundTripThroughCanonicalJson(PdfVersion version)
    {
        var fixedDocument = FixedDocument.Typed();
        var heading = new PdfSection("more", [new(new PdfHeading("second", 2, "More"), new(0, 0, 210, 30))]);
        var columns = new PdfRow("columns", [new(PdfColumn.Fixed(100), new PdfParagraph("left", "First")),
            new(PdfColumn.Weight(), new PdfParagraph("right", "Second"))]);
        var flow = new PdfPage(PdfPageSize.Letter, [], Flow: new PdfPageFlow(
            [new PdfStack("stack", [heading, columns]), new PdfPageBreak("break"), new PdfParagraph("end", "End")],
            new PdfInsets(18), Footer: "{page}/{pages}"));
        var media = new PdfPage(PdfPageSize.Letter,
            [new(new PdfImage("photo", "raw", PdfImageFormat.RawRgb, "One colored pixel.", Width: 1, Height: 1), new(20, 20, 100, 100)),
             new(ChartTests.Example(PdfChartKind.Line, "da-DK"), new(20, 150, 420, 280))]);
        var theme = new PdfTheme
        {
            Named = ImmutableDictionary<string, PdfStyle>.Empty
                .Add("z", new PdfStyle { BorderWidth = 1, Padding = new PdfInsets(2) })
                .Add("a", new PdfStyle { TextColor = new PdfColor(3, 10, 30) })
        };
        var doc = fixedDocument with { Pages = [.. fixedDocument.Pages, flow, media], Theme = theme };
        var pixel = new byte[] { 9, 8, 7 };
        var expectedFont = new PdfAssetHash("report-font", Hash(TrueTypeFixture.Create()));
        var expectedPixel = new PdfAssetHash("raw", Hash(pixel));
        var settings = new PdfRenderSettings(version, false, new PdfLimits { MaxPages = 20 }, ["report-font"],
            new PdfStyle { TextColor = new PdfColor(40, 30, 20) });
        var saved = new PdfSavedDocument(doc, settings, [expectedFont, expectedPixel]);
        var token = TestContext.Current.CancellationToken;
        var json = PdfArchive.SaveDocument(saved, cancellationToken: token);
        var loaded = PdfArchive.LoadDocument(json, cancellationToken: token);
        Assert.Equal(json, PdfArchive.SaveDocument(loaded, cancellationToken: token));
        Assert.Equal(json, PdfArchive.SaveDocument(saved with { Assets = [expectedPixel, expectedFont] }, cancellationToken: token));
        var engine = new PdfEngine(assets: new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["raw"] = pixel }));
        using var first = new MemoryStream();
        using var second = new MemoryStream();
        var original = engine.RenderRecorded(saved, first, token);
        Assert.True(original.Render.Succeeded, original.Render.Diagnostics.FirstOrDefault()?.Message);
        var rerendered = engine.Reproduce(loaded, original.Record!, second, token);
        Assert.True(rerendered.Render.Succeeded, rerendered.Render.Diagnostics.FirstOrDefault()?.Message);
        Assert.Equal(first.ToArray(), second.ToArray());
        Assert.Equal(4, original.Render.PageCount);
        Assert.Equal(new[] { expectedPixel, expectedFont }, original.Record!.Assets.ToArray());
        Assert.Equal(version, original.Record.Settings.Version);
        Assert.NotEqual(Guid.Empty, original.Record.Runtime.EngineModuleId);
        Assert.NotEmpty(original.Record.Runtime.Runtime);
        Assert.NotEmpty(original.Record.Runtime.OperatingSystemArchitecture);
        var left = new List<(int Page, int Mark)>();
        var right = new List<(int Page, int Mark)>();
        Assert.Equal(TagInspector.Validate(new PdfInspector(first.ToArray()), left), TagInspector.Validate(new PdfInspector(second.ToArray()), right));
        Assert.Equal(left, right);
        var renderer = new PdfEngine(settings.ToOptions(), new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["raw"] = pixel }));
        var originalLayout = renderer.InspectLayout(doc, token);
        var loadedLayout = renderer.InspectLayout(loaded.Document, token);
        Assert.Empty(originalLayout.Diagnostics);
        Assert.Equal(originalLayout.Pages.ToArray(), loadedLayout.Pages.ToArray());
        Assert.Equal(originalLayout.Items.ToArray(), loadedLayout.Items.ToArray());
    }

    [Theory]
    [InlineData("en-GB", "12.50", "08 September 2026")]
    [InlineData("da-DK", "12,50", "08 september 2026")]
    public void TypedTemplateBindsConditionsRepeatedRowsAndChartData(string culture, string decimalText, string dateText)
    {
        var (template, data, raw) = Template(culture);
        var token = TestContext.Current.CancellationToken;
        var archive = PdfArchive.SaveTemplate(template, cancellationToken: token);
        var supplied = PdfArchive.SaveTemplateData(data, cancellationToken: token);
        var loaded = PdfArchive.LoadTemplate(archive, cancellationToken: token);
        var values = PdfArchive.LoadTemplateData(supplied, cancellationToken: token);
        Assert.Equal(archive, PdfArchive.SaveTemplate(loaded, cancellationToken: token));
        Assert.Equal(supplied, PdfArchive.SaveTemplateData(values, cancellationToken: token));
        var bound = PdfTemplateBinder.Bind(loaded.Template, values, cancellationToken: token);
        var page = bound.Document.Pages[0];
        Assert.DoesNotContain(page.Content, item => item.Block.Id == "optional");
        Assert.DoesNotContain("optional", page.ReadingOrder);
        Assert.Equal("Inventory", Assert.IsType<PdfHeading>(page.Content[0].Block).Text);
        var dateRuns = Assert.IsType<PdfParagraph>(page.Content[1].Block).Runs;
        Assert.Equal("Date " + dateText, string.Concat(dateRuns.Select(run => run.Text)));
        if (culture == "da-DK")
            Assert.Equal([new PdfRun("Date "), new PdfRun(dateText, "da-DK")], dateRuns);
        else
            Assert.Null(Assert.Single(dateRuns).Language);
        Assert.Equal("Price " + decimalText, Assert.Single(Assert.IsType<PdfParagraph>(page.Content[2].Block).Runs).Text);
        var table = Assert.IsType<PdfTable>(page.Content[3].Block);
        Assert.Equal(new[] { "Jan", culture == "da-DK" ? "-2,50" : "-2.50" }, table.Rows[0].ToArray());
        Assert.Equal("swatch", Assert.IsType<PdfImage>(page.Content[4].Block).Asset);
        var chart = Assert.IsType<PdfChart>(page.Content[5].Block);
        Assert.Equal(["Jan", "Feb"], chart.Categories);
        Assert.Equal([-2.5, 1.5], chart.Series[0].Values);
        Assert.Equal(culture, chart.Culture);
        Assert.Equal(Hash(raw), Assert.Single(bound.Assets).Sha256);
        var included = values with { Values = values.Values.SetItem("include", new PdfTemplateFlag(true)) };
        var includedPage = PdfTemplateBinder.Bind(loaded.Template, included, cancellationToken: token).Document.Pages[0];
        Assert.Contains(includedPage.Content, item => item.Block.Id == "optional");
        Assert.Equal("optional", includedPage.ReadingOrder[^1]);

        var assets = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["swatch"] = raw });
        var engine = new PdfEngine(assets: assets);
        using var one = new MemoryStream();
        using var two = new MemoryStream();
        var recorded = engine.RenderRecorded(loaded, values, one, token);
        Assert.True(recorded.Render.Succeeded, recorded.Render.Diagnostics.FirstOrDefault()?.Message);
        Assert.True(engine.Render(bound.Document, two, token).Succeeded);
        Assert.Equal(one.ToArray(), two.ToArray());
        Assert.Equal(Hash(archive), recorded.Record!.TemplateSha256);
        Assert.Equal(Hash(supplied), recorded.Record.DataSha256);

        using var another = new MemoryStream();
        var changed = values with { Values = values.Values.SetItem("unused", new PdfTemplateText("different")) };
        var updated = engine.RenderRecorded(loaded, changed, another, token);
        Assert.True(updated.Render.Succeeded);
        Assert.Equal(one.ToArray(), another.ToArray());
        Assert.NotEqual(recorded.Record.DataSha256, updated.Record!.DataSha256);
        using var rejected = new MemoryStream();
        Assert.Equal("REP001", Assert.Single(engine.Reproduce(loaded, changed, recorded.Record, rejected, token).Render.Diagnostics).Id);
        Assert.Equal(0, rejected.Length);
        Assert.True(engine.Reproduce(loaded, values, recorded.Record, rejected, token).Render.Succeeded);
        Assert.Equal(one.ToArray(), rejected.ToArray());
    }

    [Fact]
    public void ChangedAndMissingAssetsAreDetectedBeforeRecordedBytesAreWritten()
    {
        var (saved, values, raw) = Template("en-GB");
        var map = new Dictionary<string, byte[]> { ["swatch"] = raw };
        var token = TestContext.Current.CancellationToken;
        var engine = new PdfEngine(assets: new ImageTests.ImageAssets(map));
        using var output = new MemoryStream();
        var good = engine.RenderRecorded(saved, values, output, token);
        Assert.True(good.Render.Succeeded);
        using var sink = new MemoryStream();
        map["swatch"] = [1, 2, 3];
        Assert.Equal("REP002", Assert.Single(engine.Reproduce(saved, values, good.Record!, sink, token).Render.Diagnostics).Id);
        Assert.Equal(0, sink.Length);
        map["swatch"] = [];
        Assert.Equal("REP002", Assert.Single(engine.Reproduce(saved, values, good.Record!, sink, token).Render.Diagnostics).Id);
        Assert.Equal(0, sink.Length);
        map.Remove("swatch");
        Assert.Equal("AST002", Assert.Single(engine.Reproduce(saved, values, good.Record!, sink, token).Render.Diagnostics).Id);
        Assert.Equal(0, sink.Length);
        map["swatch"] = raw;
        Assert.True(engine.Reproduce(saved, values, good.Record!, sink, token).Render.Succeeded);
    }

    [Theory]
    [InlineData("version", "PST003")]
    [InlineData("kind", "PST004")]
    [InlineData("block type", "PST004")]
    [InlineData("duplicate", "PST002")]
    [InlineData("unknown field", "PST002")]
    [InlineData("non-finite", "PST002")]
    [InlineData("combined enum", "PST002")]
    [InlineData("too long", "PST001")]
    public void UnsupportedJsonFailsWithoutExposingValues(string fault, string code)
    {
        var document = new PdfSavedDocument(FixedDocument.Typed(), new PdfRenderSettings());
        var token = TestContext.Current.CancellationToken;
        var json = Encoding.UTF8.GetString(PdfArchive.SaveDocument(document, cancellationToken: token));
        var invalid = fault switch
        {
            "version" => json.Replace("\"schemaVersion\":1", "\"schemaVersion\":2", StringComparison.Ordinal),
            "kind" => json.Replace("\"kind\":\"document\"", "\"kind\":\"unrecognized\"", StringComparison.Ordinal),
            "block type" => json.Replace("\"$kind\":\"paragraph\"", "\"$kind\":\"unsupported\"", StringComparison.Ordinal),
            "duplicate" => json.Replace("\"schemaVersion\":1", "\"schemaVersion\":0,\"schemaVersion\":1", StringComparison.Ordinal),
            "unknown field" => json.Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"extra\":\"Confidential\"", StringComparison.Ordinal),
            "non-finite" => json.Replace("\"x\":36", "\"x\":1e999", StringComparison.Ordinal),
            "combined enum" => json.Replace("\"version\":\"pdf17\"", "\"version\":\"pdf17, pdf20\"", StringComparison.Ordinal),
            _ => json
        };
        var limits = fault == "too long" ? new PdfLimits { MaxJsonBytes = 64 } : new PdfLimits();
        var error = Assert.Throws<PdfPersistenceException>(() => PdfArchive.LoadDocument(Encoding.UTF8.GetBytes(invalid), limits, token));
        Assert.Equal(code, error.Diagnostic.Id);
        Assert.DoesNotContain("Confidential", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ScalarValuesAreRequiredAndMetadataMayFollowOrdinaryMembers()
    {
        const string valueFirst = """{"kind":"templateData","schemaVersion":1,"value":{"values":{"n":{"value":3.5,"$kind":"decimal"}}}}""";
        const string missing = """{"kind":"templateData","schemaVersion":1,"value":{"values":{"n":{"$kind":"decimal"}}}}""";
        var token = TestContext.Current.CancellationToken;
        var actual = PdfArchive.LoadTemplateData(Encoding.UTF8.GetBytes(valueFirst), cancellationToken: token);
        Assert.Equal(3.5m, Assert.IsType<PdfTemplateNumber>(actual.Values["n"]).Value);
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.LoadTemplateData(Encoding.UTF8.GetBytes(missing), cancellationToken: token)).Diagnostic.Id);
        var named = new PdfTheme { Named = ImmutableDictionary<string, PdfStyle>.Empty.Add("$kind", new PdfStyle { FontSize = 11 }) };
        var report = new PdfSavedDocument(FixedDocument.Typed() with { Theme = named }, new PdfRenderSettings());
        var json = PdfArchive.SaveDocument(report, cancellationToken: token);
        var decoded = PdfArchive.LoadDocument(json, cancellationToken: token);
        Assert.Equal(11, decoded.Document.Theme!.Named!["$kind"].FontSize);
        Assert.Equal(json, PdfArchive.SaveDocument(decoded, cancellationToken: token));
        var incompleteBox = Encoding.UTF8.GetString(json).Replace("\"x\":36,", "", StringComparison.Ordinal);
        Assert.NotEqual(Encoding.UTF8.GetString(json), incompleteBox);
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.LoadDocument(Encoding.UTF8.GetBytes(incompleteBox), cancellationToken: token)).Diagnostic.Id);
    }

    [Fact]
    public void ArchiveRejectsMissingTypedCollectionPayloads()
    {
        var token = TestContext.Current.CancellationToken;
        var values = ImmutableDictionary<string, PdfTemplateValue>.Empty;
        foreach (var invalid in new PdfTemplateValue[] { new PdfTemplateRows(default), new PdfTemplateText(null!), null! })
            Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
                PdfArchive.SaveTemplateData(new(values.Add("n", invalid)), cancellationToken: token)).Diagnostic.Id);
        var valid = PdfArchive.SaveTemplateData(new(values.Add("n", new PdfTemplateRows([]))), cancellationToken: token);
        Assert.Empty(Assert.IsType<PdfTemplateRows>(PdfArchive.LoadTemplateData(valid, cancellationToken: token).Values["n"]).Value);
        const string missing = """{"kind":"templateData","schemaVersion":1,"value":{"values":{"n":null}}}""";
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.LoadTemplateData(Encoding.UTF8.GetBytes(missing), cancellationToken: token)).Diagnostic.Id);
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.SaveTemplateData(new(values.Add("n", new PdfTemplateText("\uD800"))), cancellationToken: token)).Diagnostic.Id);
    }

    [Fact]
    public void ArchiveEnforcesTheSameScalarRulesInDefinitionsAndDefaults()
    {
        var token = TestContext.Current.CancellationToken;
        var row = ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("x", null!);
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("x", PdfTemplateType.Text);
        var definition = new PdfDocument("Insets", "en", "report-font",
            [new(PdfPageSize.Letter, [], Flow: new PdfPageFlow([new PdfParagraph("p", "Text")], new PdfInsets(12)))]);
        var template = new PdfTemplate(definition, [new("rows", PdfTemplateType.Rows, Fields: fields,
            Default: new PdfTemplateRows([row]))], []);
        var saved = new PdfSavedTemplate(template, new PdfRenderSettings());
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.SaveTemplate(saved, cancellationToken: token)).Diagnostic.Id);
        var validRow = row.SetItem("x", new PdfTemplateText("placeholder"));
        var validTemplate = template with { Parameters = [template.Parameters[0] with { Default = new PdfTemplateRows([validRow]) }] };
        var json = Encoding.UTF8.GetString(PdfArchive.SaveTemplate(saved with { Template = validTemplate }, cancellationToken: token));
        var invalidDefault = json.Replace("""{"$kind":"text","value":"placeholder"}""", "null", StringComparison.Ordinal);
        var invalidInsets = json.Replace("\"margins\":{\"bottom\":12,\"left\":12,\"right\":12,\"top\":12}",
            "\"margins\":{\"left\":12}", StringComparison.Ordinal);
        foreach (var invalid in new[] { invalidDefault, invalidInsets })
        {
            Assert.NotEqual(json, invalid);
            Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() => PdfArchive.LoadTemplate(
                Encoding.UTF8.GetBytes(invalid), cancellationToken: token)).Diagnostic.Id);
        }
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() => PdfArchive.SaveTemplate(
            saved with { Template = validTemplate with { Culture = null! } }, cancellationToken: token)).Diagnostic.Id);
    }

    [Fact]
    public void JsonExactByteLimitDepthAndCancellationAreEnforced()
    {
        var token = TestContext.Current.CancellationToken;
        var source = new PdfSavedDocument(FixedDocument.Typed(), new PdfRenderSettings());
        var original = PdfArchive.SaveDocument(source, cancellationToken: token);
        var limit = new PdfLimits { MaxJsonBytes = original.Length };
        Assert.Equal(original, PdfArchive.SaveDocument(source, limit, token));
        Assert.Equal(original, PdfArchive.SaveDocument(PdfArchive.LoadDocument(original, limit, token), limit, token));
        var shortLimit = limit with { MaxJsonBytes = original.Length - 1 };
        Assert.Equal("PST001", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.SaveDocument(source, shortLimit, token)).Diagnostic.Id);
        Assert.Equal("PST001", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.LoadDocument(original, shortLimit, token)).Diagnostic.Id);
        Assert.Equal("PST002", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.LoadDocument(original, limit with { MaxDepth = 4 }, token)).Diagnostic.Id);
        using var stopped = CancellationTokenSource.CreateLinkedTokenSource(token);
        stopped.Cancel();
        Assert.Throws<OperationCanceledException>(() => PdfArchive.LoadDocument(original, cancellationToken: stopped.Token));
        Assert.Throws<OperationCanceledException>(() => PdfArchive.SaveDocument(source, cancellationToken: stopped.Token));
    }

    [Fact]
    public void TypedAssetManifestsHonorCancellationAndRejectImpossibleJsonBudgetsBeforeSorting()
    {
        var token = TestContext.Current.CancellationToken;
        var (template, _, _) = Template("en-GB");
        var settings = template.Settings;
        var digest = new string('A', 64);
        var document = new PdfSavedDocument(template.Template.Document, settings);
        var runtime = new PdfRuntimeIdentity("0.1.0", new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "runtime", "platform", "architecture", "process", "globalization");
        var record = new PdfReproductionRecord(digest, settings, digest, runtime, [], digest, 1);
        var entries = Enumerable.Range(1, 50_000)
            .Select(i => new PdfAssetHash(i.ToString(System.Globalization.CultureInfo.InvariantCulture), digest))
            .ToImmutableArray();
        var oversized = new PdfLimits { MaxJsonBytes = 128 };
        Action[] saves =
        [
            () => PdfArchive.SaveDocument(document with { Assets = entries }, oversized, token),
            () => PdfArchive.SaveTemplate(template with { Assets = entries }, oversized, token),
            () => PdfArchive.SaveReproduction(record with { Assets = entries }, oversized, token),
        ];
        foreach (var save in saves)
        {
            Assert.Equal("PST001", Assert.Throws<PdfPersistenceException>(save).Diagnostic.Id);
            var before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal("PST001", Assert.Throws<PdfPersistenceException>(save).Diagnostic.Id);
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 64 * 1024);
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        stop.Cancel();
        ImmutableArray<PdfAssetHash> invalid = [new("../fixture", digest)];
        Assert.Throws<OperationCanceledException>(() => PdfArchive.SaveDocument(document with { Assets = invalid }, cancellationToken: stop.Token));
        Assert.Throws<OperationCanceledException>(() => PdfArchive.SaveTemplate(template with { Assets = invalid }, cancellationToken: stop.Token));
        Assert.Throws<OperationCanceledException>(() => PdfArchive.SaveReproduction(record with { Assets = invalid }, cancellationToken: stop.Token));
        Assert.Equal("PST005", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.SaveDocument(document with { Assets = invalid }, cancellationToken: token)).Diagnostic.Id);
    }

    [Fact]
    public void TypedRowsAndFallbackListsHonorSmallJsonBudgetsBeforeWalkingOrCopying()
    {
        var token = TestContext.Current.CancellationToken;
        var (template, _, _) = Template("en-GB");
        var asset = new PdfTemplateAsset(new PdfAssetHash("fixture", new string('A', 64)));
        var row = ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("attachment", asset);
        var rows = new PdfTemplateRows([.. Enumerable.Repeat(row, 32_768)]);
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("rows", rows));
        var defaults = template with { Template = template.Template with
        {
            Parameters = [new("rows", PdfTemplateType.Rows, Default: rows,
                Fields: ImmutableDictionary<string, PdfTemplateType>.Empty.Add("attachment", PdfTemplateType.Asset))]
        } };
        var fallbacks = template.Settings with { FallbackFonts = [.. Enumerable.Repeat("face", 32_768)] };
        var document = new PdfSavedDocument(template.Template.Document, fallbacks);
        var limit = new PdfLimits { MaxJsonBytes = 128 };
        Action[] cases =
        [
            () => PdfArchive.SaveTemplateData(data, limit, token),
            () => PdfArchive.SaveTemplate(defaults, limit, token),
            () => PdfArchive.SaveDocument(document, limit, token)
        ];
        foreach (var save in cases)
        {
            Assert.Equal("PST001", Assert.Throws<PdfPersistenceException>(save).Diagnostic.Id);
            var before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal("PST001", Assert.Throws<PdfPersistenceException>(save).Diagnostic.Id);
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 64 * 1024);
        }

        var small = data with { Values = data.Values.SetItem("rows", new PdfTemplateRows([row])) };
        var bytes = PdfArchive.SaveTemplateData(small, cancellationToken: token);
        var exact = limit with { MaxJsonBytes = bytes.Length };
        Assert.Equal(bytes, PdfArchive.SaveTemplateData(PdfArchive.LoadTemplateData(bytes, exact, token), exact, token));
        Assert.Equal("PST001", Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.SaveTemplateData(small, exact with { MaxJsonBytes = bytes.Length - 1 }, token)).Diagnostic.Id);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void BoundChartTablePreservesSourceDecimalsThroughStandaloneArchiveAndReplay(PdfVersion version)
    {
        var token = TestContext.Current.CancellationToken;
        var chart = new PdfChart("responses", PdfChartKind.Line, "Calibration response",
            "The table gives the exact readings for each calibration.", ["Initial"], [new("Reading", [0])],
            AxisMinimum: -0.2, AxisMaximum: 0.2);
        var ledger = new PdfTable("ledger", ["ID", "Exact reading"], []);
        var document = new PdfDocument("Calibration ledger and chart", "da-DK", "report-font",
            [new(PdfPageSize.Letter,
                [new(ledger, new(36, 36, 540, 150)), new(chart, new(36, 209, 540, 420))])]);
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty
            .Add("id", PdfTemplateType.Text).Add("reading", PdfTemplateType.Decimal);
        var definition = new PdfTemplate(document, [new("rows", PdfTemplateType.Rows, Fields: fields)],
            [new PdfBindRows("ledger", "rows", [new("id"), new("reading")]), new PdfBindChart("responses", "rows", "id", ["reading"])],
            "da-DK");
        var saved = new PdfSavedTemplate(definition, new PdfRenderSettings(version));
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("rows",
            new PdfTemplateRows([Row("CAL-A", 0.1000000000000000000000000001m), Row("CAL-B", 0.1000000000000000000000000002m),
                Row("CAL-C", -0.1000000000000000000000000003m), Row("CAL-D", 0.125m),
                Row("CAL-E", 0.0000000000000000000000000001m), Row("CAL-F", -0.0000000000000000000000000001m)])));
        var loaded = PdfArchive.LoadTemplate(PdfArchive.SaveTemplate(saved, cancellationToken: token), cancellationToken: token);
        var inputs = PdfArchive.LoadTemplateData(PdfArchive.SaveTemplateData(data, cancellationToken: token), cancellationToken: token);
        var engine = new PdfEngine(saved.Settings.ToOptions(), new CompositionTests.CountingFont());
        using var baseline = new MemoryStream();
        var recording = engine.RenderRecorded(loaded, inputs, baseline, token);
        Assert.True(recording.Render.Succeeded, recording.Render.Diagnostics.FirstOrDefault()?.Message);
        var pdf = new PdfInspector(baseline.ToArray());
        var text = CompositionTests.MarkedText(pdf).Values.ToArray();
        foreach (var exact in new[] { "0,1000000000000000000000000001", "0,1000000000000000000000000002",
                     "-0,1000000000000000000000000003", "0,125",
                     "0,0000000000000000000000000001", "-0,0000000000000000000000000001" })
            Assert.Equal(2, text.Count(value => value == exact));

        using var replay = new MemoryStream();
        Assert.True(engine.Reproduce(loaded, inputs, recording.Record!, replay, token).Render.Succeeded);
        Assert.Equal(baseline.ToArray(), replay.ToArray());
        var bound = PdfTemplateBinder.Bind(loaded.Template, inputs, cancellationToken: token);
        var series = Assert.IsType<PdfChart>(bound.Document.Pages[0].Content[1].Block).Series.Single();
        Assert.Equal([0.1, 0.1, -0.1, 0.125, (double)0.0000000000000000000000000001m,
            (double)-0.0000000000000000000000000001m], series.Values);
        var standalone = new PdfSavedDocument(bound.Document, saved.Settings);
        var snapshot = PdfArchive.SaveDocument(standalone, cancellationToken: token);
        Assert.Contains("\"exactTemplate", Encoding.UTF8.GetString(snapshot));
        var restored = PdfArchive.LoadDocument(snapshot, cancellationToken: token);
        Assert.Equal(snapshot, PdfArchive.SaveDocument(restored, cancellationToken: token));
        using var roundTrip = new MemoryStream();
        Assert.True(engine.Render(restored.Document, roundTrip, token).Succeeded);
        Assert.Equal(baseline.ToArray(), roundTrip.ToArray());

        var boundPage = restored.Document.Pages.Single();
        var placement = boundPage.Content[1];
        var originalChart = Assert.IsType<PdfChart>(placement.Block);
        AssertCopy(originalChart);
        var updatedChart = originalChart with { Series = [series with { Values = series.Values.SetItem(0, 0.15) }] };
        AssertCopy(updatedChart);
        var edited = restored.Document with { Pages = [boundPage with { Content = boundPage.Content.SetItem(1,
            placement with { Block = updatedChart }) }] };
        using var revised = new MemoryStream();
        Assert.True(engine.Render(edited, revised, token).Succeeded);
        var revisedText = CompositionTests.MarkedText(new PdfInspector(revised.ToArray())).Values;
        Assert.Single(revisedText, value => value == "0,15");
        Assert.Single(revisedText, value => value == "0,1000000000000000000000000001");
        Assert.Equal(2, revisedText.Count(value => value == "0,1000000000000000000000000002"));

        var savedEdit = PdfArchive.LoadDocument(PdfArchive.SaveDocument(new(edited, saved.Settings),
            cancellationToken: token), cancellationToken: token);
        var editedPage = savedEdit.Document.Pages.Single();
        var editedPlacement = editedPage.Content[1];
        var editedChart = Assert.IsType<PdfChart>(editedPlacement.Block);
        var editedSeries = editedChart.Series.Single();
        var changedBack = editedChart with { Series = [editedSeries with { Values = editedSeries.Values.SetItem(0, 0.1) }] };
        var reverted = savedEdit.Document with { Pages = [editedPage with { Content = editedPage.Content.SetItem(1,
            editedPlacement with { Block = changedBack }) }] };
        using var renderedReversion = new MemoryStream();
        Assert.True(engine.Render(reverted, renderedReversion, token).Succeeded);
        var revertedText = CompositionTests.MarkedText(new PdfInspector(renderedReversion.ToArray())).Values;
        Assert.Equal(text.Count(value => value == "0,1") + 1, revertedText.Count(value => value == "0,1"));
        Assert.Single(revertedText, value => value == "0,1000000000000000000000000001");
        Assert.Equal(2, revertedText.Count(value => value == "0,1000000000000000000000000002"));

        var appended = RenderResized(originalChart, originalChart.Categories.Add("CAL-G"), series.Values.Add(0.175), out _);
        Assert.Equal(2, appended.Count(value => value == "0,1000000000000000000000000001"));
        Assert.Equal(2, appended.Count(value => value == "-0,0000000000000000000000000001"));
        Assert.Single(appended, value => value == "0,175");
        var shorter = RenderResized(originalChart, originalChart.Categories.RemoveAt(5), series.Values.RemoveAt(5), out var shortened);
        Assert.Equal(2, shorter.Count(value => value == "0,1000000000000000000000000001"));
        Assert.Single(shorter, value => value == "-0,0000000000000000000000000001");
        var shortenedSeries = shortened.Series.Single();
        var extendedAgain = RenderResized(shortened, shortened.Categories.Add("CAL-F"), shortenedSeries.Values.Add(series.Values[5]), out _);
        Assert.Equal(2, extendedAgain.Count(value => value == "0,1000000000000000000000000001"));
        Assert.Single(extendedAgain, value => value == "-0,0000000000000000000000000001");

        var frontRemoved = RenderResized(originalChart, originalChart.Categories.RemoveAt(0), series.Values.RemoveAt(0), out _);
        Assert.Equal(1, ReadingCount(frontRemoved, "CAL-A", "0,1000000000000000000000000001"));
        Assert.Equal(2, ReadingCount(frontRemoved, "CAL-B", "0,1000000000000000000000000002"));
        var frontInserted = RenderResized(originalChart, originalChart.Categories.Insert(0, "CAL-NEW"),
            series.Values.Insert(0, 0.1), out _);
        Assert.Equal(1, ReadingCount(frontInserted, "CAL-NEW", "0,1"));
        Assert.Equal(2, ReadingCount(frontInserted, "CAL-A", "0,1000000000000000000000000001"));
        Assert.Equal(2, ReadingCount(frontInserted, "CAL-B", "0,1000000000000000000000000002"));

        var normalSnapshot = PdfArchive.SaveDocument(new(document, saved.Settings), cancellationToken: token);
        Assert.DoesNotContain("\"exactTemplate", Encoding.UTF8.GetString(normalSnapshot));

        static int ReadingCount(string[] values, string category, string reading) =>
            values.Zip(values.Skip(1)).Count(pair => pair.First == category && pair.Second == reading);

        static void AssertCopy(PdfChart source)
        {
            var copy = source with { };
            Assert.Equal(source, copy);
            Assert.Equal(source.GetHashCode(), copy.GetHashCode());
            Assert.True(new Dictionary<PdfChart, bool> { [source] = true }.ContainsKey(copy));
        }

        string[] RenderResized(PdfChart source, ImmutableArray<string> categories, ImmutableArray<double> values,
            out PdfChart loadedChart)
        {
            var resized = source with { Categories = categories, Series = [source.Series.Single() with { Values = values }] };
            var resizedDocument = restored.Document with { Pages = [boundPage with { Content = boundPage.Content.SetItem(1,
                placement with { Block = resized }) }] };
            var roundTripped = PdfArchive.LoadDocument(PdfArchive.SaveDocument(new(resizedDocument, saved.Settings),
                cancellationToken: token), cancellationToken: token);
            loadedChart = Assert.IsType<PdfChart>(roundTripped.Document.Pages.Single().Content[1].Block);
            using var rendered = new MemoryStream();
            var result = engine.Render(roundTripped.Document, rendered, token);
            Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
            return [.. CompositionTests.MarkedText(new PdfInspector(rendered.ToArray())).Values];
        }

        static ImmutableDictionary<string, PdfTemplateValue> Row(string id, decimal reading) =>
            ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("id", new PdfTemplateText(id))
                .Add("reading", new PdfTemplateNumber(reading));
    }

    [Fact]
    public void TemplateMapsUseUniqueOrdinalNamesRegardlessOfCallerComparer()
    {
        var token = TestContext.Current.CancellationToken;
        var (saved, data, _) = Template("en-GB");
        var template = saved.Template;
        var rowParameterIndex = template.Parameters.IndexOf(template.Parameters.Single(parameter => parameter.Name == "rows"));
        var rowParameter = template.Parameters[rowParameterIndex];
        var inputRows = Assert.IsType<PdfTemplateRows>(data.Values["rows"]);
        var keys = ReferenceEqualityComparer.Instance;
        var alternateRows = inputRows with { Value = [.. inputRows.Value.Select(row => row.WithComparers(keys))] };
        var alternateSchema = rowParameter.Fields!.WithComparers(keys);
        var alternateTemplate = template with { Parameters = template.Parameters.SetItem(rowParameterIndex,
            rowParameter with { Fields = alternateSchema }) };
        var alternateData = data with { Values = data.Values.SetItem("rows", alternateRows).WithComparers(keys) };
        var expected = PdfTemplateBinder.Bind(template, data, cancellationToken: token);
        var actual = PdfTemplateBinder.Bind(alternateTemplate, alternateData, cancellationToken: token);
        Assert.Equal(PdfArchive.SaveDocument(new(expected.Document, saved.Settings), cancellationToken: token),
            PdfArchive.SaveDocument(new(actual.Document, saved.Settings), cancellationToken: token));

        const string privateName = "SyntheticPrivateParameter";
        var duplicateInputs = data.Values.WithComparers(keys)
            .Add(privateName, new PdfTemplateText("one"))
            .Add(new string(privateName.AsSpan()), new PdfTemplateText("two"));
        Reject(template, data with { Values = duplicateInputs });
        var duplicateFields = alternateSchema.Add(new string("north".AsSpan()), PdfTemplateType.Decimal);
        Reject(template with { Parameters = template.Parameters.SetItem(rowParameterIndex,
            rowParameter with { Fields = duplicateFields }) }, data);
        var duplicateRecord = inputRows.Value[0].Remove("south").WithComparers(keys)
            .Add(new string("north".AsSpan()), new PdfTemplateNumber(100));
        Reject(template, data with { Values = data.Values.SetItem("rows",
            inputRows with { Value = inputRows.Value.SetItem(0, duplicateRecord) }) });

        void Reject(PdfTemplate source, PdfTemplateData values)
        {
            var failure = Assert.Throws<PdfPersistenceException>(() => PdfTemplateBinder.Bind(source, values, cancellationToken: token));
            Assert.Equal("TPL001", failure.Diagnostic.Id);
            Assert.DoesNotContain(privateName, failure.ToString());
            Assert.DoesNotContain("north", failure.ToString());
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void RecordedRendersPropagateDestinationExceptionsAfterPartialWrites(PdfVersion version)
    {
        var token = TestContext.Current.CancellationToken;
        var (source, data, pixels) = Template("en-GB");
        var configured = source with { Settings = source.Settings with { Version = version } };
        var saved = PdfArchive.LoadTemplate(PdfArchive.SaveTemplate(configured, cancellationToken: token), cancellationToken: token);
        var savedData = PdfArchive.LoadTemplateData(PdfArchive.SaveTemplateData(data, cancellationToken: token), cancellationToken: token);
        var bound = PdfTemplateBinder.Bind(saved.Template, savedData, cancellationToken: token);
        var definition = new PdfSavedDocument(bound.Document, saved.Settings);
        var document = PdfArchive.LoadDocument(PdfArchive.SaveDocument(definition, cancellationToken: token), cancellationToken: token);
        var engine = new PdfEngine(saved.Settings.ToOptions(),
            new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["swatch"] = pixels }));
        using var baseline = new MemoryStream();
        using var templateBaseline = new MemoryStream();
        var fromDocument = engine.RenderRecorded(document, baseline, token);
        var fromTemplate = engine.RenderRecorded(saved, savedData, templateBaseline, token);
        Assert.True(fromDocument.Render.Succeeded);
        Assert.True(fromTemplate.Render.Succeeded);
        Assert.Equal(baseline.ToArray(), templateBaseline.ToArray());
        var failure = Assert.Throws<PdfPersistenceException>(() => PdfArchive.LoadDocument(ReadOnlyMemory<byte>.Empty, cancellationToken: token));
        Func<Stream, PdfRecordedRender>[] operations =
        [
            sink => engine.RenderRecorded(document, sink, token),
            sink => engine.Reproduce(document, fromDocument.Record!, sink, token),
            sink => engine.RenderRecorded(saved, savedData, sink, token),
            sink => engine.Reproduce(saved, savedData, fromTemplate.Record!, sink, token)
        ];
        foreach (var render in operations)
        {
            using var broken = new PersistenceFailureSink(failure);
            Assert.Same(failure, Assert.Throws<PdfPersistenceException>(() => render(broken)));
            Assert.Equal("%PDF-"u8.ToArray(), broken.ToArray());
            Assert.True(broken.CanWrite);
            using var retry = new MemoryStream();
            Assert.True(render(retry).Render.Succeeded);
            Assert.Equal(baseline.ToArray(), retry.ToArray());
        }
    }

    private sealed class PersistenceFailureSink(PdfPersistenceException failure) : MemoryStream
    {
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            base.Write(buffer[..5]);
            throw failure;
        }
    }

    [Theory]
    [InlineData("1234567890123456789012345678.99")]
    [InlineData("-1234567890123456789012345678.99")]
    [InlineData("1e-29")]
    [InlineData("10e-30")]
    [InlineData("79228162514264337593543950335.1")]
    [InlineData("79228162514264337593543950336")]
    public void ArchiveRejectsDecimalTokensThatWouldLoseValue(string token)
    {
        var json = DecimalDataJson(token);
        var cancellation = TestContext.Current.CancellationToken;
        var error = Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.LoadTemplateData(json, cancellationToken: cancellation));
        Assert.Equal("PST002", error.Diagnostic.Id);
        Assert.DoesNotContain(token, error.Diagnostic.Message);

        var (saved, _, _) = Template("en-GB");
        var archive = Encoding.UTF8.GetString(PdfArchive.SaveTemplate(saved, cancellationToken: cancellation));
        const string defaultNumber = "\"value\":12.5";
        Assert.Contains(defaultNumber, archive);
        var modified = Encoding.UTF8.GetBytes(archive.Replace(defaultNumber, "\"value\":" + token, StringComparison.Ordinal));
        var defaultError = Assert.Throws<PdfPersistenceException>(() =>
            PdfArchive.LoadTemplate(modified, cancellationToken: cancellation));
        Assert.Equal("PST002", defaultError.Diagnostic.Id);
        Assert.DoesNotContain(token, defaultError.Diagnostic.Message);
    }

    [Theory]
    [InlineData("1234567890123456789012345678.9", "1234567890123456789012345678.9")]
    [InlineData("1e-28", "0.0000000000000000000000000001")]
    [InlineData("100e-30", "0.0000000000000000000000000001")]
    [InlineData("792281625142643375935439503350e-1", "79228162514264337593543950335")]
    [InlineData("-1.230000000000000000000000000000000e+2", "-123")]
    [InlineData("0e-1000", "0")]
    public void ArchiveRetainsExactlyRepresentableDecimalValues(string token, string expected)
    {
        var cancellation = TestContext.Current.CancellationToken;
        var loaded = PdfArchive.LoadTemplateData(DecimalDataJson(token), cancellationToken: cancellation);
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), Assert.IsType<PdfTemplateNumber>(loaded.Values["amount"]).Value);
        var archive = PdfArchive.SaveTemplateData(loaded, cancellationToken: cancellation);
        Assert.Equal(archive, PdfArchive.SaveTemplateData(PdfArchive.LoadTemplateData(archive, cancellationToken: cancellation),
            cancellationToken: cancellation));
    }

    private static byte[] DecimalDataJson(string token) => Encoding.UTF8.GetBytes(
        "{\"schemaVersion\":1,\"kind\":\"templateData\",\"value\":{\"values\":{\"amount\":{\"$kind\":\"decimal\",\"value\":" +
        token + "}}}}");

    [Fact]
    public void BindingRejectsMissingWrongAndPathLikeInputs()
    {
        var (saved, data, _) = Template("en-GB");
        var token = TestContext.Current.CancellationToken;
        Assert.Equal("TPL001", Assert.Throws<PdfPersistenceException>(() =>
            PdfTemplateBinder.Bind(saved.Template, data with { Values = data.Values.Remove("title") }, cancellationToken: token)).Diagnostic.Id);
        Assert.Equal("TPL001", Assert.Throws<PdfPersistenceException>(() =>
            PdfTemplateBinder.Bind(saved.Template, data with { Values = data.Values.SetItem("date", new PdfTemplateText("Confidential")) },
                cancellationToken: token)).Diagnostic.Id);
        var bad = data.Values.SetItem("picture", new PdfTemplateAsset(new PdfAssetHash("../private.png", new string('0', 64))));
        Assert.Equal("PST005", Assert.Throws<PdfPersistenceException>(() =>
            PdfTemplateBinder.Bind(saved.Template, new PdfTemplateData(bad), cancellationToken: token)).Diagnostic.Id);
        Assert.Equal("TPL002", Assert.Throws<PdfPersistenceException>(() =>
            PdfTemplateBinder.Bind(saved.Template, data, new PdfLimits { MaxOperations = 4 }, token)).Diagnostic.Id);
    }

    [Fact]
    public void InactiveBranchesDoNotRequireValuesOrDeclareUnusedAssets()
    {
        var marker = new byte[] { 0, 255, 0 };
        var hidden = new PdfStack("hidden",
            [new PdfImage("hidden-image", "pixel", PdfImageFormat.RawRgb, "A red marker.", Width: 1, Height: 1, FlowHeight: 20),
             new PdfParagraph("hidden-notes", "Placeholder")]);
        var wrapper = new PdfRow("row", [new(PdfColumn.Weight(), new PdfStack("outer", [hidden]))]);
        var document = new PdfDocument("Conditional assets", "en", "report-font", [new(PdfPageSize.Letter,
            [new(wrapper, new(20, 20, 200, 90)),
             new(new PdfImage("live-image", "placeholder", PdfImageFormat.RawRgb, "A green marker.", Width: 1, Height: 1),
                 new(20, 110, 100, 100))],
            ["row", "live-image"])]);
        var template = new PdfTemplate(document,
            [new("show", PdfTemplateType.Boolean), new("hidden", PdfTemplateType.Asset),
             new("live", PdfTemplateType.Asset), new("note", PdfTemplateType.Text, Required: false)],
            [new PdfBindCondition("hidden", "show"), new PdfBindImage("hidden-image", "hidden"),
             new PdfBindImage("live-image", "live"), new PdfBindText("hidden-notes", "note")]);
        var values = ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("show", new PdfTemplateFlag(false))
            .Add("hidden", new PdfTemplateAsset(new PdfAssetHash("pixel", Hash([255, 0, 0]))))
            .Add("live", new PdfTemplateAsset(new PdfAssetHash("pixel", Hash(marker))));
        var token = TestContext.Current.CancellationToken;
        var bound = PdfTemplateBinder.Bind(template, new PdfTemplateData(values), cancellationToken: token);
        Assert.Equal("live-image", Assert.Single(bound.Document.Pages[0].Content).Block.Id);
        Assert.Equal("live-image", Assert.Single(bound.Document.Pages[0].ReadingOrder));
        Assert.Equal(Hash(marker), Assert.Single(bound.Assets).Sha256);
        var resolver = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["pixel"] = marker });
        var engine = new PdfEngine(assets: resolver);
        using var output = new MemoryStream();
        Assert.True(engine.RenderRecorded(new PdfSavedTemplate(template, new PdfRenderSettings()),
            new PdfTemplateData(values), output, token).Render.Succeeded);
        Assert.Equal(1, resolver.Reads["pixel"]);
        var staticTemplate = template with { Bindings = template.Bindings.RemoveAt(1) };
        var savedStatic = new PdfSavedTemplate(staticTemplate, new PdfRenderSettings(), [new("pixel", Hash([255, 0, 0]))]);
        using var staticOutput = new MemoryStream();
        Assert.True(engine.RenderRecorded(savedStatic, new PdfTemplateData(values), staticOutput, token).Render.Succeeded);
        Assert.Equal(output.ToArray(), staticOutput.ToArray());
        var shown = values.SetItem("show", new PdfTemplateFlag(true)).Add("note", new PdfTemplateText("Visible"));
        using var failedOutput = new MemoryStream();
        var failure = engine.RenderRecorded(savedStatic, new PdfTemplateData(shown), failedOutput, token);
        Assert.Equal("REP002", Assert.Single(failure.Render.Diagnostics).Id);
        Assert.Equal(0, failedOutput.Length);
    }

    [Theory]
    [InlineData("missing", null, null, null)]
    [InlineData("month", "0.00", null, null)]
    [InlineData("month", null, "da_DK", null)]
    [InlineData("month", null, "", null)]
    [InlineData("month", null, null, "missing")]
    [InlineData("month", null, null, "count")]
    [InlineData("month", null, "da-DK", "tag")]
    public void RepeatedColumnDefinitionsAreCheckedWithZeroRows(string field, string? format, string? language, string? languageField)
    {
        var document = new PdfDocument("Empty table", "en", "report-font", [new(PdfPageSize.Letter,
            [new(new PdfTable("t", ["Name"], []), new(20, 20, 120, 50))])]);
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("month", PdfTemplateType.Text)
            .Add("count", PdfTemplateType.Decimal).Add("tag", PdfTemplateType.Text);
        var template = new PdfTemplate(document, [new("data", PdfTemplateType.Rows, Fields: fields)],
            [new PdfBindRows("t", "data", [new(field, format) { Language = language, LanguageField = languageField }])]);
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("data", new PdfTemplateRows([])));
        var token = TestContext.Current.CancellationToken;
        Assert.Equal("TPL001", Assert.Throws<PdfPersistenceException>(() =>
            PdfTemplateBinder.Bind(template, data, cancellationToken: token)).Diagnostic.Id);
        var valid = template with { Bindings = [new PdfBindRows("t", "data", [new("month")])] };
        var table = Assert.IsType<PdfTable>(PdfTemplateBinder.Bind(valid, data, cancellationToken: token)
            .Document.Pages[0].Content[0].Block);
        Assert.Empty(table.Rows);
        Assert.True(table.CellLanguages.IsDefault);
    }

    [Fact]
    public void RepeatedRowsBindFixedAndPerRecordCellLanguagesFromSavedTemplates()
    {
        var token = TestContext.Current.CancellationToken;
        var table = new PdfTable("table", ["Écriture", "Status", "Count"], [["Placeholder", "Placeholder", "0"]])
        {
            CellLanguages = [new(0, 0, "fr")]
        };
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("note", PdfTemplateType.Text)
            .Add("status", PdfTemplateType.Text).Add("count", PdfTemplateType.Decimal).Add("tag", PdfTemplateType.Text);
        var template = TemplateWith(table);
        var saved = new PdfSavedTemplate(template, new PdfRenderSettings());
        var archive = PdfArchive.SaveTemplate(saved, cancellationToken: token);
        var loaded = PdfArchive.LoadTemplate(archive, cancellationToken: token);
        Assert.Equal(archive, PdfArchive.SaveTemplate(loaded, cancellationToken: token));
        var json = Encoding.UTF8.GetString(archive);
        Assert.Contains("\"field\":\"count\",\"format\":null}", json, StringComparison.Ordinal);

        var bound = PdfTemplateBinder.Bind(loaded.Template,
            Data(Row("Betaling", "Reçu", 2, "da-DK"), Row("Payment", "Confirmé", 3, "")), cancellationToken: token);
        var result = Assert.IsType<PdfTable>(bound.Document.Pages[0].Content[0].Block);
        Assert.Equal(["Betaling", "Reçu", "2"], result.Rows[0]);
        Assert.Equal(["Payment", "Confirmé", "3"], result.Rows[1]);
        Assert.Equal(new PdfTableCellLanguage[] { new(0, 0, "fr"), new(1, 0, "da-DK"), new(1, 1, "fr"), new(2, 1, "fr") },
            result.CellLanguages.ToArray());
        Assert.Equal("TPL001", Assert.Throws<PdfPersistenceException>(() => PdfTemplateBinder.Bind(loaded.Template,
            Data(Row("Betaling", "Reçu", 2, "da_DK")), cancellationToken: token)).Diagnostic.Id);

        var stale = table with { CellLanguages = table.CellLanguages.Add(new(1, 0, "da-DK")) };
        Assert.Equal("TPL001", Assert.Throws<PdfPersistenceException>(() => PdfTemplateBinder.Bind(TemplateWith(stale),
            Data(Row("Payment", "Reçu", 2, "")), cancellationToken: token)).Diagnostic.Id);

        PdfTemplate TemplateWith(PdfTable skeleton) => new(new("Languages", "en", "report-font",
            [new(PdfPageSize.Letter, [new(skeleton, new(20, 20, 180, 75))])]),
            [new("data", PdfTemplateType.Rows, Fields: fields)],
            [new PdfBindRows("table", "data", [new("note") { LanguageField = "tag" }, new("status") { Language = "fr" }, new("count")])]);

        static PdfTemplateData Data(params ImmutableDictionary<string, PdfTemplateValue>[] rows)
            => new(ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("data", new PdfTemplateRows([.. rows])));

        static ImmutableDictionary<string, PdfTemplateValue> Row(string note, string status, decimal count, string language)
            => ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("note", new PdfTemplateText(note))
                .Add("status", new PdfTemplateText(status)).Add("count", new PdfTemplateNumber(count))
                .Add("tag", new PdfTemplateText(language));
    }

    [Fact]
    public void RepeatedRowsConsumeTheOperationBudgetBeforeExpansion()
    {
        var document = new PdfDocument("Bounded table", "en", "report-font", [new(PdfPageSize.Letter,
            [new(new PdfTable("t", ["Name", "Value"], []), new(20, 20, 120, 50))])]);
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty
            .Add("name", PdfTemplateType.Text).Add("qty", PdfTemplateType.Decimal);
        var template = new PdfTemplate(document, [new("data", PdfTemplateType.Rows, Fields: fields)],
            [new PdfBindRows("t", "data", [new("name"), new("qty")])]);
        var row = ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("name", new PdfTemplateText("Row")).Add("qty", new PdfTemplateNumber(2));
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("data", new PdfTemplateRows([row, row, row, row])));
        var token = TestContext.Current.CancellationToken;
        Assert.Equal("TPL002", Assert.Throws<PdfPersistenceException>(() =>
            PdfTemplateBinder.Bind(template, data, new PdfLimits { MaxOperations = 23 }, token)).Diagnostic.Id);
        var bound = PdfTemplateBinder.Bind(template, data, new PdfLimits { MaxOperations = 24 }, token);
        Assert.Equal(4, Assert.IsType<PdfTable>(bound.Document.Pages[0].Content[0].Block).Rows.Length);
    }

    [Fact]
    public async Task RecordedReportsReproduceAcrossAmbientCulturesConcurrently()
    {
        var (saved, data, raw) = Template("da-DK");
        var assetResolver = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["swatch"] = raw });
        var token = TestContext.Current.CancellationToken;
        using var baseline = new MemoryStream();
        var record = new PdfEngine(assets: assetResolver).RenderRecorded(saved, data, baseline, token).Record;
        Assert.NotNull(record);
        Assert.NotEmpty(record.Runtime.Globalization);
        Assert.NotEmpty(record.SettingsSha256);
        var jobs = new[] { "en-US", "da-DK", "fr-FR", "en-GB", "de-DE" }.Select(name => Task.Run(() =>
        {
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                using var output = new MemoryStream();
                var render = new PdfEngine(assets: assetResolver).Reproduce(saved, data, record, output, token);
                Assert.True(render.Render.Succeeded);
                Assert.Equal(record.PdfSha256, render.Record!.PdfSha256);
                return output.ToArray();
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }, token));
        foreach (var result in await Task.WhenAll(jobs))
            Assert.Equal(baseline.ToArray(), result);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ReproductionChecksEachSnapshotAndRetriesWithoutWriting(PdfVersion version)
    {
        var (source, data, raw) = Template("da-DK");
        var saved = source with { Settings = new PdfRenderSettings(version) };
        var token = TestContext.Current.CancellationToken;
        var resolver = new Dictionary<string, byte[]> { ["swatch"] = raw };
        var engine = new PdfEngine(assets: new ImageTests.ImageAssets(resolver));
        using var baseline = new MemoryStream();
        var recorded = engine.RenderRecorded(saved, data, baseline, token);
        Assert.True(recorded.Render.Succeeded);
        var original = Assert.IsType<PdfReproductionRecord>(recorded.Record);
        var record = PdfArchive.LoadReproduction(PdfArchive.SaveReproduction(original, cancellationToken: token),
            cancellationToken: token);
        using var sink = new MemoryStream();

        Changed(saved with { Template = saved.Template with { Culture = "en-GB" } }, data, record, "REP001");
        Changed(saved with { Settings = saved.Settings with { CompressStreams = false } }, data, record, "REP001");
        Changed(saved, data with { Values = data.Values.SetItem("date", new PdfTemplateDate(new DateOnly(2026, 9, 9))) },
            record, "REP001");
        Changed(saved, data, record with { Runtime = record.Runtime with { Globalization = "alternate sorting baseline" } }, "REP001");
        Changed(saved, data, record with { Bytes = record.Bytes + 1 }, "REP003");

        var unused = data with { Values = data.Values.SetItem("unused", new PdfTemplateText("a new unused note")) };
        Changed(saved, unused, record, "REP001");
        using var revised = new MemoryStream();
        var revisedResult = engine.RenderRecorded(saved, unused, revised, token);
        Assert.True(revisedResult.Render.Succeeded);
        var changed = Assert.IsType<PdfReproductionRecord>(revisedResult.Record);
        Assert.NotEqual(record.DataSha256, changed.DataSha256);
        Assert.Equal(record.TemplateSha256, changed.TemplateSha256);
        Assert.Equal(record.DocumentSha256, changed.DocumentSha256);
        Assert.Equal(baseline.ToArray(), revised.ToArray());

        resolver["swatch"] = [raw[0], raw[1], (byte)(raw[2] + 1)];
        Changed(saved, data, record, "REP002");
        resolver["swatch"] = raw;
        Assert.True(engine.Reproduce(saved, data, record, sink, token).Render.Succeeded);
        Assert.Equal(baseline.ToArray(), sink.ToArray());

        void Changed(PdfSavedTemplate template, PdfTemplateData inputs, PdfReproductionRecord expected, string id)
        {
            var result = engine.Reproduce(template, inputs, expected, sink, token);
            Assert.False(result.Render.Succeeded);
            Assert.Null(result.Record);
            Assert.Equal(id, Assert.Single(result.Render.Diagnostics).Id);
            Assert.Equal(0, sink.Length);
            Assert.Equal(0, sink.Position);
        }
    }

    private static (PdfSavedTemplate Template, PdfTemplateData Data, byte[] Pixels) Template(string culture)
    {
        var image = new byte[] { 180, 20, 30 };
        var definition = new PdfDocument("Template example", "en-GB", "report-font", [new(PdfPageSize.Letter,
            [new(new PdfHeading("heading", 1, "Placeholder"), new(20, 20, 420, 28)),
             new(new PdfParagraph("date", "Placeholder"), new(20, 55, 420, 20)),
             new(new PdfParagraph("price", "Placeholder"), new(20, 78, 420, 20)),
             new(new PdfTable("table", ["Month", "North"], []), new(20, 105, 420, 65)),
             new(new PdfImage("image", "placeholder", PdfImageFormat.RawRgb, "A red swatch.", Width: 1, Height: 1), new(20, 180, 90, 90)),
             new(ChartTests.Example(PdfChartKind.Bar, culture), new(20, 280, 420, 260)),
             new(new PdfSection("optional", [new(new PdfParagraph("extra", "Optional notes."), new(0, 0, 200, 20))]), new(20, 550, 420, 40))],
            ["heading", "date", "price", "table", "image", "chart", "optional"])]);
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("month", PdfTemplateType.Text)
            .Add("north", PdfTemplateType.Decimal).Add("south", PdfTemplateType.Decimal);
        var template = new PdfTemplate(definition,
            [new("title", PdfTemplateType.Text), new("date", PdfTemplateType.Date), new("price", PdfTemplateType.Decimal, Default: new PdfTemplateNumber(12.5m)),
             new("include", PdfTemplateType.Boolean, Default: new PdfTemplateFlag(false)), new("rows", PdfTemplateType.Rows, Fields: fields),
             new("picture", PdfTemplateType.Asset), new("unused", PdfTemplateType.Text, Required: false)],
            [new PdfBindText("heading", "title"), new PdfBindText("date", "date", "dd MMMM yyyy", "Date "),
             new PdfBindText("price", "price", "0.00", "Price "), new PdfBindCondition("optional", "include"),
             new PdfBindRows("table", "rows", [new("month"), new("north", "0.00")]), new PdfBindImage("image", "picture"),
             new PdfBindChart("chart", "rows", "month", ["north", "south"])], culture);
        var values = ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("title", new PdfTemplateText("Inventory"))
            .Add("date", new PdfTemplateDate(new DateOnly(2026, 9, 8)))
            .Add("rows", new PdfTemplateRows([Row("Jan", -2.5m, 0), Row("Feb", 1.5m, 4)]))
            .Add("picture", new PdfTemplateAsset(new PdfAssetHash("swatch", Hash(image))))
            .Add("unused", new PdfTemplateText("original"));
        return (new PdfSavedTemplate(template, new PdfRenderSettings()), new PdfTemplateData(values), image);

        static ImmutableDictionary<string, PdfTemplateValue> Row(string month, decimal north, decimal south)
            => ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("month", new PdfTemplateText(month))
                .Add("north", new PdfTemplateNumber(north)).Add("south", new PdfTemplateNumber(south));
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
