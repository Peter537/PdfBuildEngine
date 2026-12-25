using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PdfBuildEngine.Tests;

public sealed class TypographyTests
{
    [Theory]
    [InlineData(false, PdfVersion.Pdf17)]
    [InlineData(true, PdfVersion.Pdf17)]
    [InlineData(false, PdfVersion.Pdf20)]
    [InlineData(true, PdfVersion.Pdf20)]
    public void BothUnicodeCmapsCoverTheDeclaredRepertoire(bool format4, PdfVersion version)
    {
        var font = TrueTypeFont.Parse(TrueTypeFixture.Create(useFormat4: format4));
        var latin = Enumerable.Range(0x20, 95).Concat(Enumerable.Range(0xA0, 96).Where(x => x != 0xAD)).Select(x => (char)x);
        var text = new string([.. latin]) + "–—‘’“”•…\u202F€−";
        var line = Assert.Single(TextShaper.Shape(text, [font], 4, 1000, TestContext.Current.CancellationToken));
        Assert.Equal(text.Length, line.Glyphs.Length);
        Assert.Equal(text, string.Concat(line.Glyphs.Select(item => item.Source)));
        Assert.All(line.Glyphs, item => Assert.NotEqual(0, item.Index));
        Assert.Equal(0, font.Glyph('漢'));
        var pdf = new PdfInspector(Tagged(version, [new PdfSemanticPaint(1, new PdfTextPaint(line, 12, 30, 4))]));
        var resources = PdfInspector.Dictionary(pdf.Pages[0]["Resources"]);
        var face = Assert.Single(PdfInspector.Dictionary(resources["Font"])).Value;
        var map = UnicodeMapping(pdf, face);
        Assert.Equal(text, Extract(EmittedCodes(pdf), map));
        var physical = PhysicalGlyphs(pdf, face);
        Assert.Equal(text.Select(c => c switch { 'A' => 1, 'V' => 2, 'Å' => 3, ' ' or '\u00A0' or '\u202F' => 5, _ => 4 }),
            EmittedCodes(pdf).Select(cid => (int)BinaryPrimitives.ReadUInt16BigEndian(physical.AsSpan(cid * 2))));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ExactFallbackWrapUsesMetricsAndSeparatesIdenticallyNamedFaces(PdfVersion version)
    {
        var assets = new TypographyAssets(new()
        {
            ["primary"] = TrueTypeFixture.Create(partial: true),
            ["standard"] = TrueTypeFixture.Create(),
            ["compact"] = TrueTypeFixture.Create(unitsPerEm: 2000, ascent: 1950, descent: -420)
        });
        var primary = TrueTypeFont.Parse(assets.Fonts["primary"]);
        var standard = TrueTypeFont.Parse(assets.Fonts["standard"]);
        var compact = TrueTypeFont.Parse(assets.Fonts["compact"]);
        var token = TestContext.Current.CancellationToken;

        var exact = Assert.Single(TextShaper.Shape("A V", [primary, compact, standard], 10, 32, token));
        Assert.Equal(10, exact.Width, 6);
        Assert.Equal([0, 6, 7.25], exact.Glyphs.Select(glyph => glyph.X));
        Assert.Same(primary, exact.Glyphs[0].Font);
        Assert.Same(compact, exact.Glyphs[^1].Font);
        Assert.Equal(1, LineCount(10, "compact", "standard"));
        Assert.Equal(2, LineCount(9.99, "compact", "standard"));
        Assert.Equal(2, LineCount(10, "standard", "compact"));
        Assert.Equal(1, LineCount(14, "standard", "compact"));
        var larger = Assert.Single(TextShaper.Shape("A V", [primary, standard, compact], 10, 32, token));
        Assert.Equal(14, larger.Width, 6);
        Assert.Equal([0, 6, 8.5], larger.Glyphs.Select(glyph => glyph.X));
        Assert.Same(standard, larger.Glyphs[^1].Font);

        var pdf = new PdfInspector(Tagged(version,
        [new PdfSemanticPaint(1, new PdfTextPaint(exact, 12, 30, 10)),
         new PdfSemanticPaint(1, new PdfTextPaint(larger, 12, 50, 10))]));
        var fonts = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Pages[0]["Resources"])["Font"]);
        Assert.Equal(3, fonts.Count);
        var sameName = fonts.Values.Select(value => PdfInspector.Dictionary(pdf.Resolve(value)))
            .Where(face => ((string)face["BaseFont"]).EndsWith("+PdfFixture", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, sameName.Length);
        Assert.NotEqual(sameName[0]["BaseFont"], sameName[1]["BaseFont"]);
        double Ascent(Dictionary<string, object> face)
        {
            var descendant = PdfInspector.Dictionary(pdf.Resolve(Assert.Single(PdfInspector.Array(face["DescendantFonts"]))));
            return PdfInspector.Number(PdfInspector.Dictionary(pdf.Resolve(descendant["FontDescriptor"]))["Ascent"]);
        }
        Assert.Equal([800, 975], sameName.Select(Ascent).Order());

        int LineCount(double width, string first, string second)
        {
            var paragraph = new PdfParagraph("proof", "A V") { Style = new PdfStyle { FontSize = 10, LineSpacing = 1 } };
            var page = new PdfPage(new PdfPageSize(PdfLength.FromPoints(width + 30), PdfLength.FromPoints(90)), [],
                Flow: new PdfPageFlow([paragraph], new PdfInsets(15)));
            var document = new PdfDocument("Fallback boundary", "en-GB", "primary", [page]);
            using var bytes = new MemoryStream();
            var engine = new PdfEngine(new PdfRenderSettings(version, FallbackFonts: [first, second]).ToOptions(), assets);
            var render = engine.Render(document, bytes, token);
            Assert.True(render.Succeeded, render.Diagnostics.FirstOrDefault()?.Message);
            return new PdfInspector(bytes.ToArray()).Operations(0).Where(op => op.Name == "Tm")
                .Select(op => PdfInspector.Number(op.Operands[5])).Distinct().Count();
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void TypedContentPreservesSplitGraphemesAndMetadata(PdfVersion version)
    {
        const string title = "Épreuve <échantillon> & ‘A\u030A’";
        var style = new PdfStyle { FontSize = 10, LineSpacing = 1, ParagraphSpacing = 0 };
        var mark = new PdfVectorPath([PdfVectorStep.Move(2, 2), PdfVectorStep.Line(14, 2), PdfVectorStep.Line(7, 14),
            PdfVectorStep.Close()], Fill: new PdfColor(29, 73, 80));
        var document = new PdfDocument(title, "en-GB", "report-font", [new PdfPage(PdfPageSize.Letter,
        [new(new PdfHeading("heading", 1, "Été — Å"), new(24, 24, 500, 24)),
         new(new PdfParagraph("details", [new("A", "da-DK"), new("\u030A €−3\r", "da-DK"), new("\nFin\u00A0ici\u202F!", "fr-FR")]), new(24, 58, 500, 34)),
         new(new PdfLink("jump", "Bilan — II", "heading"), new(24, 100, 500, 20)),
         new(new PdfList("list", [new("1", "‘Ordre’…")], PdfListNumbering.Decimal), new(24, 127, 500, 32)),
         new(new PdfTable("table", ["Réf.", "Somme"], [["Ø1", "€0"]]), new(24, 172, 500, 72)),
         new(new PdfFigure("figure", mark, "A triangular registration mark.", "Légende «âge»"), new(24, 270, 180, 47))])],
            new PdfTheme { Defaults = style });
        using var bytes = new MemoryStream();
        var result = new PdfEngine(new PdfEngineOptions(version), new CompositionTests.CountingFont())
            .Render(document, bytes, TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
        var pdf = new PdfInspector(bytes.ToArray());
        var fonts = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Pages[0]["Resources"])["Font"]);
        var face = Assert.Single(fonts).Value;
        var map = UnicodeMapping(pdf, face);
        Assert.Equal("Été — ÅA\u030A €−3Fin\u00A0ici\u202F!Bilan — II1‘Ordre’…Réf.SommeØ1€0Légende «âge»", Extract(EmittedCodes(pdf), map));
        Assert.Contains("A\u030A", map.Values);
        Assert.Contains("Å", map.Values);
        var roles = TagInspector.Validate(pdf);
        Assert.Contains("/H1", roles);
        Assert.Contains("/Span", roles);
        Assert.Contains("/Link", roles);
        Assert.Contains("/Lbl", roles);
        Assert.Contains("/TH", roles);
        Assert.Contains("/Caption", roles);
        var xml = XDocument.Parse(Encoding.UTF8.GetString(pdf.Payload(pdf.Catalog["Metadata"])));
        XNamespace dc = "http://purl.org/dc/elements/1.1/";
        Assert.Equal(title, Assert.Single(xml.Descendants(dc + "title")).Value);
    }

    [Fact]
    public void UsesKnownAdvancesKerningAndOrderedFallback()
    {
        var preferred = TrueTypeFont.Parse(TrueTypeFixture.Create(partial: true));
        var fallback = TrueTypeFont.Parse(TrueTypeFixture.Create());
        var lines = TextShaper.Shape("AV\r\nÅ\nÆØ", [fallback], 10, 100,
            TestContext.Current.CancellationToken);
        Assert.Equal(3, lines.Length);
        Assert.Equal(5.2, lines[0].Glyphs[1].X, 6);
        Assert.Equal(10.7, lines[0].Width, 6);
        Assert.Equal(6.2, lines[1].Width, 6);
        Assert.Equal(10, lines[2].Width, 6);
        var kernedPdf = new PdfInspector(Tagged(PdfVersion.Pdf17,
            [new PdfSemanticPaint(1, new PdfTextPaint(lines[0], 12, 30, 10))]));
        Assert.Equal([12, 17.2], kernedPdf.Operations(0).Where(op => op.Name == "Tm").Select(op => PdfInspector.Number(op.Operands[4])));
        var used = Assert.Single(TextShaper.Shape("AV", [preferred, fallback], 10, 100,
            TestContext.Current.CancellationToken));
        Assert.Same(preferred, used.Glyphs[0].Font);
        Assert.Same(fallback, used.Glyphs[1].Font);
        Assert.Equal(11.5, used.Width, 6);
        var isolated = new PdfInspector(Tagged(PdfVersion.Pdf17,
            [new PdfSemanticPaint(1, new PdfTextPaint(used, 12, 30, 10))]));
        Assert.Equal(["/F1", "/F2"], isolated.Operations(0).Where(op => op.Name == "Tf").Select(op => (string)op.Operands[0]));
        var resources = PdfInspector.Dictionary(isolated.Pages[0]["Resources"]);
        var fonts = PdfInspector.Dictionary(resources["Font"]);
        Assert.Matches(@"^/[A-Z]{6}\+PdfFixturePartial$", (string)PdfInspector.Dictionary(isolated.Resolve(fonts["F1"]))["BaseFont"]);
        Assert.Matches(@"^/[A-Z]{6}\+PdfFixture$", (string)PdfInspector.Dictionary(isolated.Resolve(fonts["F2"]))["BaseFont"]);
        var output = EmittedCodes(isolated);
        Assert.Equal(1, BinaryPrimitives.ReadUInt16BigEndian(PhysicalGlyphs(isolated, fonts["F1"]).AsSpan(output[0] * 2)));
        Assert.Equal(2, BinaryPrimitives.ReadUInt16BigEndian(PhysicalGlyphs(isolated, fonts["F2"]).AsSpan(output[1] * 2)));
        Assert.Equal("TXT003", Assert.Throws<PdfValidationException>(() =>
            TextShaper.Shape("V", [preferred], 10, 100, TestContext.Current.CancellationToken)).Diagnostic.Id);
        Assert.Equal("TXT002", Assert.Throws<PdfValidationException>(() =>
            TextShaper.Shape("漢", [fallback], 10, 100, TestContext.Current.CancellationToken)).Diagnostic.Id);
        foreach (var alias in new[] { "\u212A", "\u212B" })
            Assert.Equal("TXT002", Assert.Throws<PdfValidationException>(() =>
                TextShaper.Shape(alias, [fallback], 10, 100, TestContext.Current.CancellationToken)).Diagnostic.Id);
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf20, false)]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, true)]
    public void FontSubsetRetainsTransitiveCompositeOutlinesAndSourceUnicode(PdfVersion version, bool nested)
    {
        var bytes = TrueTypeFixture.Create(compositeAccent: true, nestedAccent: nested);
        var font = TrueTypeFont.Parse(bytes);
        var text = Assert.Single(TextShaper.Shape("A\u030A", [font], 10, 100, TestContext.Current.CancellationToken));
        var pdf = new PdfInspector(Tagged(version, [new PdfSemanticPaint(1, new PdfTextPaint(text, 12, 30, 10))]));
        var fonts = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Pages[0]["Resources"])["Font"]);
        var faceReference = Assert.Single(fonts).Value;
        var face = PdfInspector.Dictionary(pdf.Resolve(faceReference));
        var descendant = PdfInspector.Dictionary(pdf.Resolve(Assert.Single(PdfInspector.Array(face["DescendantFonts"]))));
        var descriptor = PdfInspector.Dictionary(pdf.Resolve(descendant["FontDescriptor"]));
        var subset = FontTables(pdf.Payload(descriptor["FontFile2"]));
        var original = FontTables(bytes);
        foreach (var index in new[] { 0, 1, 3, 4 })
            Assert.Equal(Outline(original, index), Outline(subset, index));
        if (nested)
            Assert.Equal(Outline(original, 2), Outline(subset, 2));
        else
            Assert.Empty(Outline(subset, 2));
        Assert.Equal("A\u030A", Extract(EmittedCodes(pdf), UnicodeMapping(pdf, faceReference)));
        Assert.Equal(face["BaseFont"], descriptor["FontName"]);
        var names = subset["name"];
        var postScriptRecord = 6 + 12 * 5;
        var offset = BinaryPrimitives.ReadUInt16BigEndian(names.AsSpan(4)) +
            BinaryPrimitives.ReadUInt16BigEndian(names.AsSpan(postScriptRecord + 10));
        var length = BinaryPrimitives.ReadUInt16BigEndian(names.AsSpan(postScriptRecord + 8));
        Assert.Equal("/" + Encoding.BigEndianUnicode.GetString(names, offset, length), face["BaseFont"]);

        static byte[] Outline(Dictionary<string, byte[]> tables, int glyph)
        {
            var start = (int)BinaryPrimitives.ReadUInt32BigEndian(tables["loca"].AsSpan(glyph * 4));
            var end = (int)BinaryPrimitives.ReadUInt32BigEndian(tables["loca"].AsSpan((glyph + 1) * 4));
            return tables["glyf"][start..end];
        }
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void ASubsetWithOnlyAnEmptyGlyphStillContainsAGlyphDataTable(PdfVersion version)
    {
        var font = TrueTypeFont.Parse(TrueTypeFixture.Create(emptyNotDef: true));
        var space = Assert.Single(TextShaper.Shape(" ", [font], 10, 100, TestContext.Current.CancellationToken));
        var pdf = new PdfInspector(Tagged(version, [new PdfSemanticPaint(1, new PdfTextPaint(space, 12, 30, 10))]));
        var fonts = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Pages[0]["Resources"])["Font"]);
        var face = PdfInspector.Dictionary(pdf.Resolve(Assert.Single(fonts).Value));
        var descendant = PdfInspector.Dictionary(pdf.Resolve(Assert.Single(PdfInspector.Array(face["DescendantFonts"]))));
        var descriptor = PdfInspector.Dictionary(pdf.Resolve(descendant["FontDescriptor"]));
        var tables = FontTables(pdf.Payload(descriptor["FontFile2"]));
        Assert.Equal(new byte[] { 0 }, tables["glyf"]);
        Assert.All(tables["loca"], value => Assert.Equal(0, value));
        Assert.Equal([0, 0, 0, 0], PdfInspector.Array(descriptor["FontBBox"]).Select(PdfInspector.Number));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void PreservesSourceUnicodeWhileUsingTheSamePhysicalGlyph(PdfVersion version)
    {
        var fontBytes = TrueTypeFixture.Create(permissions: 0x0100);
        var a = TrueTypeFont.Parse(fontBytes);
        var b = TrueTypeFont.Parse((byte[])fontBytes.Clone());
        var first = Assert.Single(TextShaper.Shape("Å", [a], 10, 100, TestContext.Current.CancellationToken));
        var second = Assert.Single(TextShaper.Shape("A\u030A", [b], 10, 100, TestContext.Current.CancellationToken));
        var raw = Tagged(version, [new PdfSemanticPaint(1, new PdfTextPaint(first, 12, 35, 10)),
            new PdfSemanticPaint(1, new PdfTextPaint(second, 12, 50, 10)), ExamplePath()]);

        var pdf = new PdfInspector(raw);
        Assert.Equal(["/Document", "/P"], TagInspector.Validate(pdf));
        var resources = PdfInspector.Dictionary(pdf.Pages[0]["Resources"]);
        var faceRef = Assert.Single(PdfInspector.Dictionary(resources["Font"])).Value;
        var face = PdfInspector.Dictionary(pdf.Resolve(faceRef));
        Assert.Equal("/Type0", face["Subtype"]);
        Assert.Equal("/Identity-H", face["Encoding"]);
        var cidFace = PdfInspector.Dictionary(pdf.Resolve(Assert.Single(PdfInspector.Array(face["DescendantFonts"]))));
        var descriptor = PdfInspector.Dictionary(pdf.Resolve(cidFace["FontDescriptor"]));
        var embedded = pdf.Payload(descriptor["FontFile2"]);
        Assert.Equal(embedded.Length, PdfInspector.Number(PdfInspector.Dictionary(pdf.Resolve(descriptor["FontFile2"]))["Length1"]));
        var originalTables = FontTables(fontBytes);
        var embeddedTables = FontTables(embedded);
        Assert.DoesNotContain("cmap", embeddedTables.Keys);
        Assert.Equal(originalTables.Keys.Where(tag => tag != "cmap").Order(), embeddedTables.Keys.Order());
        foreach (var tag in embeddedTables.Keys.Where(tag => tag != "head"))
            Assert.Equal(originalTables[tag], embeddedTables[tag]);
        Assert.Equal(originalTables["head"][..8], embeddedTables["head"][..8]);
        Assert.Equal(originalTables["head"][12..], embeddedTables["head"][12..]);
        uint sum = 0;
        for (var offset = 0; offset < embedded.Length; offset += 4)
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(embedded.AsSpan(offset)));
        Assert.Equal(0xB1B0AFBAu, sum);
        Assert.Equal(620, PdfInspector.Number(descriptor["CapHeight"]));
        var map = pdf.Payload(cidFace["CIDToGIDMap"]);
        var outputCodes = EmittedCodes(pdf);
        Assert.Equal(2, outputCodes.Length);
        Assert.NotEqual(outputCodes[0], outputCodes[1]);
        Assert.All(outputCodes, cid => Assert.Equal(3, BinaryPrimitives.ReadUInt16BigEndian(map.AsSpan(cid * 2))));
        var widths = PdfInspector.Array(cidFace["W"]);
        Assert.Equal(0, PdfInspector.Number(widths[0]));
        Assert.Equal([500, 620, 620], PdfInspector.Array(widths[1]).Select(PdfInspector.Number));
        var mapping = UnicodeMapping(pdf, faceRef);
        Assert.Equal("ÅA\u030A", Extract(outputCodes, mapping));

        var ops = pdf.Operations(0);
        Assert.Equal(["q", "cm", "cm", "re", "W", "n", "gs", "w", "RG", "d", "rg", "m", "l", "c", "h", "B", "Q", "EMC"],
            ops.SkipWhile(op => op.Name != "BMC").Skip(1).Select(op => op.Name));
        var transforms = ops.Where(op => op.Name == "cm").ToArray();
        Assert.Equal([1, 0, 0, -1, 0, 792], transforms[0].Operands.Select(PdfInspector.Number));
        Assert.Equal([1, 0, 0, 1, 5, 6], transforms[1].Operands.Select(PdfInspector.Number));
        Assert.Equal([10, 10, 80, 80], Assert.Single(ops, op => op.Name == "re").Operands.Select(PdfInspector.Number));
        Assert.Equal([2], Assert.Single(ops, op => op.Name == "w").Operands.Select(PdfInspector.Number));
        Assert.Equal([0, 0, 1], Assert.Single(ops, op => op.Name == "RG").Operands.Select(PdfInspector.Number));
        var dash = Assert.Single(ops, op => op.Name == "d").Operands;
        Assert.Equal([3, 2], PdfInspector.Array(dash[0]).Select(PdfInspector.Number));
        Assert.Equal(0, PdfInspector.Number(dash[1]));
        Assert.Equal([40, 20, 35, 35, 25, 30], Assert.Single(ops, op => op.Name == "c").Operands.Select(PdfInspector.Number));
        var states = PdfInspector.Dictionary(resources["ExtGState"]);
        var alpha = PdfInspector.Dictionary(pdf.Resolve(Assert.Single(states).Value));
        Assert.Equal(0.6, PdfInspector.Number(alpha["ca"]));
        Assert.Equal(0.6, PdfInspector.Number(alpha["CA"]));
        using var metadata = new MemoryStream(pdf.Payload(pdf.Catalog["Metadata"]));
        var title = XDocument.Load(metadata);
        XNamespace dc = "http://purl.org/dc/elements/1.1/";
        XNamespace rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
        var titleNode = Assert.Single(title.Descendants(dc + "title"));
        Assert.Equal("Fixture title", Assert.Single(Assert.Single(titleNode.Elements(rdf + "Alt")).Elements(rdf + "li")).Value);
        Assert.Equal("en-GB", Encoding.ASCII.GetString(Assert.IsType<byte[]>(pdf.Catalog["Lang"])));
        var structure = PdfInspector.Dictionary(pdf.Resolve(pdf.Catalog["StructTreeRoot"]));
        var document = PdfInspector.Dictionary(pdf.Resolve(Assert.Single(PdfInspector.Array(structure["K"]))));
        var paragraph = PdfInspector.Dictionary(pdf.Resolve(Assert.Single(PdfInspector.Array(document["K"]))));
        Assert.Equal("da-DK", Encoding.ASCII.GetString(Assert.IsType<byte[]>(paragraph["Lang"])));
        Assert.DoesNotContain(title.Descendants().Attributes(), attribute => attribute.Value.Contains("pdfua.org", StringComparison.Ordinal) ||
            attribute.Value.Contains("pdfua/ns/id", StringComparison.Ordinal));
        Assert.DoesNotContain(title.Descendants(), element => element.Name.NamespaceName.Contains("pdfua", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(0x0002)]
    [InlineData(0x0200)]
    [InlineData(0x0004)]
    public void RestrictedBitmapAndPreviewOnlyEmbeddingAreRejected(int flag)
        => Assert.Equal("FNT003", Assert.Throws<PdfValidationException>(
            () => TrueTypeFont.Parse(TrueTypeFixture.Create(permissions: (ushort)flag))).Diagnostic.Id);

    [Fact]
    public void InvalidAndOversizedFontInputsHaveStableFailures()
    {
        var bytes = TrueTypeFixture.Create();
        var missingTable = (byte[])bytes.Clone();
        "test"u8.CopyTo(missingTable.AsSpan(TrueTypeFixture.TableOffset(missingTable, "cmap"), 4));
        var badOffset = (byte[])bytes.Clone();
        BinaryPrimitives.WriteUInt32BigEndian(badOffset.AsSpan(TrueTypeFixture.TableOffset(badOffset, "glyf") + 8), uint.MaxValue);
        var badOutline = (byte[])bytes.Clone();
        var glyph = (int)BinaryPrimitives.ReadUInt32BigEndian(badOutline.AsSpan(TrueTypeFixture.TableOffset(badOutline, "glyf") + 8));
        BinaryPrimitives.WriteUInt16BigEndian(badOutline.AsSpan(glyph + 10), ushort.MaxValue);
        var shortPermissions = (byte[])bytes.Clone();
        BinaryPrimitives.WriteUInt32BigEndian(shortPermissions.AsSpan(TrueTypeFixture.TableOffset(shortPermissions, "OS/2") + 12), 10);
        var badMapping = TrueTypeFixture.Create(useFormat4: true);
        var table = (int)BinaryPrimitives.ReadUInt32BigEndian(badMapping.AsSpan(TrueTypeFixture.TableOffset(badMapping, "cmap") + 8));
        var subtable = table + 12;
        var count = BinaryPrimitives.ReadUInt16BigEndian(badMapping.AsSpan(subtable + 6)) / 2;
        BinaryPrimitives.WriteUInt16BigEndian(badMapping.AsSpan(subtable + 18 + 4 * count), 0);
        var invalidRange = TrueTypeFixture.Create(useFormat4: true);
        BinaryPrimitives.WriteUInt16BigEndian(invalidRange.AsSpan(subtable + 16 + 6 * count), 2);
        var unsupported = (byte[])bytes.Clone();
        "ttcf"u8.CopyTo(unsupported);
        Assert.Equal("FNT001", Assert.Throws<PdfValidationException>(() => TrueTypeFont.Parse(bytes[..10])).Diagnostic.Id);
        Assert.Equal("FNT001", Assert.Throws<PdfValidationException>(() => TrueTypeFont.Parse(missingTable)).Diagnostic.Id);
        Assert.Equal("FNT001", Assert.Throws<PdfValidationException>(() => TrueTypeFont.Parse(badOffset)).Diagnostic.Id);
        Assert.Equal("FNT001", Assert.Throws<PdfValidationException>(() => TrueTypeFont.Parse(badOutline)).Diagnostic.Id);
        Assert.Equal("FNT001", Assert.Throws<PdfValidationException>(() => TrueTypeFont.Parse(shortPermissions)).Diagnostic.Id);
        Assert.Equal("FNT001", Assert.Throws<PdfValidationException>(
            () => TrueTypeFont.Parse(TrueTypeFixture.Create(permissions: 1))).Diagnostic.Id);
        Assert.Equal("FNT001", Assert.Throws<PdfValidationException>(() => TrueTypeFont.Parse(badMapping)).Diagnostic.Id);
        Assert.Equal("FNT001", Assert.Throws<PdfValidationException>(() => TrueTypeFont.Parse(invalidRange)).Diagnostic.Id);
        Assert.Equal("FNT002", Assert.Throws<PdfValidationException>(() => TrueTypeFont.Parse(unsupported)).Diagnostic.Id);
        Assert.Equal("FNT005", Assert.Throws<PdfValidationException>(() => TrueTypeFont.Parse(bytes, maxBytes: bytes.Length - 1)).Diagnostic.Id);
        Assert.NotNull(TrueTypeFont.Parse(bytes, maxBytes: bytes.Length));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17)]
    [InlineData(PdfVersion.Pdf20)]
    public void MalformedFontLeavesSinkEmptyAndFreshRetryUsesNewAsset(PdfVersion version)
    {
        var font = TrueTypeFixture.Create();
        var assets = new TypographyAssets(new() { ["primary"] = font[..10] });
        var engine = new PdfEngine(new PdfEngineOptions(version), assets);
        var document = new PdfDocument("Font retry", "en-GB", "primary", [new PdfPage(PdfPageSize.Letter,
            [new(new PdfParagraph("text", "Å and A\u030A"), new(20, 20, 200, 34))])]);
        var token = TestContext.Current.CancellationToken;
        using var rejected = new MemoryStream();
        var failure = engine.Render(document, rejected, token);
        Assert.False(failure.Succeeded);
        Assert.Equal(0, rejected.Length);
        var diagnostic = Assert.Single(failure.Diagnostics);
        Assert.Equal("FNT001", diagnostic.Id);
        Assert.Equal("The TrueType font is malformed.", diagnostic.Message);

        assets.Fonts["primary"] = font;
        using var retry = new MemoryStream();
        Assert.True(engine.Render(document, retry, token).Succeeded);
        var pdf = new PdfInspector(retry.ToArray());
        var face = Assert.Single(PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Pages[0]["Resources"])["Font"])).Value;
        Assert.Equal("Å and A\u030A", Extract(EmittedCodes(pdf), UnicodeMapping(pdf, face)));
    }

    [Fact]
    public void CharacterIdentifiersAreBoundedAndEquivalentRequestsReuseTheirCode()
    {
        var font = TrueTypeFont.Parse(TrueTypeFixture.Create());
        var resource = new PdfFontResource(font, new PdfReference(1));
        for (var i = 1; i <= ushort.MaxValue; i++)
        {
            var glyph = new ShapedGlyph(font, 1, i.ToString(CultureInfo.InvariantCulture), 0, 6);
            Assert.Equal((ushort)i, resource.Register(glyph));
        }
        Assert.Equal(1, resource.Register(new ShapedGlyph(font, 1, "1", 0, 6)));
        Assert.Equal("FNT004", Assert.Throws<PdfValidationException>(
            () => resource.Register(new ShapedGlyph(font, 1, "B", 0, 6))).Diagnostic.Id);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(13)]
    public void KerningRequiresTheCompleteFormatZeroHeader(int shortLength)
    {
        var source = TrueTypeFixture.Create();
        var entry = TrueTypeFixture.TableOffset(source, "kern");
        var data = (int)BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(entry + 8));
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(entry + 12), 18);
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(data + 10), 0);
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(data + 6), 14);
        Assert.NotNull(TrueTypeFont.Parse(source));
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(entry + 12), (uint)(4 + shortLength));
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(data + 6), (ushort)shortLength);
        Assert.Equal("FNT001", Assert.Throws<PdfValidationException>(() => TrueTypeFont.Parse(source)).Diagnostic.Id);
    }

    [Theory]
    [InlineData("attachment")]
    [InlineData("points")]
    [InlineData("depth")]
    [InlineData("cycle")]
    [InlineData("missing arguments")]
    [InlineData("missing second argument")]
    public void CompositeGlyphValidatesAttachmentAndProfile(string fault)
    {
        var source = TrueTypeFixture.Create(compositeAccent: true);
        var font = TrueTypeFont.Parse(source);
        var face = Assert.Single(TextShaper.Shape("Å", [font], 10, 1, TestContext.Current.CancellationToken));
        Assert.Equal(3, Assert.Single(face.Glyphs).Index);
        var maxp = (int)BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(TrueTypeFixture.TableOffset(source, "maxp") + 8));
        var loca = (int)BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(TrueTypeFixture.TableOffset(source, "loca") + 8));
        var glyf = (int)BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(TrueTypeFixture.TableOffset(source, "glyf") + 8));
        if (fault is "missing arguments" or "missing second argument")
        {
            var boundary = source.AsSpan(loca + 16);
            var original = BinaryPrimitives.ReadUInt32BigEndian(boundary);
            BinaryPrimitives.WriteUInt32BigEndian(boundary, original - (fault == "missing arguments" ? 2u : 1u));
            Assert.Equal("FNT001", Assert.Throws<PdfValidationException>(() => TrueTypeFont.Parse(source)).Diagnostic.Id);
            return;
        }
        var accent = glyf + (int)BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(loca + 12));
        var (index, value) = fault switch
        {
            "attachment" => (accent + 20, 0x0700),
            "points" => (maxp + 10, 6),
            "depth" => (maxp + 30, 0),
            "cycle" => (accent + 18, 3),
            _ => throw new InvalidOperationException()
        };
        BinaryPrimitives.WriteUInt16BigEndian(source.AsSpan(index), (ushort)value);
        Assert.Equal("FNT001", Assert.Throws<PdfValidationException>(() => TrueTypeFont.Parse(source)).Diagnostic.Id);
    }

    [Fact]
    public void GlyphBudgetCountsNeitherFormOfLineBreak()
    {
        var font = TrueTypeFont.Parse(TrueTypeFixture.Create());
        var token = TestContext.Current.CancellationToken;
        var shaped = TextShaper.Shape("A\r\nA\nA", [font], 10, 3, token, maxLines: 3);
        Assert.Equal(3, shaped.Length);
        Assert.All(shaped, line => Assert.Single(line.Glyphs));
        Assert.Equal(2, TextShaper.Shape("A\r\n", [font], 10, 1, token).Length);
        Assert.Equal("TXT004", Assert.Throws<PdfValidationException>(() =>
            TextShaper.Shape("A\r\nA", [font], 10, 1, token)).Diagnostic.Id);
        Assert.Equal("TXT005", Assert.Throws<PdfValidationException>(() =>
            TextShaper.Shape("\r\n\n", [font], 10, 0, token, maxLines: 2)).Diagnostic.Id);
    }

    [Fact]
    public void TextSizeCannotSerializeAsZero()
    {
        var font = TrueTypeFont.Parse(TrueTypeFixture.Create());
        var token = TestContext.Current.CancellationToken;
        Assert.Equal("TXT001", Assert.Throws<PdfValidationException>(() =>
            TextShaper.Shape("A", [font], 0.0000005, 1, token)).Diagnostic.Id);
        var text = Assert.Single(TextShaper.Shape("A", [font], 0.00000051, 1, token));
        var pdf = new PdfInspector(Tagged(PdfVersion.Pdf20, [new PdfSemanticPaint(1, new PdfTextPaint(text, 12, 28, 0.00000051))]));
        Assert.Equal(0.000001, PdfInspector.Number(Assert.Single(pdf.Operations(0), op => op.Name == "Tf").Operands[1]));
    }

    [Fact]
    public void IndependentTagChecksDetectDuplicateOrOrphanedMarksAndWrongPage()
    {
        var font = TrueTypeFont.Parse(TrueTypeFixture.Create());
        var text = Assert.Single(TextShaper.Shape("A", [font], 10, 100, TestContext.Current.CancellationToken));
        var command = new PdfSemanticPaint(1, new PdfTextPaint(text, 12, 25, 10));
        var bytes = Tagged(PdfVersion.Pdf20, [command, command, ExamplePath()], secondPage: [ExamplePath()]);
        var good = new PdfInspector(bytes);
        Assert.Equal(["/Document", "/P"], TagInspector.Validate(good));
        var asString = Encoding.Latin1.GetString(bytes);
        var changed = asString.Replace("/P << /MCID 1 >> BDC", "/P << /MCID 0 >> BDC", StringComparison.Ordinal);
        Assert.NotEqual(asString, changed);
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(new PdfInspector(Encoding.Latin1.GetBytes(changed))));
        var noTag = asString.Replace("/P << /MCID 0 >> BDC", new string(' ', "/P << /MCID 0 >> BDC".Length),
            StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(new PdfInspector(Encoding.Latin1.GetBytes(noTag))));

        var root = PdfInspector.Dictionary(good.Resolve(good.Catalog["StructTreeRoot"]));
        var document = PdfInspector.Dictionary(good.Resolve(Assert.Single(PdfInspector.Array(root["K"]))));
        var paragraph = PdfInspector.Dictionary(good.Resolve(Assert.Single(PdfInspector.Array(document["K"]))));
        var leaves = PdfInspector.Array(paragraph["K"]);
        var firstMark = PdfInspector.Dictionary(leaves[0]);
        var pages = PdfInspector.Dictionary(good.Resolve(good.Catalog["Pages"]));
        firstMark["Pg"] = PdfInspector.Array(pages["Kids"])[1];
        Assert.Throws<InvalidDataException>(() => TagInspector.Validate(good));
    }

    [Fact]
    public void ExtractionChecksDetectAMissingUnicodeDestination()
    {
        var font = TrueTypeFont.Parse(TrueTypeFixture.Create());
        var shaped = Assert.Single(TextShaper.Shape("A", [font], 10, 100, TestContext.Current.CancellationToken));
        var source = Encoding.Latin1.GetString(Tagged(PdfVersion.Pdf20,
            [new PdfSemanticPaint(1, new PdfTextPaint(shaped, 12, 28, 10))]));
        var changed = source.Replace("<0001> <0041>", "<0002> <0041>", StringComparison.Ordinal);
        Assert.NotEqual(source, changed);
        var damaged = new PdfInspector(Encoding.Latin1.GetBytes(changed));
        var fonts = PdfInspector.Dictionary(PdfInspector.Dictionary(damaged.Pages[0]["Resources"])["Font"]);
        var symbols = UnicodeMapping(damaged, Assert.Single(fonts).Value);
        Assert.Equal(1, Assert.Single(EmittedCodes(damaged)));
        Assert.Throws<InvalidDataException>(() => Extract(EmittedCodes(damaged), symbols));
    }

    [Theory]
    [InlineData(PdfVersion.Pdf17, true)]
    [InlineData(PdfVersion.Pdf20, true)]
    [InlineData(PdfVersion.Pdf17, false)]
    [InlineData(PdfVersion.Pdf20, false)]
    public void LogicalOrderRemainsIndependentFromPaintOrder(PdfVersion version, bool separateSiblings)
    {
        var font = TrueTypeFont.Parse(TrueTypeFixture.Create());
        var first = Assert.Single(TextShaper.Shape("A", [font], 10, 100, TestContext.Current.CancellationToken));
        var second = Assert.Single(TextShaper.Shape("V", [font], 10, 100, TestContext.Current.CancellationToken));
        var pdf = new PdfInspector(Tagged(version,
            [new PdfSemanticPaint(separateSiblings ? 2 : 1, new PdfTextPaint(second, 12, 25, 10), 1),
                new PdfSemanticPaint(1, new PdfTextPaint(first, 12, 45, 10), 0)], siblings: separateSiblings));
        var sequence = new List<(int Page, int Mark)>();
        Assert.Equal(separateSiblings ? ["/Document", "/P", "/P"] : ["/Document", "/P"], TagInspector.Validate(pdf, sequence));
        Assert.Equal([(0, 1), (0, 0)], sequence);
        var fonts = PdfInspector.Dictionary(PdfInspector.Dictionary(pdf.Pages[0]["Resources"])["Font"]);
        var map = UnicodeMapping(pdf, Assert.Single(fonts).Value);
        var codes = EmittedCodes(pdf);
        Assert.Equal("VA", Extract(codes, map));
        Assert.Equal("AV", Extract(sequence.Select(mark => codes[mark.Mark]), map));
    }

    [Fact]
    public void MerelyOmittingASemanticWrapperDoesNotMakePaintDecorative()
    {
        var root = new PdfSemanticNode(0, "Document", []);
        var document = new PdfResolvedDocument("Invalid designation",
            [new PdfResolvedPage(PdfPageSize.Letter, [new PdfRectanglePaint(10, 10, 50, 50)])], root, "en-GB");
        using var output = new MemoryStream();
        var failure = new PdfEngine().Render(document, output, TestContext.Current.CancellationToken);
        Assert.Equal("TAG001", Assert.Single(failure.Diagnostics).Id);
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public void ScaledRotatedClippedStateEndsBeforeTheNextDrawing()
    {
        var example = Assert.IsType<PdfPathPaint>(ExamplePath().Paint);
        var transformed = example with { Transform = new PaintMatrix(0, 2, -2, 0, 50, 50) };
        var pdf = new PdfInspector(Tagged(PdfVersion.Pdf20, [new PdfArtifactPaint(transformed),
            new PdfArtifactPaint(new PdfRectanglePaint(10, 10, 5, 5))]));
        TagInspector.Validate(pdf);
        var ops = pdf.Operations(0);
        Assert.Equal([0, 2, -2, 0, 50, 50], ops.Where(op => op.Name == "cm").Last().Operands.Select(PdfInspector.Number));
        var next = ops.SkipWhile(op => op.Name != "EMC").Skip(1).ToArray();
        Assert.Equal(["BMC", "q", "rg", "re", "f", "Q", "EMC"], next.Select(op => op.Name));
        Assert.Equal([10, 777, 5, 5], next[3].Operands.Select(PdfInspector.Number));
        Assert.Equal("Q", ops.TakeWhile(op => op.Name != "EMC").Last().Name);
    }

    private static string Extract(IEnumerable<ushort> codes, IReadOnlyDictionary<ushort, string> map)
        => string.Concat(codes.Select(code => map.TryGetValue(code, out var text)
            ? text : throw new InvalidDataException("An emitted text code has no Unicode destination.")));

    private sealed record TypographyAssets(Dictionary<string, byte[]> Fonts) : IPdfAssetResolver
    {
        public ReadOnlyMemory<byte>? Resolve(string id, CancellationToken cancellationToken) =>
            Fonts.TryGetValue(id, out var font) ? font : null;

        public ValueTask<ReadOnlyMemory<byte>?> ResolveAsync(string id, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Resolve(id, cancellationToken));
    }

    [Theory]
    [InlineData("empty path")]
    [InlineData("default path")]
    [InlineData("initial line")]
    [InlineData("unknown step")]
    [InlineData("opacity")]
    [InlineData("stroke width")]
    [InlineData("rounded stroke")]
    [InlineData("negative dash")]
    [InlineData("zero dash")]
    [InlineData("rounded dash")]
    [InlineData("clip width")]
    [InlineData("rounded clip")]
    public void InvalidVectorLeavesTheDestinationUntouched(string invalidPart)
    {
        var token = TestContext.Current.CancellationToken;
        var good = Assert.IsType<PdfPathPaint>(ExamplePath().Paint);
        var bad = invalidPart switch
        {
            "empty path" => good with { Steps = [] },
            "default path" => good with { Steps = default },
            "initial line" => good with { Steps = [new(PathStepKind.Line, 10, 10)] },
            "unknown step" => good with { Steps = good.Steps.Add(new((PathStepKind)99, 0, 0)) },
            "opacity" => good with { Alpha = 1.01 },
            "stroke width" => good with { StrokeWidth = 0 },
            "rounded stroke" => good with { StrokeWidth = 0.0000005 },
            "negative dash" => good with { Dashes = [2, -1] },
            "zero dash" => good with { Dashes = [0, 0] },
            "rounded dash" => good with { Dashes = [0.0000005, 0.0000001] },
            "clip width" => good with { Clip = new PaintBounds(10, 10, 0, 20) },
            "rounded clip" => good with { Clip = new PaintBounds(10, 10, 0.0000005, 20) },
            _ => throw new InvalidOperationException()
        };
        var page = new PdfResolvedPage(PdfPageSize.Letter, [new PdfArtifactPaint(good), new PdfArtifactPaint(bad)]);
        var definition = new PdfResolvedDocument("Invalid vector", [page], new PdfSemanticNode(0, "Document", []), "en");
        var engine = new PdfEngine(new PdfEngineOptions(PdfVersion.Pdf20));
        using var destination = new MemoryStream();
        var rejected = engine.Render(definition, destination, token);
        Assert.False(rejected.Succeeded);
        Assert.Equal("VEC001", Assert.Single(rejected.Diagnostics).Id);
        Assert.Equal(0, destination.Length);
        Assert.Equal(0, destination.Position);
        var corrected = definition with { Pages = [page with { Commands = [new PdfArtifactPaint(good)] }] };
        Assert.True(engine.Render(corrected, destination, token).Succeeded);
        TagInspector.Validate(new PdfInspector(destination.ToArray()));
    }

    [Fact]
    public void VectorBudgetCountsPathTermsAcrossPagesWithCompression()
    {
        var token = TestContext.Current.CancellationToken;
        var paint = Assert.IsType<PdfPathPaint>(ExamplePath().Paint) with
        {
            Dashes = [0.0000001, 0.00000051],
            StrokeWidth = 0.00000051,
            Clip = new PaintBounds(10, 10, 0.00000051, 20)
        };
        var page = new PdfResolvedPage(PdfPageSize.Letter, [new PdfArtifactPaint(paint)]);
        var doc = new PdfResolvedDocument("Path bound", [page, page],
            new PdfSemanticNode(0, "Document", []), "en");
        using var output = new MemoryStream();
        var rejected = new PdfEngine(new PdfEngineOptions(limits: new() { MaxVectorTerms = 11 })).Render(doc, output, token);
        Assert.Equal("VEC002", Assert.Single(rejected.Diagnostics).Id);
        Assert.Equal(0, output.Length);
        var accepted = new PdfEngine(new PdfEngineOptions(limits: new() { MaxVectorTerms = 12 })).Render(doc, output, token);
        Assert.True(accepted.Succeeded);
        var pdf = new PdfInspector(output.ToArray());
        TagInspector.Validate(pdf);
        var operands = Assert.Single(pdf.Operations(0), op => op.Name == "d").Operands;
        Assert.Equal([0, 0.000001], PdfInspector.Array(operands[0]).Select(PdfInspector.Number));
    }

    private static ushort[] EmittedCodes(PdfInspector pdf) => pdf.Operations(0).Where(x => x.Name == "Tj")
        .Select(op => BinaryPrimitives.ReadUInt16BigEndian(Assert.IsType<byte[]>(Assert.Single(op.Operands)))).ToArray();

    private static Dictionary<string, byte[]> FontTables(byte[] font)
    {
        var count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var tables = new Dictionary<string, byte[]>();
        for (var i = 0; i < count; i++)
        {
            var directoryEntry = 12 + 16 * i;
            var name = Encoding.ASCII.GetString(font, directoryEntry, 4);
            var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(directoryEntry + 8));
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(directoryEntry + 12));
            tables.Add(name, font.AsSpan(offset, length).ToArray());
        }
        return tables;
    }

    internal static Dictionary<ushort, string> UnicodeMapping(PdfInspector pdf, object faceReference)
    {
        var face = PdfInspector.Dictionary(pdf.Resolve(faceReference));
        var unicode = Encoding.ASCII.GetString(pdf.Payload(face["ToUnicode"]));
        var map = new Dictionary<ushort, string>();
        foreach (Match block in Regex.Matches(unicode, @"(?ms)^(\d+) beginbfchar\n(.*?)^endbfchar$"))
        {
            var entries = Regex.Matches(block.Groups[2].Value, @"(?m)^<([0-9A-F]{4})> <([0-9A-F]+)>$");
            Assert.Equal(int.Parse(block.Groups[1].Value, CultureInfo.InvariantCulture), entries.Count);
            foreach (Match entry in entries)
            {
                var key = ushort.Parse(entry.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                var text = Encoding.BigEndianUnicode.GetString(Convert.FromHexString(entry.Groups[2].Value));
                Assert.True(map.TryAdd(key, text));
            }
        }
        Assert.False(map.ContainsKey(0));
        return map;
    }

    private static byte[] PhysicalGlyphs(PdfInspector pdf, object faceReference)
    {
        var font = PdfInspector.Dictionary(pdf.Resolve(faceReference));
        var descendant = Assert.Single(PdfInspector.Array(font["DescendantFonts"]));
        return pdf.Payload(PdfInspector.Dictionary(pdf.Resolve(descendant))["CIDToGIDMap"]);
    }

    private static PdfArtifactPaint ExamplePath() => new(new PdfPathPaint(
        [new(PathStepKind.Move, 20, 20), new(PathStepKind.Line, 30, 20),
            new(PathStepKind.Cubic, 40, 20, 35, 35, 25, 30), new(PathStepKind.Close, 0, 0)],
        new PaintColor(255, 0, 0), new PaintColor(0, 0, 255), 2, [3, 2], 0.6,
        new PaintMatrix(1, 0, 0, 1, 5, 6), new PaintBounds(10, 10, 80, 80)));

    private static byte[] Tagged(PdfVersion version, System.Collections.Immutable.ImmutableArray<PdfPaint> paint,
        System.Collections.Immutable.ImmutableArray<PdfPaint> secondPage = default, bool siblings = false)
    {
        var page = new PdfResolvedPage(PdfPageSize.Letter, paint);
        var first = new PdfSemanticNode(1, "P", [], Language: "da-DK");
        var tree = new PdfSemanticNode(0, "Document", siblings ? [first, new PdfSemanticNode(2, "P", [])] : [first]);
        var source = new PdfResolvedDocument("Fixture title", secondPage.IsDefault ? [page] :
            [page, new PdfResolvedPage(page.Size, secondPage)], tree, "en-GB");
        using var bytes = new MemoryStream();
        var result = new PdfEngine(new PdfEngineOptions(version, compressStreams: false)).Render(
            source, bytes, TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded, result.Diagnostics.FirstOrDefault()?.Message);
        return bytes.ToArray();
    }
}
