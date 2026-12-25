using PdfBuildEngine;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateVerificationCases()
    {
        var probe = new VerificationProbe(FirstAmount: "EUR 71.20", SecondAmount: "EUR 58.60",
            ExactText: "A\u030A control", CellLanguage: "da-DK", LinkTarget: "second",
            Ink: new PdfBox(34, 220, 60, 12));
        yield return Variant("reference", null);
        yield return Variant("amount-order", "record");
        yield return Variant("unicode-mapping", "unicode");
        yield return Variant("paint-color", "paint");
        yield return Variant("occluded-text", "occlusion");
        yield return Variant("clipped-text", "clip");
        yield return Variant("clip-reference", null);
        yield return Variant("link-section", "destination");
        yield return Variant("cell-language", "language");
        yield return Variant("signed-text", "signed-text");
        yield return Variant("blank-area", "blank-ink");
        yield return Variant("padded-anchor", null);
        yield return Variant("precision-reference", null);
        yield return Variant("precision-link", "precision");
        yield return Variant("hit-area", "hit-area");
        yield return ReaderBulletin(alteredQuad: true);
        yield return CompoundLink(clipped: true);
        yield return CompoundLink(clipped: false);
        yield return Fragment(false);
        yield return Fragment(true);
        yield return RepeatedHeader(false);
        yield return RepeatedHeader(true);
        yield return new("gallery-unsupported-image", "An interlaced PNG is outside the gallery's image contract.",
            Document("Unsupported photo input", Page(At(new PdfImage("image", "gallery-interlaced-control",
                PdfImageFormat.Png, "An interlaced color swatch."), 36, 36, 140, 140))), ExpectedDiagnostic: "IMG002");
        yield return new("gallery-image-budget", "Reject the input before publishing a PDF when its decoded image is too large.",
            Document("Photo input budget", Page(At(new PdfImage("image", "raster-alpha",
                PdfImageFormat.RawRgba, "An alpha swatch.", Width: StressAssets.RasterSize, Height: StressAssets.RasterSize),
                36, 36, 140, 140))), Limits: new PdfLimits { MaxDecodedImageBytes = 1 }, ExpectedDiagnostic: "IMG003");
        yield return new("gallery-emoji-text", "Reject an unsupported emoji rather than silently dropping it.",
            Document("Unsupported status glyph", Page(At(Text("status", "Signed off 🙂"), 36, 36, 240, 24))),
            ExpectedDiagnostic: "TXT002");
        foreach (var localization in CreateReleaseLocalizationCases())
            yield return localization;

        StressCase Variant(string id, string? fault)
        {
            var table = new PdfTable("table", ["Result"], [["Behold"]])
            {
                CellLanguages = fault == "language" ? [] : [new(1, 0, "da-DK")]
            };
            var precise = id is "precision-reference" or "precision-link";
            var left = precise ? 0.000001 : 36;
            var padded = id == "padded-anchor";
            var pad = padded ? 8 : 0;
            var clipColor = id is "clip-reference" or "clipped-text";
            var document = Document("Inspection proof", Page(
                At(Heading("title", "Inspection proof"), 36, 30, 500, 31),
                At(Text("unicode", fault == "unicode" ? "\u00C5 control" : "A\u030A control"), 36, 70, 190, 20),
                At(Heading("first", "Entry", 2), 36, 100, 220, 26),
                At(Text("amount-one", fault == "record" ? "EUR 58.60" : "EUR 71.20"), 36, 133, 190, 20),
                At(Heading("second", "Entry", 2) with
                {
                    Style = padded ? new PdfStyle { Padding = new PdfInsets(pad), FontSize = 10, LineSpacing = 1 } : null
                }, left, 156, 220, padded ? 34 : 26),
                At(Text("amount-two", fault == "record" ? "EUR 71.20" : "EUR 58.60"), 36, 188, 190, 20),
                At(Text("ink", "Ink sample") with
                {
                    Style = new PdfStyle { TextColor = fault == "paint" ? new(255, 255, 255)
                        : clipColor ? new(103, 101, 43) : Ink }
                }, 36, 220, 120, 20),
                At(new PdfArtifact("cover", BoxPath(65, 17, new PdfColor(255, 255, 255))),
                    fault == "occlusion" ? 34 : 250, 219, 65, 17),
                At(new PdfLink("jump", "Second Entry", fault == "destination" ? "first" : "second"), 36, 256, 150, 20),
                At(table, 36, 294, 220, 86),
                At(Text("signed-proof", fault == "signed-text" ? "Adjustment EUR 12.34" : "Adjustment EUR −12.34"),
                    36, 397, 240, 26),
                At(new PdfArtifact("clear-proof", BoxPath(12, 12, Ink)),
                    fault == "blank-ink" ? 404 : 364, 284, 12, 12)));
            return new StressCase($"verification-{id}", "Independent source and visible-output controls.", document,
                Uncompressed: clipColor, Probe: probe with
                {
                    Fault = fault,
                    LinkPoint = new(1, left, 636),
                    BookmarkPoint = new(1, left + pad, 636 - pad),
                    PageText = "Adjustment EUR −12.34",
                    ClearArea = new(402, 282, 16, 16),
                    LinkRight = id is "reference" or "hit-area" ? 96.03418 : null
                });
        }

        static StressCase Fragment(bool fault)
        {
            const string middle = "Middle fragment F-02";
            var document = Document("Fragment calibration", new PdfPage(Size(180, 18), [],
                Flow: new PdfPageFlow([new PdfParagraph("three-fragments",
                    "Start fragment F-01\n" + (fault ? "Wrong fragment X-02" : middle) + "\nEnd fragment F-03")
                    { Style = new PdfStyle { FontSize = 10, LineSpacing = 1.25, Padding = new PdfInsets(0) } }],
                    new PdfInsets(0))));
            return new StressCase(fault ? "verification-middle-fragment" : "verification-fragment-reference",
                "Only the middle fragment changes.", document, MinimumPages: 3,
                Probe: new VerificationProbe(Fault: fault ? "middle-text" : null, PageText: middle, TextPage: 2));
        }

        static StressCase CompoundLink(bool clipped)
        {
            var link = new PdfLink("corner-link", "A", "https://example.org/", IsExternal: true)
            {
                Style = new PdfStyle { FontSize = 10, LineSpacing = 1 }
            };
            var page = Sheet(Size(20, 20), At(link, 0, clipped ? 0.7 : 3, 12, 10));
            var definition = new PdfDocument("Compound outline at the page corner", "en", "compound-clipped-link", [page]);
            return new(clipped ? "compound-link-no-ink" : "compound-link-visible",
                "The annotation requires visible ink from the compound glyph within the page.",
                definition, 1, ExpectedDiagnostic: clipped ? "DEF007" : null,
                AuthoredPages: clipped ? default : [new(20, 20, "A", HasInk: true)]);
        }
    }

    private static StressCase RepeatedHeader(bool hiddenTitle)
    {
        var table = new PdfTable("dispatch-rows", ["ITEM", "ACTION"],
            [["A-01", "OPEN"], ["A-02", "PASS"], ["A-03", "HOLD"], ["A-04", "WAIT"]])
        {
            Columns = [PdfColumn.Fixed(44), PdfColumn.Fixed(76)],
            Style = new PdfStyle
            {
                Padding = new PdfInsets(4), FontSize = 10, LineSpacing = 1, BorderWidth = 0,
                TextColor = new(255, 255, 255), TableHeaderFill = new(0, 0, 0), TableFill = new(0, 0, 0)
            }
        };
        var document = Document("Repeated dispatch header",
            new PdfPage(Size(176, 76), [], Flow: new([table], new PdfInsets(10, 12, 10, 12))));
        return new(hiddenTitle ? "verification-repeated-header-hidden" : "verification-repeated-header",
            "A reader verifies the continued action column against a dark background.",
            document, MinimumPages: 2, Uncompressed: true,
            Probe: new VerificationProbe(Fault: hiddenTitle ? "header-contrast" : null,
                Contrast: new VerificationContrast(2, new(59, 14, 41, 11), new(2, 60, 52))),
            AuthoredPages: [new(176, 76, "ITEMACTIONA-01OPENA-02PASS", Baselines: [52, 34, 16]),
                new(176, 76, "ITEMACTIONA-03HOLDA-04WAIT", Baselines: [52, 34, 16])],
            InkRegions: [new(1, new(134, 11, 28, 53), HasInk: false),
                new(2, new(134, 11, 28, 53), HasInk: false)]);
    }
}
