using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace PdfBuildEngine.Tests;

public sealed class ReleaseLocalizationTests
{
    [Theory]
    [InlineData(PdfVersion.Pdf17, "en-GB", "en-GB", "Category", "-2.5", "-1.25", "1.25", "2.5")]
    [InlineData(PdfVersion.Pdf20, "da-DK", "da-DK", "Kategori", "-2,5", "-1,25", "1,25", "2,5")]
    [InlineData(PdfVersion.Pdf17, "da-DK", "en-GB", "Category", "-2,5", "-1,25", "1,25", "2,5")]
    [InlineData(PdfVersion.Pdf20, "da-DK", "en-GB", "Category", "-2,5", "-1,25", "1,25", "2,5")]
    [InlineData(PdfVersion.Pdf17, "en-GB", "da-DK", "Kategori", "-2.5", "-1.25", "1.25", "2.5")]
    [InlineData(PdfVersion.Pdf20, "en-GB", "da-DK", "Kategori", "-2.5", "-1.25", "1.25", "2.5")]
    [InlineData(PdfVersion.Pdf17, "FR-fr", "en-GB", "Catégorie", "-2,5", "-1,25", "1,25", "2,5")]
    [InlineData(PdfVersion.Pdf20, "fr-FR", "en-GB", "Catégorie", "-2,5", "-1,25", "1,25", "2,5")]
    public void ChartGraduationsValuesAndTagsSurviveSavedDefinitionAndAmbientCulture(PdfVersion version,
        string culture, string language, string header, string minimum, string first, string last, string maximum)
    {
        var token = TestContext.Current.CancellationToken;
        var custom = culture.StartsWith("fr", StringComparison.OrdinalIgnoreCase);
        var chart = ChartTests.Example(PdfChartKind.Line, culture) with
        {
            AxisMinimum = -2.5,
            AxisMaximum = 2.5,
            Series = [new("Readings", [-1.25, 1.25])],
            CategoryHeading = custom ? header : null,
            CategoryHeadingLanguage = custom ? "fr-FR" : null,
        };
        var changed = chart with { CategoryHeading = "Sensor" };
        Assert.NotEqual(chart, changed);
        Assert.Equal(chart.CategoryHeadingLanguage, changed.CategoryHeadingLanguage);
        var document = Source(language, chart);
        var settings = new PdfRenderSettings(version);
        var archive = PdfArchive.SaveDocument(new(document, settings), cancellationToken: token);
        if (!custom)
            Assert.DoesNotContain("categoryHeading", Encoding.UTF8.GetString(archive), StringComparison.Ordinal);
        var restored = PdfArchive.LoadDocument(archive, cancellationToken: token);
        Assert.Equal(archive, PdfArchive.SaveDocument(restored, cancellationToken: token));
        var restoredChart = Assert.IsType<PdfChart>(restored.Document.Pages[0].Content[0].Block);
        Assert.Equal(chart.CategoryHeading, restoredChart.CategoryHeading);
        Assert.Equal(chart.CategoryHeadingLanguage, restoredChart.CategoryHeadingLanguage);

        var engine = new PdfEngine(settings.ToOptions(), new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        var recorded = UnderCulture("de-DE", () => engine.RenderRecorded(restored, output, token));
        Assert.True(recorded.Render.Succeeded, DiagnosticText(recorded.Render));
        using var replay = new MemoryStream();
        Assert.True(UnderCulture("en-US", () => engine.Reproduce(restored, recorded.Record!, replay, token)).Render.Succeeded);
        Assert.Equal(output.ToArray(), replay.ToArray());
        var pdf = new PdfInspector(output.ToArray());
        var marks = new List<(int Page, int Mark)>();
        TagInspector.Validate(pdf, marks);
        var extracted = CompositionTests.MarkedText(pdf);
        var logicalText = marks.Select(mark => extracted[mark]).Where(text => text.Length != 0).ToArray();
        Assert.Equal([minimum, first, "0", last, maximum], logicalText[2..7]);
        Assert.Contains(header, logicalText);
        Assert.Contains(first, logicalText.TakeLast(7));
        Assert.Contains(last, logicalText.TakeLast(7));
        var headingCell = Elements(pdf).First(element => Equals(element.GetValueOrDefault("S"), "/TH"));
        if (custom)
            Assert.Equal("fr-FR", Encoding.ASCII.GetString(Assert.IsType<byte[]>(headingCell["Lang"])));
        else
            Assert.False(headingCell.ContainsKey("Lang"));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void CustomBooleanLabelsRespectExplicitLanguageAndRecordActualFormatting(PdfVersion version)
    {
        var token = TestContext.Current.CancellationToken;
        var source = Source("en-GB", new PdfHeading("heading", 1, "Status"), new PdfParagraph("status", "Status"),
            new PdfParagraph("amount", "Amount"), new PdfParagraph("date", "Date"),
            new PdfTable("table", ["Custom", "Override", "Inherit"], []));
        var columns = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("ok", PdfTemplateType.Boolean)
            .Add("language", PdfTemplateType.Text);
        var template = new PdfTemplate(source,
            [new("ok", PdfTemplateType.Boolean), new("amount", PdfTemplateType.Decimal), new("date", PdfTemplateType.Date),
                new("rows", PdfTemplateType.Rows, Fields: columns)],
            [new PdfBindText("heading", "ok", Prefix: "Review: ", Suffix: " now"), new PdfBindText("status", "ok", Prefix: "Result: "),
                new PdfBindText("amount", "amount", "0.00"), new PdfBindText("date", "date", "dd MMMM yyyy"),
                new PdfBindRows("table", "rows", [new("ok"), new("ok") { Language = "fr-CA" },
                    new("ok") { LanguageField = "language" }])],
            "FR-fr")
        {
            BooleanLabels = new("Validé", "À revoir", "fr-FR"),
        };
        var values = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("ok", new PdfTemplateFlag(true)).Add("amount", new PdfTemplateNumber(-12.50m))
            .Add("date", new PdfTemplateDate(new DateOnly(2026, 3, 15)))
            .Add("rows", new PdfTemplateRows([ImmutableDictionary<string, PdfTemplateValue>.Empty
                .Add("ok", new PdfTemplateFlag(false)).Add("language", new PdfTemplateText(""))])));
        var saved = new PdfSavedTemplate(template, new PdfRenderSettings(version));
        var json = PdfArchive.SaveTemplate(saved, cancellationToken: token);
        saved = PdfArchive.LoadTemplate(json, cancellationToken: token);
        Assert.Equal(json, PdfArchive.SaveTemplate(saved, cancellationToken: token));
        var bound = UnderCulture("en-US", () => PdfTemplateBinder.Bind(saved.Template, values, cancellationToken: token));
        var entries = bound.Document.Pages[0].Content.Select(entry => entry.Block).ToArray();
        Assert.Equal("Review: Validé now", Assert.IsType<PdfHeading>(entries[0]).Text);
        Assert.Equal([new PdfRun("Result: "), new PdfRun("Validé", "fr-FR")], Assert.IsType<PdfParagraph>(entries[1]).Runs);
        Assert.Equal("-12,50", Assert.Single(Assert.IsType<PdfParagraph>(entries[2]).Runs).Text);
        Assert.Equal(new PdfRun("15 mars 2026", "fr-FR"), Assert.Single(Assert.IsType<PdfParagraph>(entries[3]).Runs));
        var table = Assert.IsType<PdfTable>(entries[4]);
        Assert.Equal(["À revoir", "À revoir", "À revoir"], table.Rows[0]);
        Assert.Equal([new PdfTableCellLanguage(1, 0, "fr-FR"), new(1, 1, "fr-CA")], table.CellLanguages);

        var fonts = new CompositionTests.CountingFont();
        var engine = new PdfEngine(assets: fonts);
        using var output = new MemoryStream();
        var accepted = UnderCulture("en-US", () => engine.RenderRecorded(saved, values, output, token));
        Assert.True(accepted.Render.Succeeded, DiagnosticText(accepted.Render));
        var expected = Assert.IsType<PdfReproductionRecord>(accepted.Record);
        Assert.Matches("^[0-9A-F]{64}$", expected.Runtime.Globalization);
        using (var expectedOtherCulture = new MemoryStream())
        {
            var other = engine.RenderRecorded(saved with { Template = saved.Template with { Culture = "en-GB" } },
                values, expectedOtherCulture, token);
            Assert.True(other.Render.Succeeded, DiagnosticText(other.Render));
            Assert.NotEqual(expected.Runtime.Globalization, other.Record!.Runtime.Globalization);
        }
        var currentReads = fonts.SyncCalls;
        using var unchanged = new MemoryStream();
        foreach (var rejected in new[]
        {
            engine.Reproduce(saved, values with { Values = values.Values.SetItem("amount", new PdfTemplateNumber(-12.51m)) },
                expected, unchanged, token),
            engine.Reproduce(saved with { Template = saved.Template with { Culture = "en-GB" } }, values, expected, unchanged, token),
            engine.Reproduce(saved, values, expected with { Runtime = expected.Runtime with { Globalization = new string('A', 64) } },
                unchanged, token),
        })
            Assert.Equal("REP001", Assert.Single(rejected.Render.Diagnostics).Id);
        Assert.Equal(currentReads, fonts.SyncCalls);
        Assert.Empty(unchanged.ToArray());
        Assert.True(UnderCulture("de-DE", () => engine.Reproduce(saved, values, expected, unchanged, token)).Render.Succeeded);
        Assert.Equal(output.ToArray(), unchanged.ToArray());
        var pdf = new PdfInspector(output.ToArray());
        var heading = Elements(pdf).First(element => Equals(element.GetValueOrDefault("S"), "/H1"));
        Assert.False(heading.ContainsKey("Lang"));
        var children = PdfInspector.Array(heading["K"]);
        Assert.Equal(3, children.Count);
        var label = PdfInspector.Dictionary(pdf.Resolve(children[1]));
        Assert.Equal("/Span", label["S"]);
        Assert.Equal("fr-FR", Encoding.ASCII.GetString(Assert.IsType<byte[]>(label["Lang"])));
        var text = CompositionTests.MarkedText(pdf);
        Assert.Equal(["Review: ", "Validé", " now"], children.Select((child, i) =>
        {
            var mark = i == 1 ? Assert.Single(PdfInspector.Array(label["K"])) : child;
            return text[(0, (int)PdfInspector.Number(PdfInspector.Dictionary(mark)["MCID"]))];
        }));
        var snapshot = PdfArchive.SaveDocument(new(bound.Document, saved.Settings), cancellationToken: token);
        using var standalone = new MemoryStream();
        var definition = PdfArchive.LoadDocument(snapshot, cancellationToken: token);
        Assert.True(new PdfEngine(saved.Settings.ToOptions(), fonts).Render(definition.Document, standalone, token).Succeeded);
        Assert.Equal(output.ToArray(), standalone.ToArray());
    }

    [Theory]
    [InlineData("")]
    [InlineData("en")]
    [InlineData("da_DK")]
    [InlineData("zz-ZZ")]
    public void MalformedNeutralAndUnavailableCulturesHaveStableDiagnostics(string culture)
    {
        var token = TestContext.Current.CancellationToken;
        var doc = Source("en-GB", ChartTests.Example(PdfChartKind.Line, culture));
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        Assert.Equal("CHT001", Assert.Single(engine.Render(doc, output, token).Diagnostics).Id);
        Assert.Empty(output.ToArray());
        var saved = new PdfSavedTemplate(new(doc, [], [], culture), new());
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty);
        Assert.Equal("TPL001", Assert.Single(engine.RenderRecorded(saved, data, output, token).Render.Diagnostics).Id);
        Assert.Empty(output.ToArray());
    }

    [Theory]
    [InlineData("en-GB", "no", null)]
    [InlineData("da-DK", "nej", "da-DK")]
    public void VersionOneTemplateWithoutBooleanLabelsUsesTheOriginalFormatting(string culture, string label, string? language)
    {
        var token = TestContext.Current.CancellationToken;
        var raw = $$$"""
            {"schemaVersion":1,"kind":"template","value":{
              "settings":{},
              "template":{"culture":"{{{culture}}}","document":{"title":"Original status","language":"en-GB",
                "font":"report-font","pages":[{"size":{"width":612,"height":792},"content":[
                  {"block":{"$kind":"paragraph","id":"status","runs":[{"text":"Pending"}]},
                   "box":{"x":36,"y":36,"width":200,"height":30}}]}]},
                "parameters":[{"name":"ok","type":"boolean"}],
                "bindings":[{"$kind":"text","element":"status","parameter":"ok"}]}
            }}
            """;
        var saved = PdfArchive.LoadTemplate(Encoding.UTF8.GetBytes(raw), cancellationToken: token);
        Assert.Null(saved.Template.BooleanLabels);
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("ok", new PdfTemplateFlag(false)));
        var result = PdfTemplateBinder.Bind(saved.Template, data, cancellationToken: token);
        var status = Assert.IsType<PdfParagraph>(Assert.Single(result.Document.Pages[0].Content).Block);
        Assert.Equal(new PdfRun(label, language), Assert.Single(status.Runs));
        using var output = new MemoryStream();
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        var rendered = engine.RenderRecorded(saved, data, output, token);
        Assert.True(rendered.Render.Succeeded, DiagnosticText(rendered.Render));
        Assert.Contains(label, CompositionTests.MarkedText(new PdfInspector(output.ToArray())).Values);
        Assert.NotEmpty(rendered.Record!.Runtime.Globalization);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, "en-GB", "da-DK", "ja", "nej")]
    [InlineData(PdfVersion.Pdf20, "en-GB", "da-DK", "ja", "nej")]
    [InlineData(PdfVersion.Pdf17, "da-DK", "en-GB", "yes", "no")]
    [InlineData(PdfVersion.Pdf20, "da-DK", "en-GB", "yes", "no")]
    public void LegacyLabelsKeepTheirLanguageInMixedLanguageHeadingsAndRows(
        PdfVersion version, string documentLanguage, string culture, string whenTrue, string whenFalse)
    {
        var token = TestContext.Current.CancellationToken;
        var document = Source(documentLanguage, new PdfHeading("status", 1, "Pending"),
            new PdfTable("table", ["Value", "Override"], []));
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("ok", PdfTemplateType.Boolean);
        var template = new PdfTemplate(document,
            [new("ok", PdfTemplateType.Boolean), new("rows", PdfTemplateType.Rows, Fields: fields)],
            [new PdfBindText("status", "ok", Prefix: "Status: "), new PdfBindRows("table", "rows",
                [new("ok"), new("ok") { Language = documentLanguage }])], culture);
        var values = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("ok", new PdfTemplateFlag(true)).Add("rows", new PdfTemplateRows(
                [ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("ok", new PdfTemplateFlag(false))])));
        var archive = PdfArchive.SaveTemplate(new(template, new PdfRenderSettings(version)), cancellationToken: token);
        var saved = PdfArchive.LoadTemplate(archive, cancellationToken: token);
        Assert.Null(saved.Template.BooleanLabels);
        var bound = PdfTemplateBinder.Bind(saved.Template, values, cancellationToken: token);
        var heading = Assert.IsType<PdfHeading>(bound.Document.Pages[0].Content[0].Block);
        Assert.Equal($"Status: {whenTrue}", heading.Text);
        var table = Assert.IsType<PdfTable>(bound.Document.Pages[0].Content[1].Block);
        Assert.Equal([whenFalse, whenFalse], table.Rows[0]);
        Assert.Equal([new PdfTableCellLanguage(1, 0, culture), new(1, 1, documentLanguage)], table.CellLanguages);

        using var output = new MemoryStream();
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        var rendered = engine.RenderRecorded(saved, values, output, token);
        Assert.True(rendered.Render.Succeeded, DiagnosticText(rendered.Render));
        var pdf = new PdfInspector(output.ToArray());
        var elements = Elements(pdf).ToArray();
        var headingTag = elements.Single(element => Equals(element.GetValueOrDefault("S"), "/H1"));
        Assert.False(headingTag.ContainsKey("Lang"));
        var children = PdfInspector.Array(headingTag["K"]);
        Assert.Equal(2, children.Count);
        var span = PdfInspector.Dictionary(pdf.Resolve(children[1]));
        Assert.Equal("/Span", span["S"]);
        Assert.Equal(culture, Encoding.ASCII.GetString(Assert.IsType<byte[]>(span["Lang"])));
        var cells = elements.Where(element => Equals(element.GetValueOrDefault("S"), "/TD")).ToArray();
        Assert.Equal(2, cells.Length);
        Assert.Equal(culture, Encoding.ASCII.GetString(Assert.IsType<byte[]>(cells[0]["Lang"])));
        Assert.Equal(documentLanguage, Encoding.ASCII.GetString(Assert.IsType<byte[]>(cells[1]["Lang"])));
    }

    [Fact]
    public void EditingBoundHeadingTextDropsThePriorTextFromSavedDefinitions()
    {
        var token = TestContext.Current.CancellationToken;
        var (saved, values) = HeadingTemplate(false);
        var bound = PdfTemplateBinder.Bind(saved.Template, values, cancellationToken: token).Document;
        var page = bound.Pages[0];
        var item = page.Content[0];
        var heading = Assert.IsType<PdfHeading>(item.Block);
        var changed = page with { Content = [item with { Block = heading with { Text = new string('X', heading.Text.Length) } }] };
        var output = PdfArchive.SaveDocument(new(bound with { Pages = [changed] }, saved.Settings), cancellationToken: token);
        var json = Encoding.UTF8.GetString(output);
        Assert.DoesNotContain("AA AA AA AA", json);
        Assert.DoesNotContain("boundLabelLanguage", json);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LanguageMetadataDoesNotChangeTheHeadingWidthRequirement(bool flow)
    {
        var token = TestContext.Current.CancellationToken;
        var (saved, values) = HeadingTemplate(flow);
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        foreach (var language in new string?[] { null, "da-DK" })
        {
            var labels = saved.Template.BooleanLabels! with { Language = language };
            using var output = new MemoryStream();
            var observed = engine.RenderRecorded(saved with { Template = saved.Template with { BooleanLabels = labels } },
                values, output, token);
            Assert.Equal("LAY005", Assert.Single(observed.Render.Diagnostics).Id);
            Assert.Empty(output.ToArray());
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, " ", 12.5)]
    [InlineData(PdfVersion.Pdf20, " ", 12.5)]
    [InlineData(PdfVersion.Pdf17, "\u030A", 40)]
    [InlineData(PdfVersion.Pdf20, "\u030A", 40)]
    public void LocalizedHeadingsKeepVisibleSpacesAndWholeGraphemes(PdfVersion version, string suffix, double width)
    {
        var token = TestContext.Current.CancellationToken;
        var heading = new PdfHeading("status", 1, "Status")
            { Style = new PdfStyle { FontSize = 10, LineSpacing = 1.25 } };
        var document = new PdfDocument("Localized status", "en-GB", "report-font",
            [new(PdfPageSize.Letter, [new(heading, new(36, 36, width, 12.5))])]);
        var template = new PdfTemplate(document, [new("ok", PdfTemplateType.Boolean)],
            [new PdfBindText("status", "ok", Suffix: suffix)], "da-DK");
        var values = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("ok", new PdfTemplateFlag(true)));
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont(TrueTypeFixture.Create(visibleSpace: true)));
        using var output = new MemoryStream();
        var result = engine.RenderRecorded(new(template, new PdfRenderSettings(version)), values, output, token);
        Assert.True(result.Render.Succeeded, DiagnosticText(result.Render));
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal("ja" + suffix, string.Concat(CompositionTests.MarkedText(pdf).Values));
        var language = Elements(pdf).Single(element => Equals(element.GetValueOrDefault("S"), "/Span"));
        Assert.Equal("da-DK", Encoding.ASCII.GetString(Assert.IsType<byte[]>(language["Lang"])));
        Assert.Single(pdf.Operations(0).Where(op => op.Name == "Tm").Select(op => op.Operands[5]).Distinct());
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, "", "A", "\u030A", "A\u030A")]
    [InlineData(PdfVersion.Pdf20, "", "A", "\u030A", "A\u030A")]
    [InlineData(PdfVersion.Pdf17, "A", "\u030AX", "", "X")]
    [InlineData(PdfVersion.Pdf20, "A", "\u030AX", "", "X")]
    public void BoundParagraphTagsKeepCombiningMarksWithTheirBase(
        PdfVersion version, string prefix, string label, string suffix, string taggedText)
    {
        var token = TestContext.Current.CancellationToken;
        var source = Source("en-GB", new PdfParagraph("status", "Status"));
        var template = new PdfTemplate(source, [new("ok", PdfTemplateType.Boolean)],
            [new PdfBindText("status", "ok", Prefix: prefix, Suffix: suffix)], "en-GB")
        {
            BooleanLabels = new(label, "no", "da-DK"),
        };
        var values = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("ok", new PdfTemplateFlag(true)));
        var engine = new PdfEngine(assets: new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        var result = engine.RenderRecorded(new(template, new PdfRenderSettings(version)), values, output, token);
        Assert.True(result.Render.Succeeded, DiagnosticText(result.Render));
        var pdf = new PdfInspector(output.ToArray());
        var text = CompositionTests.MarkedText(pdf);
        Assert.Equal(prefix + label + suffix, string.Concat(text.Values));
        var span = Elements(pdf).Single(element => Equals(element.GetValueOrDefault("S"), "/Span"));
        Assert.Equal("da-DK", Encoding.ASCII.GetString(Assert.IsType<byte[]>(span["Lang"])));
        var mark = PdfInspector.Dictionary(Assert.Single(PdfInspector.Array(span["K"])));
        Assert.Equal(taggedText, text[(0, (int)PdfInspector.Number(mark["MCID"]))]);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ExplicitLabelLanguageSurvivesChangingTheBoundDocumentLanguage(PdfVersion version)
    {
        var token = TestContext.Current.CancellationToken;
        var source = Source("en-GB", new PdfHeading("title", 1, "Status"), new PdfParagraph("status", "Status"),
            new PdfTable("table", ["Value"], []));
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("ok", PdfTemplateType.Boolean);
        var template = new PdfTemplate(source,
            [new("ok", PdfTemplateType.Boolean), new("rows", PdfTemplateType.Rows, Fields: fields)],
            [new PdfBindText("title", "ok"), new PdfBindText("status", "ok"),
                new PdfBindRows("table", "rows", [new("ok")])], "en-GB")
        {
            BooleanLabels = new("yes", "no", "en-GB"),
        };
        var values = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("ok", new PdfTemplateFlag(true)).Add("rows", new PdfTemplateRows(
                [ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("ok", new PdfTemplateFlag(false))])));
        var bound = PdfTemplateBinder.Bind(template, values, cancellationToken: token);
        var settings = new PdfRenderSettings(version);
        var archive = PdfArchive.SaveDocument(new(bound.Document, settings), cancellationToken: token);
        var saved = PdfArchive.LoadDocument(archive, cancellationToken: token);
        var engine = new PdfEngine(settings.ToOptions(), new CompositionTests.CountingFont());
        using var output = new MemoryStream();
        var rendered = engine.Render(saved.Document with { Language = "da-DK" }, output, token);
        Assert.True(rendered.Succeeded, DiagnosticText(rendered));
        var pdf = new PdfInspector(output.ToArray());
        var tags = Elements(pdf).Where(element => Equals(element.GetValueOrDefault("S"), "/Span") ||
            Equals(element.GetValueOrDefault("S"), "/TD")).ToArray();
        Assert.Equal(3, tags.Length);
        Assert.All(tags, tag => Assert.Equal("en-GB",
            Encoding.ASCII.GetString(Assert.IsType<byte[]>(tag["Lang"]))));
    }

    private static (PdfSavedTemplate Template, PdfTemplateData Values) HeadingTemplate(bool flow)
    {
        var heading = new PdfHeading("status", 1, "Status");
        var page = flow
            ? new PdfPage(new PdfPageSize(PdfLength.FromPoints(120), PdfLength.FromPoints(250)), [],
                Flow: new PdfPageFlow([heading], new PdfInsets(15)))
            : new PdfPage(PdfPageSize.Letter, [new(heading, new PdfBox(36, 36, 90, 150))]);
        var document = new PdfDocument("Original heading", "en-GB", "report-font", [page]);
        var template = new PdfTemplate(document, [new("ok", PdfTemplateType.Boolean)],
            [new PdfBindText("status", "ok")], "en-GB")
        {
            BooleanLabels = new("AA AA AA AA AA AA AA AA AA AA", "no", "da-DK"),
        };
        return (new(template, new()), new(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("ok", new PdfTemplateFlag(true))));
    }

    private static PdfDocument Source(string language, params PdfBlock[] blocks)
        => new("Release localization", language, "report-font",
            [new(PdfPageSize.Letter, [.. blocks.Select((block, index) =>
                new PdfPlacement(block, new(36, 36 + index * 64, 500, block is PdfChart ? 400 : block is PdfTable ? 100 : 52)))])]);

    private static IEnumerable<Dictionary<string, object>> Elements(PdfInspector pdf)
    {
        var root = PdfInspector.Dictionary(pdf.Resolve(pdf.Catalog["StructTreeRoot"]));
        return Visit(root);

        IEnumerable<Dictionary<string, object>> Visit(Dictionary<string, object> parent)
        {
            if (parent.GetValueOrDefault("K") is not List<object> children)
                yield break;
            foreach (var child in children.OfType<PdfInspector.Ref>())
            {
                var node = PdfInspector.Dictionary(pdf.Resolve(child));
                yield return node;
                foreach (var descendant in Visit(node))
                    yield return descendant;
            }
        }
    }

    private static T UnderCulture<T>(string name, Func<T> run)
    {
        var present = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
            return run();
        }
        finally
        {
            CultureInfo.CurrentCulture = present;
        }
    }

    private static string DiagnosticText(PdfRenderResult render) =>
        string.Join(", ", render.Diagnostics.Select(item => $"{item.Id} {item.Message}"));
}
