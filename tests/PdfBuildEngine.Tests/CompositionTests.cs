using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text;
using PdfBuildEngine.Samples;

namespace PdfBuildEngine.Tests;

public sealed class CompositionTests
{
    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public async Task FixedSampleUsesEquivalentPublicModelsAndOrderedSemantics(PdfVersion version)
    {
        var resolver = new CountingFont();
        var engine = new PdfEngine(new PdfEngineOptions(version, fallbackFonts: ["report-font"]), resolver);
        using var first = new MemoryStream();
        using var second = new MemoryStream();
        var token = TestContext.Current.CancellationToken;
        Assert.True(engine.Render(FixedDocument.Typed(), first, token).Succeeded);
        Assert.True((await engine.RenderAsync(FixedDocument.Fluent(), second, token)).Succeeded);
        Assert.Equal(1, resolver.SyncCalls);
        Assert.Equal(1, resolver.AsyncCalls);
        Assert.Equal(first.ToArray(), second.ToArray());
        AssertSample(version, new PdfInspector(first.ToArray()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MalformedLinkAssociationsFailTheIndependentInspector(bool missing)
    {
        var rootDocument = FixedDocument.Typed();
        var doc = rootDocument with { Pages = rootDocument.Pages.Add(new PdfPage(PdfPageSize.Letter, [])) };
        using var output = new MemoryStream();
        var engine = new PdfEngine(new PdfEngineOptions(PdfVersion.Pdf20), new CountingFont());
        Assert.True(engine.Render(doc, output, TestContext.Current.CancellationToken).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        var roles = TagInspector.Validate(pdf);
        Assert.Contains("/Link", roles);
        var annotations = PdfInspector.Array(pdf.Pages[0]["Annots"]);
        var annotation = PdfInspector.Dictionary(pdf.Resolve(annotations[0]));
        if (missing)
        {
            pdf.Pages[0]["Annots"] = annotations.Skip(1).ToList();
        }
        else
        {
            var pages = PdfInspector.Dictionary(pdf.Resolve(pdf.Catalog["Pages"]));
            annotation["P"] = PdfInspector.Array(pages["Kids"])[1];
        }
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(pdf));
    }

    [Theory]
    [InlineData("missing title", "TAG002")]
    [InlineData("invalid metadata language", "DEF009")]
    [InlineData("invalid run language", "DEF009")]
    [InlineData("missing figure alternative", "DEF005")]
    [InlineData("invalid heading", "DEF004")]
    [InlineData("reading order", "DEF006")]
    [InlineData("internal target", "DEF007")]
    [InlineData("external scheme", "DEF007")]
    [InlineData("malformed internationalized host", "DEF007")]
    [InlineData("credentials", "DEF007")]
    [InlineData("duplicate id", "DEF003")]
    [InlineData("unknown list numbering", "DEF010")]
    [InlineData("missing list label", "DEF010")]
    public async Task RejectedDefinitionsAgreeAcrossEntryPoints(string fault, string id)
    {
        var original = FixedDocument.Typed();
        var page = original.Pages[0];
        var broken = fault switch
        {
            "missing title" => original with { Title = "" },
            "invalid metadata language" => original with { Language = "da_DK" },
            "invalid run language" => Replace(3, new PdfParagraph("description", [new("Confidential", "en-a-aaa-a-bbb")])),
            "missing figure alternative" => Replace(5, ((PdfFigure)page.Content[5].Block) with { Alternative = " " }),
            "invalid heading" => Replace(2, new PdfHeading("heading", 7, "Inventory")),
            "reading order" => original with { Pages = [page with { ReadingOrder = page.ReadingOrder.SetItem(0, "site") }] },
            "internal target" => Replace(6, new PdfLink("top", "Back to heading", "missing")),
            "external scheme" => Replace(7, new PdfLink("site", "Inventory guidance", "http://example.com/private", true)),
            "malformed internationalized host" => Replace(7, new PdfLink("site", "Inventory guidance", "https://n\u0378a.test/", true)),
            "credentials" => Replace(7, new PdfLink("site", "Inventory guidance", "https://name:password@example.com", true)),
            "duplicate id" => Replace(2, new PdfHeading("table", 1, "Inventory")),
            "unknown list numbering" => Replace(4, ((PdfList)page.Content[4].Block) with { Numbering = (PdfListNumbering)99 }),
            "missing list label" => Replace(4, ((PdfList)page.Content[4].Block) with { Items = [new(" ", "Counted")] }),
            _ => throw new InvalidOperationException()
        };
        var token = TestContext.Current.CancellationToken;
        var engine = new PdfEngine(assets: new CountingFont());
        var diagnostics = engine.Validate(broken, token);
        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(id, diagnostic.Id);
        Assert.Equal(PdfDiagnosticSeverity.Error, diagnostic.Severity);
        Assert.NotNull(diagnostic.Path);
        Assert.DoesNotContain("Confidential", diagnostic.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("example.com/private", diagnostic.ToString(), StringComparison.Ordinal);
        using var output = new MemoryStream();
        var sync = engine.Render(broken, output, token);
        var asyncResult = await engine.RenderAsync(broken, output, token);
        Assert.False(sync.Succeeded);
        Assert.False(asyncResult.Succeeded);
        Assert.Equal(diagnostics.ToArray(), sync.Diagnostics.ToArray());
        Assert.Equal(diagnostics.ToArray(), asyncResult.Diagnostics.ToArray());
        Assert.Equal(0, output.Length);
        Assert.Equal(0, output.Position);
        Assert.True(engine.Render(original, output, token).Succeeded);

        PdfDocument Replace(int index, PdfBlock block) => original with
        {
            Pages = [page with { Content = page.Content.SetItem(index, page.Content[index] with { Block = block }) }]
        };
    }

    [Fact]
    public async Task BuildersSnapshotCollectionsAndEngineRendersConcurrently()
    {
        PdfDocumentBuilder? builder = null;
        PdfPageBuilder? pageBuilder = null;
        string[] order = ["text"];
        var doc = PdfDocument.Create("Immutable", "da-DK", "report-font", value =>
        {
            builder = value;
            value.Page(PdfPageSize.A4, page =>
            {
                pageBuilder = page;
                page.Place(new PdfParagraph("text", "Åbent"), new(35, 35, 200, 20)).ReadingOrder(order);
            });
        });
        order[0] = "changed";
        builder!.Page(PdfPageSize.Letter, _ => { });
        pageBuilder!.Place(new PdfHeading("more", 1, "More"), new(35, 60, 200, 25));
        Assert.Single(doc.Pages);
        var page = Assert.Single(doc.Pages);
        Assert.Single(page.Content);
        Assert.Equal("text", Assert.Single(page.ReadingOrder));

        var token = TestContext.Current.CancellationToken;
        var resolver = new CountingFont();
        var engine = new PdfEngine(assets: resolver);
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(index => Task.Run(async () =>
        {
            using var destination = new MemoryStream();
            var result = index % 2 == 0
                ? engine.Render(doc, destination, token)
                : await engine.RenderAsync(doc, destination, token);
            Assert.True(result.Succeeded);
            return destination.ToArray();
        }, token)));
        Assert.All(results, item => Assert.Equal(results[0], item));
        Assert.Equal(6, resolver.AsyncCalls);
        Assert.Equal(6, resolver.SyncCalls);
    }

    [Theory]
    [InlineData("en-GB-oed")]
    [InlineData("de-CH-1901")]
    [InlineData("zh-Hant-TW")]
    [InlineData("sl-rozaj-biske")]
    [InlineData("en-GB-u-ca-gregory-x-private")]
    [InlineData("x-vendor")]
    public void WellFormedLanguagesArePreserved(string language)
    {
        using var output = new MemoryStream();
        var doc = FixedDocument.Typed() with { Language = language };
        Assert.True(new PdfEngine(assets: new CountingFont()).Render(doc, output, TestContext.Current.CancellationToken).Succeeded);
        Assert.Equal(language, Text(new PdfInspector(output.ToArray()).Catalog["Lang"]));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void CrossPageDestinationsAndReorderedLinksUseTheLogicalTree(PdfVersion version)
    {
        var definition = PdfDocument.Create("Navigation", "en-GB", "report-font", doc => doc
            .Page(PdfPageSize.Letter, page => page
                .Place(new PdfLink("online", "Online", "https://münich.example/æ ø?q=å#æ", true), new(25, 25, 100, 20))
                .Place(new PdfLink("jump", "Continue", "target"), new(25, 50, 100, 20))
                .ReadingOrder("jump", "online"))
            .Page(PdfPageSize.A4.Rotate(), page => page
                .Place(new PdfHeading("target", 1, "Destination"), new(40, 40, 150, 25))));
        using var output = new MemoryStream();
        var engine = new PdfEngine(new PdfEngineOptions(version), new CountingFont());
        Assert.True(engine.Render(definition, output, TestContext.Current.CancellationToken).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        var order = new List<(int Page, int Mark)>();
        Assert.Equal(["/Document", "/P", "/Link", "/P", "/Link", "/H1"], TagInspector.Validate(pdf, order));
        Assert.Equal([(0, 1), (0, 0), (1, 0)], order);
        var refs = PdfInspector.Array(pdf.Pages[0]["Annots"]);
        var tree = Element(pdf, pdf.Catalog["StructTreeRoot"]);
        var top = Element(pdf, Assert.Single(PdfInspector.Array(tree["K"])));
        var blocks = PdfInspector.Array(top["K"]);
        Assert.Equal(new[] { refs[1], refs[0] }, blocks.Take(2).Select(block =>
        {
            var paragraph = Element(pdf, block);
            var link = Element(pdf, Assert.Single(PdfInspector.Array(paragraph["K"])));
            return PdfInspector.Array(link["K"]).Select(PdfInspector.Dictionary)
                .Single(item => item["Type"] is "/OBJR")["Obj"];
        }));
        var externalAction = PdfInspector.Dictionary(Element(pdf, refs[0])["A"]);
        Assert.Equal("https://xn--mnich-kva.example/%C3%A6%20%C3%B8?q=%C3%A5#%C3%A6", Text(externalAction["URI"]));
        var internalAction = PdfInspector.Dictionary(Element(pdf, refs[1])["A"]);
        var dest = PdfInspector.Array(internalAction["D"]);
        var pages = PdfInspector.Array(Element(pdf, pdf.Catalog["Pages"])["Kids"]);
        Assert.Equal(pages[1], dest[0]);
        Assert.Equal([40, 555.275591, 0], dest.Skip(2).Select(PdfInspector.Number));
        if (version == PdfVersion.Pdf20)
        {
            Assert.Equal(blocks[2], PdfInspector.Array(internalAction["SD"])[0]);
        }
    }

    [Fact]
    public void Pdf17HeadingSequenceFollowsNestedReadingOrder()
    {
        var section = new PdfSection("sc",
            [new(new PdfHeading("h3", 3, "Third"), new(5, 30, 220, 25)),
             new(new PdfHeading("h2", 2, "Second"), new(5, 0, 220, 25))],
            ["h2", "h3"]);
        var definition = new PdfDocument("Heading sequence", "en", "report-font",
            [new(PdfPageSize.Letter, [new(new PdfHeading("h1", 1, "First"), new(25, 25, 220, 30)),
                new(section, new(25, 60, 245, 75))])]);
        var token = TestContext.Current.CancellationToken;
        using var output = new MemoryStream();
        var engine = new PdfEngine(new PdfEngineOptions(PdfVersion.Pdf17), new CountingFont());
        var firstPage = definition.Pages[0];
        var bad = definition with
        {
            Pages = [firstPage with { Content = firstPage.Content.SetItem(1,
                firstPage.Content[1] with { Block = section with { ReadingOrder = ["h3", "h2"] } }) }]
        };
        Assert.Equal("DEF004", Assert.Single(engine.Render(bad, output, token).Diagnostics).Id);
        Assert.Equal(0, output.Length);
        Assert.True(engine.Render(definition, output, token).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal(["/Document", "/H1", "/Sect", "/H2", "/H3"], TagInspector.Validate(pdf));
        using var pdf20 = new MemoryStream();
        Assert.True(new PdfEngine(new PdfEngineOptions(PdfVersion.Pdf20), new CountingFont()).Render(bad, pdf20, token).Succeeded);
        Assert.Equal(["/Document", "/H1", "/Sect", "/H3", "/H2"], TagInspector.Validate(new PdfInspector(pdf20.ToArray())));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void EmitsLabeledPagesNestedBookmarksAndMultilineLinkQuads(PdfVersion version)
    {
        var source = PdfDocument.Create("Viewer navigation", "en-GB", "report-font", doc => doc
            .Page(PdfPageSize.Letter, page => page.Label("Cover")
                .Place(new PdfHeading("chapter", 1, "Chapter"), new PdfBox(30, 20, 180, 38))
                .Place(new PdfLink("jump", "A\nBBBB", "section"), new PdfBox(30, 70, 135, 70)))
            .Page(PdfPageSize.Letter, page => page
                .Place(new PdfHeading("section", 2, "Section"), new PdfBox(30, 20, 180, 38))));
        var token = TestContext.Current.CancellationToken;
        var saved = PdfArchive.SaveDocument(new PdfSavedDocument(source, new PdfRenderSettings(version)), cancellationToken: token);
        var loaded = PdfArchive.LoadDocument(saved, cancellationToken: token).Document;
        Assert.Equal("Cover", loaded.Pages[0].Label);
        Assert.Null(loaded.Pages[1].Label);
        using var output = new MemoryStream();
        Assert.True(new PdfEngine(new PdfEngineOptions(version), new CountingFont()).Render(loaded, output, token).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        var labels = PdfInspector.Array(PdfInspector.Dictionary(pdf.Catalog["PageLabels"])["Nums"]);
        Assert.Equal(0, PdfInspector.Number(labels[0]));
        Assert.Equal("Cover", Text(PdfInspector.Dictionary(labels[1])["P"]));
        Assert.Equal(1, PdfInspector.Number(labels[2]));
        Assert.Equal(2, PdfInspector.Number(PdfInspector.Dictionary(labels[3])["St"]));
        var root = Element(pdf, pdf.Catalog["Outlines"]);
        var chapter = Element(pdf, root["First"]);
        var section = Element(pdf, chapter["First"]);
        var pages = PdfInspector.Array(Element(pdf, pdf.Catalog["Pages"])["Kids"]);
        Assert.Equal(2, PdfInspector.Number(root["Count"]));
        Assert.Equal("Chapter", Text(chapter["Title"]));
        Assert.Equal("Section", Text(section["Title"]));
        Assert.Equal(pages[1], PdfInspector.Array(section["Dest"])[0]);
        var link = Element(pdf, Assert.Single(PdfInspector.Array(pdf.Pages[0]["Annots"])));
        Assert.Equal([30, 697, 50, 722], PdfInspector.Array(link["Rect"]).Select(PdfInspector.Number));
        Assert.Equal([30, 709.5, 36, 709.5, 36, 722, 30, 722, 30, 697, 50, 697, 50, 709.5, 30, 709.5],
            PdfInspector.Array(link["QuadPoints"]).Select(PdfInspector.Number));
        Assert.Equal(["/Document", "/H1", "/P", "/Link", "/H2"], TagInspector.Validate(pdf));
    }

    [Fact]
    public void LanguageChangeKeepsSameFontPairKerningAndLanguageTag()
    {
        var block = new PdfParagraph("text", [new("A"), new("V", "da-DK")]);
        var page = new PdfPage(PdfPageSize.Letter, [new(block, new(20, 20, 11, 20))]);
        var source = new PdfDocument("Kerning across a language boundary", "en", "report-font", [page]);
        var engine = new PdfEngine(assets: new CountingFont());
        using var output = new MemoryStream();
        Assert.True(engine.Render(source, output, TestContext.Current.CancellationToken).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal([20, 25.2], pdf.Operations(0).Where(op => op.Name == "Tm").Select(op => PdfInspector.Number(op.Operands[4])));
        Assert.Equal(["/Document", "/P", "/Span"], TagInspector.Validate(pdf));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf20, false)]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, true)]
    public void LinkHitAreaIncludesOutlineOverhangAndStopsAtPageEdge(PdfVersion version, bool zeroAdvance)
    {
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1 };
        var page = new PdfPage(PdfPageSize.Letter, [
            new(new PdfLink("link", "A", "target") { Style = style }, new(50, 50, 20, 10)),
            new(new PdfParagraph("target", "A"), new(100, 50, 20, 25)),
            new(new PdfLink("edge", "A", "target") { Style = style }, new(0, 782, 20, 10))
        ]);
        var resolver = new ImageTests.ImageAssets(new Dictionary<string, byte[]>
            { ["overhang"] = TrueTypeFixture.Create(overhang: true, zeroAdvance: zeroAdvance) });
        var engine = new PdfEngine(new PdfEngineOptions(version), resolver);
        using var output = new MemoryStream();
        Assert.True(engine.Render(new PdfDocument("Link ink", "en", "overhang", [page]), output,
            TestContext.Current.CancellationToken).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        var rectangles = PdfInspector.Array(pdf.Pages[0]["Annots"]).Select(reference => Element(pdf, reference)["Rect"])
            .Select(rect => PdfInspector.Array(rect).Select(PdfInspector.Number).ToArray()).ToArray();
        Assert.Equal([49, 730.1, 57, zeroAdvance ? 739.1 : 742], rectangles[0]);
        Assert.Equal([0, 0, 7, zeroAdvance ? 7.1 : 10], rectangles[1]);
    }

    [Fact]
    public void LinkUsesLeftBearingAndRejectsAnOutlineEntirelyOutsideThePage()
    {
        var font = TrueTypeFixture.Create(overhang: true, zeroAdvance: true, leftBearing: 20);
        var resolver = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["offset"] = font });
        var engine = new PdfEngine(assets: resolver);
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, Alignment = PdfTextAlignment.Right };
        var link = new PdfLink("link", "A", "target") { Style = style };
        var text = new PdfPlacement(new PdfParagraph("target", "A"), new(100, 50, 20, 25));
        var source = new PdfDocument("Bearing displacement", "en", "offset",
            [new(PdfPageSize.Letter, [new(link, new(50, 50, 20, 10)), text])]);
        using var first = new MemoryStream();
        var token = TestContext.Current.CancellationToken;
        Assert.True(engine.Render(source, first, token).Succeeded);
        var pdf = new PdfInspector(first.ToArray());
        var annotation = Element(pdf, Assert.Single(PdfInspector.Array(pdf.Pages[0]["Annots"])));
        Assert.Equal([70.2, 730.1, 78.2, 739.1], PdfInspector.Array(annotation["Rect"]).Select(PdfInspector.Number));
        using var offPage = new MemoryStream();
        var moved = source with { Pages = [new(PdfPageSize.Letter, [new(link, new(580, 50, 32, 10)), text])] };
        Assert.Equal("DEF007", Assert.Single(engine.Render(moved, offPage, token).Diagnostics).Id);
        Assert.Equal(0, offPage.Length);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf20, false)]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, true)]
    public void LinkRequiresInPageInkOrUnderline(PdfVersion version, bool zeroAdvance)
    {
        var font = TrueTypeFixture.Create(zeroAdvance: zeroAdvance, raisedA: true);
        var resolver = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["raised"] = font });
        var engine = new PdfEngine(new PdfEngineOptions(version), resolver);
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1 };
        var link = new PdfLink("link", "A", "target") { Style = style };
        var target = new PdfPlacement(new PdfParagraph("target", "V"), new(100, 50, 20, 25));
        var page = new PdfPage(PdfPageSize.Letter, [new(link, new(20, 0, 40, 10)), target]);
        var doc = new PdfDocument("Off-page link ink", "en", "raised", [page]);
        var token = TestContext.Current.CancellationToken;
        using var rejected = new MemoryStream();
        Assert.Equal("DEF007", Assert.Single(engine.Render(doc, rejected, token).Diagnostics).Id);
        Assert.Equal(0, rejected.Length);

        var twoLines = page with { Content = [new(link with { Text = "A\nV" }, new(20, 0, 40, 20)), target] };
        using var visible = new MemoryStream();
        Assert.True(engine.Render(doc with { Pages = [twoLines] }, visible, token).Succeeded);
        var pdf = new PdfInspector(visible.ToArray());
        var annotation = Element(pdf, Assert.Single(PdfInspector.Array(pdf.Pages[0]["Annots"])));
        Assert.Equal([20, 772, 25.5, 782], PdfInspector.Array(annotation["Rect"]).Select(PdfInspector.Number));
        Assert.False(annotation.ContainsKey("QuadPoints"));

        if (zeroAdvance)
            return;
        var underlined = link with { Style = style with { LineSpacing = 1.25 } };
        using var underline = new MemoryStream();
        var underlinePage = page with { Content = [new(underlined, new(20, 0, 40, 12.5)), target] };
        Assert.True(engine.Render(doc with { Pages = [underlinePage] }, underline, token).Succeeded);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void LinkUnderlineMustIntersectTheEmittedPage(PdfVersion version)
    {
        var font = TrueTypeFixture.Create(raisedA: true, aAdvance: 50);
        var resolver = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["raised"] = font });
        var engine = new PdfEngine(new PdfEngineOptions(version), resolver);
        var size = new PdfPageSize(PdfLength.FromPoints(1.00000049), PdfLength.FromPoints(1));
        var style = new PdfStyle { FontSize = 0.0000102, LineSpacing = 1.25 };
        var link = new PdfLink("link", "A", "https://example.org/", IsExternal: true) { Style = style };
        var page = new PdfPage(size, [new(link, new(0.99999998, 0, 0.00000051, 0.000013))]);
        var doc = new PdfDocument("Fractional page edge", "en", "raised", [page]);
        using var output = new MemoryStream();
        Assert.Equal("DEF007", Assert.Single(engine.Render(doc, output, TestContext.Current.CancellationToken).Diagnostics).Id);
        Assert.Equal(0, output.Length);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf20, false)]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, true)]
    public void LinkOutlineMustReachThePageAtAClippedCorner(PdfVersion version, bool zeroAdvance)
    {
        var font = TrueTypeFixture.Create(raisedA: true, leftBearing: -500, zeroAdvance: zeroAdvance);
        var resolver = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["raised"] = font });
        var engine = new PdfEngine(new PdfEngineOptions(version), resolver);
        var side = PdfLength.FromPoints(20);
        var size = new PdfPageSize(side, side);
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1 };
        var link = new PdfLink("link", "A", "https://example.org/", IsExternal: true) { Style = style };
        var page = new PdfPage(size, [new(link, new(0, 0.7, 12, 10))]);
        var doc = new PdfDocument("Clipped corner link", "en", "raised", [page]);
        var token = TestContext.Current.CancellationToken;
        using var outside = new MemoryStream();
        Assert.Equal("DEF007", Assert.Single(engine.Render(doc, outside, token).Diagnostics).Id);
        Assert.Equal(0, outside.Length);

        using var inside = new MemoryStream();
        var moved = page with { Content = [new(link, new(0, 3, 12, 10))] };
        Assert.True(engine.Render(doc with { Pages = [moved] }, inside, token).Succeeded);
        var pdf = new PdfInspector(inside.ToArray());
        Assert.Single(PdfInspector.Array(pdf.Pages[0]["Annots"]));

        var compoundFont = TrueTypeFixture.Create(raisedA: true, leftBearing: -500, zeroAdvance: zeroAdvance, wrapA: true);
        var compoundAssets = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["raised"] = compoundFont });
        var compound = new PdfEngine(new PdfEngineOptions(version), compoundAssets);
        using var rejectedCompound = new MemoryStream();
        Assert.Equal("DEF007", Assert.Single(compound.Render(doc, rejectedCompound, token).Diagnostics).Id);
        Assert.Equal(0, rejectedCompound.Length);
        using var movedCompound = new MemoryStream();
        Assert.True(compound.Render(doc with { Pages = [moved] }, movedCompound, token).Succeeded);
        Assert.Single(PdfInspector.Array(new PdfInspector(movedCompound.ToArray()).Pages[0]["Annots"]));

        var tangentFont = TrueTypeFixture.Create(raisedA: true, leftBearing: -420, zeroAdvance: zeroAdvance);
        var tangentAssets = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["raised"] = tangentFont });
        var tangentEngine = new PdfEngine(new PdfEngineOptions(version), tangentAssets);
        var tangent = page with { Content = [new(link, new(0, 2, 12, 10))] };
        using var touches = new MemoryStream();
        Assert.Equal("DEF007", Assert.Single(tangentEngine.Render(doc with { Pages = [tangent] }, touches, token).Diagnostics).Id);
        Assert.Equal(0, touches.Length);

        var curvedFont = TrueTypeFixture.Create(raisedA: true, leftBearing: -500, zeroAdvance: zeroAdvance, curvedA: true);
        var curvedAssets = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["raised"] = curvedFont });
        var curvedEngine = new PdfEngine(new PdfEngineOptions(version), curvedAssets);
        using var missesWithCurve = new MemoryStream();
        Assert.Equal("DEF007", Assert.Single(curvedEngine.Render(doc with { Pages = [moved] }, missesWithCurve, token).Diagnostics).Id);
        Assert.Equal(0, missesWithCurve.Length);
        var visibleCurve = page with { Content = [new(link, new(2, 9, 12, 10))] };
        using var meetsWithCurve = new MemoryStream();
        Assert.True(curvedEngine.Render(doc with { Pages = [visibleCurve] }, meetsWithCurve, token).Succeeded);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf20, false)]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, true)]
    public void LinkOutlineCanEncloseThePageAcrossAHorizontalCurveEndpoint(PdfVersion version, bool zeroAdvance)
    {
        var font = TrueTypeFixture.Create(leftBearing: -2000, zeroAdvance: zeroAdvance, enclosingA: true);
        var resolver = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["enclosing"] = font });
        var engine = new PdfEngine(new PdfEngineOptions(version), resolver);
        var side = PdfLength.FromPoints(20);
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1 };
        var link = new PdfLink("link", "A", "https://example.org/", IsExternal: true) { Style = style };
        var page = new PdfPage(new PdfPageSize(side, side), [new(link, new(0, 0, 12, 10))]);
        var doc = new PdfDocument("Enclosing outline link", "en", "enclosing", [page]);
        using var output = new MemoryStream();
        Assert.True(engine.Render(doc, output, TestContext.Current.CancellationToken).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        var annotation = Element(pdf, Assert.Single(PdfInspector.Array(pdf.Pages[0]["Annots"])));
        Assert.Equal([0, 0, 20, 20], PdfInspector.Array(annotation["Rect"]).Select(PdfInspector.Number));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf20, false)]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, true)]
    public void RetracedGlyphEdgeCannotSupplyAnInvisibleLinkHitArea(PdfVersion version, bool zeroAdvance)
    {
        var side = PdfLength.FromPoints(20);
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1 };
        var link = new PdfLink("link", "A", "https://example.org/", IsExternal: true) { Style = style };
        var page = new PdfPage(new PdfPageSize(side, side), [new(link, new(0, 5, 12, 10))]);
        var doc = new PdfDocument("Retraced outline edge", "en", "retraced", [page]);
        var token = TestContext.Current.CancellationToken;
        var moved = page with { Content = [new(link, new(3, 7, 12, 10))] };
        TrueTypeFixture.RetracePath[] paths = [TrueTypeFixture.RetracePath.Straight,
            TrueTypeFixture.RetracePath.SplitStraight, TrueTypeFixture.RetracePath.SplitQuadratic];
        foreach (var path in paths)
        {
            var font = TrueTypeFixture.Create(leftBearing: -300, zeroAdvance: zeroAdvance, retrace: path);
            var resolver = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["retraced"] = font });
            var engine = new PdfEngine(new PdfEngineOptions(version), resolver);
            using var outside = new MemoryStream();
            Assert.Equal("DEF007", Assert.Single(engine.Render(doc, outside, token).Diagnostics).Id);
            Assert.Equal(0, outside.Length);

            using var inside = new MemoryStream();
            Assert.True(engine.Render(doc with { Pages = [moved] }, inside, token).Succeeded);
        }
    }

    [Fact]
    public void LinkIncludesVisibleInkFromTheLeadingSpaceGlyph()
    {
        var font = TrueTypeFixture.Create(overhang: true, visibleSpace: true);
        var resolver = new ImageTests.ImageAssets(new Dictionary<string, byte[]> { ["ink-space"] = font });
        var engine = new PdfEngine(assets: resolver);
        var link = new PdfLink("link", " A", "target") { Style = new PdfStyle { FontSize = 10, LineSpacing = 1 } };
        var doc = new PdfDocument("Visible space", "en", "ink-space", [new(PdfPageSize.Letter,
            [new(link, new(50, 50, 20, 10)), new(new PdfParagraph("target", "A"), new(100, 50, 20, 25))])]);
        using var output = new MemoryStream();
        Assert.True(engine.Render(doc, output, TestContext.Current.CancellationToken).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        var annotation = Element(pdf, Assert.Single(PdfInspector.Array(pdf.Pages[0]["Annots"])));
        Assert.Equal([49.28, 730.1, 59.5, 742], PdfInspector.Array(annotation["Rect"]).Select(PdfInspector.Number));
    }

    [Fact]
    public void EquivalentRunsKeepKerningAndBoundEmptyRunCount()
    {
        var box = new PdfBox(20, 20, 11, 20);
        var page = new PdfPage(PdfPageSize.Letter, [new(new PdfParagraph("text", "AV"), box)]);
        var original = new PdfDocument("Kerning", "en", "report-font", [page]);
        var engine = new PdfEngine(new PdfEngineOptions(limits: new() { MaxOperations = 4 }), new CountingFont());
        using var joined = new MemoryStream();
        using var split = new MemoryStream();
        var token = TestContext.Current.CancellationToken;
        var excessive = Make(Enumerable.Repeat(new PdfRun(""), 5).ToImmutableArray());
        Assert.Equal("DEF008", Assert.Single(engine.Render(excessive, split, token).Diagnostics).Id);
        Assert.Equal(0, split.Length);
        var body = new string('A', 2 * 1024 * 1024);
        var both = Make([new(body), new(body, "en")]);
        var one = Make([new(string.Concat(body, body))]);
        var allocationStart = GC.GetAllocatedBytesForCurrentThread();
        var rejected = engine.Render(both, split, token);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - allocationStart, 0, 512 * 1024);
        Assert.Equal("TXT005", Assert.Single(rejected.Diagnostics).Id);
        Assert.Equal(rejected.Diagnostics.ToArray(), engine.Render(one, split, token).Diagnostics.ToArray());
        Assert.Equal(0, split.Length);
        Assert.True(engine.Render(original, joined, token).Succeeded);
        Assert.True(engine.Render(Make([new("A", "en"), new(""), new("V")]), split, token).Succeeded);
        Assert.Equal(joined.ToArray(), split.ToArray());

        PdfDocument Make(ImmutableArray<PdfRun> runs) => original with
        {
            Pages = [page with { Content = [new(new PdfParagraph("text", runs), box)] }]
        };
    }

    [Fact]
    public void LongFigureAlternativesRespectTheEncodedOutputBudget()
    {
        var source = FixedDocument.Typed();
        var originalPage = source.Pages[0];
        var placement = originalPage.Content[5];
        var figure = (PdfFigure)placement.Block;
        var engine = new PdfEngine(new PdfEngineOptions(limits: new() { MaxPdfBytes = 32 * 1024 }), new CountingFont());
        var token = TestContext.Current.CancellationToken;
        var alternate = new string('æ', 6_000) + "📄";
        using var warmup = new MemoryStream();
        Assert.True(engine.Render(Make(alternate), warmup, token).Succeeded);
        var pdf = new PdfInspector(warmup.ToArray());
        var root = Element(pdf, pdf.Catalog["StructTreeRoot"]);
        var document = Element(pdf, Assert.Single(PdfInspector.Array(root["K"])));
        Assert.Equal(alternate, Text(Element(pdf, Assert.Single(PdfInspector.Array(document["K"])))["Alt"]));
        var oversized = Make(new string('æ', 2_000_000));
        using var output = new MemoryStream();
        var before = GC.GetAllocatedBytesForCurrentThread();
        var rejected = engine.Render(oversized, output, token);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal("PDF001", Assert.Single(rejected.Diagnostics).Id);
        Assert.Equal(0, output.Length);
        Assert.InRange(allocated, 0, 512 * 1024);
        var malformed = engine.Render(Make(new string((char)0xd800, 1)), output, token);
        Assert.Equal("PDF003", Assert.Single(malformed.Diagnostics).Id);
        Assert.Equal(0, output.Length);
        Assert.True(engine.Render(Make(alternate), output, token).Succeeded);

        PdfDocument Make(string text) => source with
        {
            Pages = [originalPage with { Content = [placement with { Block = figure with { Alternative = text } }],
                ReadingOrder = default }]
        };
    }

    internal static void AssertSample(PdfVersion version, PdfInspector pdf)
    {
        var order = new List<(int Page, int Mark)>();
        Assert.Equal(["/Document", "/H1", "/P", "/Span", "/L", "/LI", "/Lbl", "/LBody", "/P",
            "/LI", "/Lbl", "/LBody", "/P", "/Table", "/TR", "/TH", "/TH", "/TR", "/TD", "/TD",
            "/TR", "/TD", "/TD", "/Figure", "/Caption", "/P", "/Link", "/P", "/Link"],
            TagInspector.Validate(pdf, order));
        var snippets = MarkedText(pdf);
        Assert.Equal("Product", snippets[(0, 0)]);
        Assert.Equal(["Inventory", "Status: ", "På lager", ". Updated.", "1.", "Counted", "2.", "Filed",
            "Product", "Count", "Paper", "12", "Karton", "8", "", "Confirmation marker", "Back to heading", "Inventory guidance"],
            order.Select(mark => snippets[mark]));
        var tree = Element(pdf, pdf.Catalog["StructTreeRoot"]);
        var top = Element(pdf, Assert.Single(PdfInspector.Array(tree["K"])));
        var blocks = PdfInspector.Array(top["K"]);
        var paragraph = Element(pdf, blocks[1]);
        var span = Element(pdf, PdfInspector.Array(paragraph["K"])[1]);
        Assert.Equal("da-DK", Text(span["Lang"]));
        var list = Element(pdf, blocks[2]);
        var listAttributes = PdfInspector.Dictionary(list["A"]);
        Assert.Equal("/List", listAttributes["O"]);
        Assert.Equal("/Decimal", listAttributes["ListNumbering"]);
        var figure = Element(pdf, blocks[4]);
        Assert.Equal("Triangle marking the confirmed count.", Text(figure["Alt"]));
        var page = Assert.Single(pdf.Pages);
        var annotationRefs = PdfInspector.Array(page["Annots"]);
        Assert.Equal(2, annotationRefs.Count);
        var internalLink = Element(pdf, annotationRefs[0]);
        var action = PdfInspector.Dictionary(internalLink["A"]);
        Assert.Equal("/GoTo", action["S"]);
        Assert.Equal([36, 563.389763, 106, 575.889764], PdfInspector.Array(internalLink["Rect"]).Select(PdfInspector.Number));
        var destination = PdfInspector.Array(action["D"]);
        Assert.Equal(internalLink["P"], destination[0]);
        Assert.Equal("/XYZ", destination[1]);
        Assert.Equal([36, 805.889764, 0], destination.Skip(2).Select(PdfInspector.Number));
        if (version == PdfVersion.Pdf20)
        {
            var structural = PdfInspector.Array(action["SD"]);
            Assert.Equal(blocks[0], structural[0]);
            Assert.Equal(destination.Skip(1), structural.Skip(1));
        }
        else
        {
            Assert.False(action.ContainsKey("SD"));
        }
        var external = PdfInspector.Dictionary(Element(pdf, annotationRefs[1])["A"]);
        Assert.Equal("/URI", external["S"]);
        Assert.Equal("https://example.com/report", Text(external["URI"]));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void PublicPathTransformsAndClipsSurviveTheSavedDocument(PdfVersion version)
    {
        var path = new PdfVectorPath([PdfVectorStep.Move(-10, 0), PdfVectorStep.Line(80, 30), PdfVectorStep.Close()],
            Stroke: new PdfColor(0, 20, 150), Transform: new PdfTransform(0, 1, -1, 0, 42, 5),
            Clip: new PdfBox(-15, -5, 110, 80));
        var document = new PdfDocument("Transforms", "en", "report-font",
            [new(PdfPageSize.Letter, [new(new PdfArtifact("path", path), new(20, 30, 100, 100))])]);
        var saved = new PdfSavedDocument(document, new PdfRenderSettings(version));
        var token = TestContext.Current.CancellationToken;
        var roundTrip = PdfArchive.LoadDocument(PdfArchive.SaveDocument(saved, cancellationToken: token), cancellationToken: token);
        using var output = new MemoryStream();
        var result = new PdfEngine(assets: new CountingFont()).RenderRecorded(roundTrip, output, token);
        Assert.True(result.Render.Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal(["/Document"], TagInspector.Validate(pdf));
        var operations = pdf.Operations(0);
        var matrices = operations.Where(op => op.Name == "cm").ToArray();
        Assert.Equal([1, 0, 0, -1, 0, 792], matrices[0].Operands.Select(PdfInspector.Number));
        Assert.Equal([0, 1, -1, 0, 62, 35], matrices[1].Operands.Select(PdfInspector.Number));
        var clips = operations.Where(op => op.Name == "re").ToArray();
        Assert.Equal([20, 30, 100, 100], clips[0].Operands.Select(PdfInspector.Number));
        Assert.Equal([-15, -5, 110, 80], clips[1].Operands.Select(PdfInspector.Number));
        Assert.Equal(["cm", "re", "W", "n", "cm", "re", "W", "n", "m", "l", "h", "S"],
            operations.Where(op => op.Name is "cm" or "re" or "W" or "n" or "m" or "l" or "h" or "S").Select(op => op.Name));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void PublicPathRejectsSingularEmittedTransformsBeforeOutput(PdfVersion version)
    {
        var engine = new PdfEngine(new PdfEngineOptions(version), new CountingFont());
        var token = TestContext.Current.CancellationToken;
        var path = new PdfVectorPath([PdfVectorStep.Move(2, 2), PdfVectorStep.Line(12, 12)], Stroke: new PdfColor(80, 20, 10));
        using var output = new MemoryStream();
        foreach (var matrix in new[] { new PdfTransform(0, 0, 0, 0), new(0.0000005, 0, 0, 1), new(1, 1, 1, 1.0000002) })
        {
            var document = Document(matrix);
            Assert.Equal("VEC001", Assert.Single(engine.Validate(document, token)).Id);
            Assert.Equal("VEC001", Assert.Single(engine.Render(document, output, token).Diagnostics).Id);
            Assert.Equal(0, output.Length);
        }
        Assert.True(engine.Render(Document(new PdfTransform(0.000001, 0, 0, 1)), output, token).Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        Assert.Equal(["/Document", "/Figure"], TagInspector.Validate(pdf));
        Assert.Contains(pdf.Operations(0), operation => operation.Name == "cm" &&
            operation.Operands.Select(PdfInspector.Number).SequenceEqual(new double[] { 0.000001, 0, 0, 1, 20, 30 }));

        PdfDocument Document(PdfTransform matrix) => new("Transform precision", "en", "report-font", [new(PdfPageSize.Letter,
            [new(new PdfFigure("figure", path with { Transform = matrix }, "A diagonal line."), new(20, 30, 100, 100))])]);
    }

    [Fact]
    public void FlowMeasuresTheTransformedVerticalExtentAndLocalClip()
    {
        var path = new PdfVectorPath([PdfVectorStep.Move(0, 0), PdfVectorStep.Line(80, 15)],
            Stroke: new PdfColor(0, 0, 100), Transform: new PdfTransform(0, 1, -1, 0, 20, 0),
            Clip: new PdfBox(0, 0, 60, 40));
        var page = new PdfPage(PdfPageSize.Letter, [],
            Flow: new PdfPageFlow([new PdfArtifact("drawing", path), new PdfParagraph("next", "Next")], new PdfInsets(36)));
        var document = new PdfDocument("Flowing path", "en", "report-font", [page]);
        var engine = new PdfEngine(assets: new CountingFont());
        var token = TestContext.Current.CancellationToken;
        var layout = engine.InspectLayout(document, token);
        Assert.Empty(layout.Diagnostics);
        Assert.Equal(60, Assert.Single(layout.Items, item => item.ElementId == "drawing").Bounds.Height);
        Assert.Equal(96, Assert.Single(layout.Items, item => item.ElementId == "next").Bounds.Y);
        using var output = new MemoryStream();
        Assert.True(engine.Render(document, output, token).Succeeded);
        Assert.Equal(["/Document", "/P"], TagInspector.Validate(new PdfInspector(output.ToArray())));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void FlowingFillExtendsToTheEmittedTransformBounds(PdfVersion version)
    {
        var path = new PdfVectorPath([PdfVectorStep.Move(0, 0), PdfVectorStep.Line(30000, 0),
            PdfVectorStep.Line(30000, 100), PdfVectorStep.Line(0, 100), PdfVectorStep.Close()],
            Fill: new PdfColor(25, 50, 75), Transform: new PdfTransform(.001, .00000051, 0, 1, 0, 0));
        var page = new PdfPage(PdfPageSize.Letter, [], Flow: new PdfPageFlow([new PdfArtifact("drawing", path)], new PdfInsets(30)));
        var doc = new PdfDocument("Rounded transform", "en", "report-font", [page]);
        var engine = new PdfEngine(new PdfEngineOptions(version), new CountingFont());
        var token = TestContext.Current.CancellationToken;
        var result = engine.InspectLayout(doc, token);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(100.03, Assert.Single(result.Items).Bounds.Height, 6);
        using var output = new MemoryStream();
        Assert.True(engine.Render(doc, output, token).Succeeded);
        var ops = new PdfInspector(output.ToArray()).Operations(0);
        Assert.Equal(100.03, PdfInspector.Number(Assert.Single(ops, op => op.Name == "re").Operands[3]));
        Assert.Equal(0.000001, PdfInspector.Number(ops.Last(op => op.Name == "cm").Operands[1]));
    }

    [Fact]
    public void FlowingFillUsesCurveExtremaInsteadOfControlHandles()
    {
        var arch = new PdfVectorPath([PdfVectorStep.Move(10, 0), PdfVectorStep.Cubic(10, 100, 110, 100, 110, 0),
            PdfVectorStep.Close()], Fill: new PdfColor(25, 50, 75));
        var size = new PdfPageSize(PdfLength.FromPoints(200), PdfLength.FromPoints(100));
        var page = new PdfPage(size, [], Flow: new PdfPageFlow([new PdfArtifact("arch", arch)], new PdfInsets(10)));
        var engine = new PdfEngine(assets: new CountingFont());
        var doc = new PdfDocument("Arch footprint", "en", "report-font", [page]);
        var token = TestContext.Current.CancellationToken;
        var layout = engine.InspectLayout(doc, token);
        Assert.Empty(layout.Diagnostics);
        Assert.Equal(75, Assert.Single(layout.Items).Bounds.Height, 6);
        using var output = new MemoryStream();
        Assert.True(engine.Render(doc, output, token).Succeeded);
    }

    internal static Dictionary<(int Page, int Mark), string> MarkedText(PdfInspector pdf)
    {
        var text = new Dictionary<(int Page, int Mark), string>();
        for (var page = 0; page < pdf.Pages.Length; page++)
        {
            var resources = PdfInspector.Dictionary(pdf.Pages[page]["Resources"]);
            Dictionary<string, Dictionary<ushort, string>> maps = !resources.TryGetValue("Font", out var faces) ? [] :
                PdfInspector.Dictionary(faces).ToDictionary(kv => "/" + kv.Key,
                    kv => TypographyTests.UnicodeMapping(pdf, kv.Value));
            var snippet = new StringBuilder();
            string? font = null;
            int? mark = null;
            foreach (var operation in pdf.Operations(page))
            {
                if (operation.Name == "BDC" && operation.Operands[0] is not "/Artifact")
                {
                    mark = (int)PdfInspector.Number(PdfInspector.Dictionary(operation.Operands[1])["MCID"]);
                    snippet.Clear();
                }
                else if (operation.Name == "Tf")
                {
                    font = Assert.IsType<string>(operation.Operands[0]);
                }
                else if (operation.Name == "Tj" && mark.HasValue)
                {
                    var bytes = Assert.IsType<byte[]>(Assert.Single(operation.Operands));
                    Assert.Equal(2, bytes.Length);
                    snippet.Append(maps[font!][BinaryPrimitives.ReadUInt16BigEndian(bytes)]);
                }
                else if (operation.Name == "EMC" && mark is int id)
                {
                    text.Add((page, id), snippet.ToString());
                    mark = null;
                }
            }
        }
        return text;
    }

    private static Dictionary<string, object> Element(PdfInspector pdf, object reference)
        => PdfInspector.Dictionary(pdf.Resolve(reference));

    private static string Text(object raw)
    {
        var bytes = Assert.IsType<byte[]>(raw);
        return bytes.AsSpan().StartsWith(new byte[] { 0xfe, 0xff })
            ? Encoding.BigEndianUnicode.GetString(bytes.AsSpan(2)) : Encoding.ASCII.GetString(bytes);
    }

    internal sealed class CountingFont(byte[]? bytes = null) : IPdfAssetResolver
    {
        private readonly byte[] _bytes = bytes ?? TrueTypeFixture.Create();
        private int _sync;
        private int _async;

        internal int SyncCalls => _sync;
        internal int AsyncCalls => _async;

        public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _sync);
            cancellationToken.ThrowIfCancellationRequested();
            return id == "report-font" ? _bytes : null;
        }

        public async ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _async);
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            return id == "report-font" ? _bytes : null;
        }
    }
}
