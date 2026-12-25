using System.Collections.Immutable;
using System.Globalization;
using PdfBuildEngine;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal sealed record StressCase(string Id, string Purpose, PdfDocument Document,
    int MinimumPages = 1, bool Uncompressed = false, PdfTemplate? Template = null, PdfTemplateData? Data = null,
    PdfLimits? Limits = null, string? ExpectedDiagnostic = null, bool VerifyArchive = false,
    VerificationProbe? Probe = null, ImmutableArray<string> FallbackFonts = default,
    ImmutableArray<AuthoredPage> AuthoredPages = default, ImmutableArray<RasterSample> RasterSamples = default,
    bool FreshReplay = false, ImmutableArray<PdfAssetHash> DeclaredAssets = default,
    ImmutableArray<RasterInkRegion> InkRegions = default);

internal static partial class StressCases
{
    private static readonly PdfColor Ink = new(24, 43, 59);
    private static readonly PdfColor Teal = new(0, 103, 102);
    private static PdfColor Pale => new(222, 240, 237);
    private static readonly PdfColor Blue = new(37, 75, 145);
    private static readonly PdfColor Amber = new(193, 105, 23);
    private static readonly PdfPageSize Landscape = Size(792, 612);
    private static readonly PdfStyle Small = new() { FontSize = 9, LineSpacing = 1.25 };

    private static readonly PdfTheme Theme = new()
    {
        Defaults = new PdfStyle { FontSize = 10, TextColor = Ink, LineSpacing = 1.22, ParagraphSpacing = 5 },
        Roles = ImmutableDictionary<string, PdfStyle>.Empty
            .Add("H1", new PdfStyle { Font = "display", FontSize = 20, TextColor = Teal, ParagraphSpacing = 7 })
            .Add("H2", new PdfStyle { Font = "display", FontSize = 14, TextColor = Teal })
            .Add("H3", new PdfStyle { Font = "display", FontSize = 11, TextColor = Blue })
            .Add("Link", new PdfStyle { TextColor = Blue }),
        Named = ImmutableDictionary<string, PdfStyle>.Empty.Add("matrix", new PdfStyle
        {
            Padding = new PdfInsets(3), TableHeaderFill = Pale, BorderColor = new(155, 192, 190), BorderWidth = 0.35
        })
    };

    internal static IEnumerable<StressCase> Create(StressAssets assets)
    {
        yield return new("station-brief", "Nested positioned content, explicit semantic order, internal and HTTPS links, mixed page sizes.",
            StationBrief(), MinimumPages: 3);
        yield return new("warehouse-ledger", "A wide 115-row ledger with multiline cells, repeated headers and an explicit closing page break.",
            Ledger(), MinimumPages: 4);
        yield return new("wrapped-field-log", "Long bilingual paragraphs, compact pages, pagination artifacts and a late link target.",
            FieldLog(), MinimumPages: 4);
        yield return new("type-and-language", "Decomposed Unicode, smart punctuation, multiple fonts, alignment and language spans.",
            Typography());
        yield return new("vector-survey", "Nested position boxes, cubic paths, reflections, nonuniform transforms, dashes and clipping.",
            VectorSurvey(), Uncompressed: true);
        yield return new("raster-atlas", "Raw RGB, alpha and PNG equality across repeated and differently sized placements.",
            RasterAtlas(), MinimumPages: 2);
        yield return new("signed-depot-bars", "Four signed bar series, a zero baseline, long labels and a numeric table.",
            ChartPage(false));
        yield return new("coincident-line-series", "Eight partly or wholly coincident series with Danish labels, markers and a tagged data table.",
            ChartPage(true));
        yield return new("tiny-chart-scale", "A narrow numeric range whose distinct data and ticks should remain distinguishable.",
            TinyScale());
        yield return new("flow-stroke-pair", "The same thick horizontal rule in flow and in a roomy fixed placement.",
            FlowStroke(), MinimumPages: 2, Uncompressed: true);
        yield return new("exact-fit-curved-strokes", "A reversing-curvature cubic and an arch fit their ink-tight frames.",
            ExactFitStrokes(dashed: false), MinimumPages: 4, Uncompressed: true);
        yield return new("exact-fit-dashed-strokes", "Dash gaps at a corner, a curved ink maximum and a closed seam, plus an exact curve-to-line dash boundary.",
            ExactFitStrokes(dashed: true), MinimumPages: 8, Uncompressed: true);
        yield return new("figure-caption-control", "A one-line caption in a generously sized positioned figure.", Caption(false));
        yield return new("figure-caption-line-break", "The same caption with a supported line break and room for both lines.", Caption(true));
        yield return new("image-caption-line-break", "A two-line image caption in the same roomy fixed box.", Caption(true, image: true));
        yield return new("crlf-control", "An intact CRLF followed by a new language-tagged run.", BreakPair(false));
        yield return new("crlf-across-runs", "The same CRLF split at the adjacent run boundary.", BreakPair(true));
        yield return new("nonbreaking-text", "Narrow text columns with ordinary space, NBSP and narrow NBSP controls.",
            Nonbreaking(), MinimumPages: 3, Uncompressed: true);
        yield return FinancialTemplate(assets, detailed: false);
        yield return FinancialTemplate(assets, detailed: true);
        yield return new("missing-image-control", "Expected rejection for an unregistered image.",
            Document("Missing image control", Page(At(Image("missing", "unregistered", PdfImageFormat.RawRgba), 36, 36, 180, 120))),
            ExpectedDiagnostic: "AST002");
        yield return new("page-limit-control", "Expected rejection of a long document at a one-page limit.", Ledger(),
            Limits: new PdfLimits { MaxPages = 1 }, ExpectedDiagnostic: "LAY002");
        yield return new("singular-transform-control", "Expected rejection of a transform that becomes singular at PDF precision.",
            Document("Singular transform control", Page(At(new PdfArtifact("bad", BoxPath(60, 30, Teal) with
            {
                Transform = new PdfTransform(0.0000005, 0, 0, 1)
            }), 36, 36, 180, 120))), ExpectedDiagnostic: "VEC001");
    }

    private static PdfPageSize Size(double width, double height) => new(PdfLength.FromPoints(width), PdfLength.FromPoints(height));
    private static PdfPlacement At(PdfBlock item, double x, double y, double width, double height)
        => new(item, new(x, y, width, height));
    private static PdfPage Page(params PdfPlacement[] content) => new(PdfPageSize.Letter, [.. content]);
    private static PdfDocument Document(string title, params PdfPage[] pages) => new(title, "en-GB", "body", [.. pages], Theme);
    private static PdfParagraph Text(string id, string text) => new(id, text);
    private static PdfHeading Heading(string id, string title, int level = 1) => new(id, level, title);
    private static PdfImage Image(string id, string asset, PdfImageFormat format, string? caption = null, double height = 120)
        => new(id, asset, format, "A synthetic color grid with a distinct gradient across the tile.", caption,
            Width: format is PdfImageFormat.RawRgb or PdfImageFormat.RawRgba ? StressAssets.RasterSize : 0,
            Height: format is PdfImageFormat.RawRgb or PdfImageFormat.RawRgba ? StressAssets.RasterSize : 0, FlowHeight: height);

    private static PdfVectorPath BoxPath(double width, double height, PdfColor fill) => new(
        [PdfVectorStep.Move(0, 0), PdfVectorStep.Line(width, 0), PdfVectorStep.Line(width, height),
         PdfVectorStep.Line(0, height), PdfVectorStep.Close()], Fill: fill);

    private static PdfDocument StationBrief()
    {
        var instrumentCards = new PdfRow("cards",
        [
            new(PdfColumn.Fixed(165), new PdfStack("coast",
                [Heading("coast-label", "Coastal station", 2), Text("coast-body", "Check the current, collect three samples and record the tide.") ])),
            new(PdfColumn.Weight(), new PdfStack("inland",
                [Heading("inland-label", "Inland station", 2), new PdfParagraph("inland-body",
                    [new("Field notes: "), new("Vandet er klart.", "da-DK"), new(" Sample at the marked depth.")])]))
        ]);
        var sidebar = new PdfSection("sidebar",
        [
            At(Text("notes", "The order of these boxes differs from the order their text should be read."), 0, 34, 154, 65),
            At(Heading("sidebar-label", "Reading notes", 2), 0, 0, 154, 25),
            At(new PdfLink("web", "Reference page", "https://example.org/reports?mode=summary", IsExternal: true), 0, 107, 154, 24)
        ], ["sidebar-label", "notes", "web"]);
        var contents = new PdfPage(PdfPageSize.Letter,
        [
            At(new PdfArtifact("intro-band", BoxPath(540, 64, Pale)), 36, 36, 540, 64),
            At(sidebar, 420, 125, 155, 180),
            At(Heading("brief", "Station briefing"), 48, 47, 510, 36),
            At(instrumentCards, 36, 125, 360, 145),
            At(new PdfList("steps",
                [new("1", "Review the sampling route."), new("2", "Check equipment seals and batteries."),
                 new("3", "Record counts before leaving the site.")], PdfListNumbering.Decimal), 36, 285, 500, 95),
            At(new PdfLink("jump", "Go to the handover note", "handover"), 36, 400, 320, 30)
        ], ["brief", "cards", "sidebar", "steps", "jump"]);
        var landscape = new PdfPage(Landscape,
        [
            At(Heading("route", "Survey route", 2), 44, 38, 680, 32),
            At(new PdfTable("route-table", ["Station", "Direction", "Checkpoint", "Notes"],
                [["Cape", "West", "07:30", "Start with the wind readings."],
                 ["Estuary", "South", "10:15", "Record the channel marker."],
                 ["Upland", "East", "14:45", "Repeat the rain gauge inspection."]]) { StyleName = "matrix" }, 44, 86, 700, 250)
        ]);
        var closing = Page(At(Heading("handover", "Handover note", 2), 36, 36, 540, 30),
            At(Text("closing", "Close the synthetic field report by checking the transfer log and signing the checklist."), 36, 86, 500, 54),
            At(new PdfLink("back", "Back to the station briefing", "brief"), 36, 160, 500, 25));
        return Document("Station briefing", contents, landscape, closing);
    }

    private static PdfDocument Ledger()
    {
        var rows = Enumerable.Range(1, 115).Select(index => ImmutableArray.Create(
            Number(index), $"Shelf {Number(index % 18 + 1)}", Number(index * 13),
            index % 4 == 0 ? "Hold for a second count.\nVerify the bin and shipping seal."
                : "Count entered and checked against the shift ledger."));
        var table = new PdfTable("ledger-table", ["Entry", "Location", "Units", "Status"], [.. rows],
            [PdfColumn.Fixed(46), PdfColumn.Weight(), PdfColumn.Fixed(58), PdfColumn.Weight(4)]) { StyleName = "matrix" };
        return Document("Warehouse reconciliation",
            new PdfPage(Size(540, 540), [At(new PdfArtifact("ledger-icon", BoxPath(24, 8, Teal)), 475, 26, 24, 8)], Flow:
                new PdfPageFlow([Heading("ledger", "Warehouse reconciliation"),
                    Text("ledger-intro", "The following synthetic entries span multiple shifts. The continuation pages repeat the column headers."),
                    table, new PdfPageBreak("after-ledger"), Heading("ledger-summary", "Closing summary", 2),
                    Text("ledger-outro", "The ledger has 115 entries. The closing summary starts on a separate page.")],
                    new PdfInsets(32), "Inventory control", "Page {page} of {pages}")));
    }

    private static PdfDocument FieldLog()
    {
        var blocks = ImmutableArray.CreateBuilder<PdfBlock>();
        blocks.Add(Heading("log", "Field observations"));
        blocks.Add(new PdfLink("log-jump", "Jump to the evening handover", "handover-anchor"));
        for (var index = 1; index <= 8; index++)
        {
            blocks.Add(Heading($"observation-{index}", $"Observation {Number(index)}", 2));
            var en = Repeat("The sounding line moves slowly in the current; note the time at each marked interval.", 3);
            var da = Repeat("Vejret var roligt, og bølgerne var små. Hold øje med måleren og skriv ændringerne ned.", 3);
            blocks.Add(new PdfParagraph($"paragraph-{index}", [new(en), new(" " + da, "da-DK"), new(" End of observation.")]));
        }
        blocks.Add(Heading("handover-anchor", "Evening handover", 2));
        blocks.Add(Text("handover-note", "Return the equipment to the inspection bench and archive the synthetic log."));
        return Document("Field observations", new PdfPage(Size(390, 350), [], Flow:
            new PdfPageFlow(blocks.ToImmutable(), new PdfInsets(28), "Field log", "{page} / {pages}")));
    }

    private static PdfDocument Typography() => Document("Type and language study", Page(
        At(Heading("type", "Type and language study"), 36, 34, 540, 34),
        At(new PdfParagraph("mixed", [new("Weather notes: “steady” — "), new("Ærø, Århus og København.", "da-DK"),
            new(" Figure of merit: €12.50; offset −4; next…")]), 36, 82, 540, 55),
        At(new PdfRow("type-columns", [
            new(PdfColumn.Weight(2), new PdfStack("left-types", [Heading("left-label", "Source characters", 2),
                Text("composed", "Precomposed: Å æ ø é à û."),
                Text("decomposed", "Decomposed: A\u030A e\u0301."),
                Text("line-types", "Ordinary line\nAnother line\r\nFinal line.")])),
            new(PdfColumn.Weight(), new PdfStack("right-types", [Heading("right-label", "Aligned text", 2),
                Text("center", "Centered measure") with { Style = new PdfStyle { Alignment = PdfTextAlignment.Center, FontSize = 11 } },
                Text("right", "Right edge €42.50") with { Style = new PdfStyle { Alignment = PdfTextAlignment.Right, Font = "display" } }]))
        ]), 36, 150, 540, 245),
        At(new PdfList("list", [new("a", "Punctuation: ‘quoted’, “double”, – and —."), new("b", "Scandinavian text follows the inherited font."), new("c", "Numbers remain searchable.")],
            PdfListNumbering.LowerAlpha), 36, 420, 540, 110)));

    private static PdfDocument Nonbreaking() => Document("Nonbreaking space comparison",
        NarrowSpacePage("ordinary", "Ordinary", "MMMM 24 kg", 1),
        NarrowSpacePage("nbsp", "Nonbreaking", "MMMM 24\u00a0kg", 2),
        NarrowSpacePage("nnbsp", "Narrow NBSP", "MMMM 24\u202fkg", 2));

    private static PdfPage NarrowSpacePage(string id, string label, string body, int level) => new(Size(113, 156), [],
        Flow: new PdfPageFlow([
            Heading(id + "-label", label, level) with { Style = Small },
            Text(id, body) with { Style = new PdfStyle { FontSize = 14 } }
        ], new PdfInsets(20)));

    private static PdfDocument BreakPair(bool split) => Document("CRLF and language run comparison", Page(
        At(Heading("text-break", "CRLF and language run comparison"), 36, 36, 540, 34),
        At(Text("context", "An English line is followed by a Danish line. Both sample variants contain the same characters."), 36, 84, 500, 50),
        At(new PdfParagraph("break-probe", split
            ? [new("Before\r"), new("\nEfter", "da-DK")]
            : [new("Before\r\n"), new("Efter", "da-DK")]), 36, 148, 200, 95),
        At(Text("after-probe", "The language of this paragraph is inherited from the document."), 36, 264, 500, 50)));

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Repeat(string sentence, int count) => string.Join(' ', Enumerable.Repeat(sentence, count));
}
