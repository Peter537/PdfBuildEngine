using PdfBuildEngine;
using PdfBuildEngine.Tests;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateTextFidelityCases(bool hasProofFonts)
    {
        yield return new("type-lost-property-register", "A6 register with similar identifiers, accents, and small labelled amounts.",
            LostPropertyRegister(hasProofFonts ? "identifier" : "display"));
        yield return new("type-reader-continuation", "An in-word font switch and naturally continued text for search and copy.", ReaderContinuation(), 2);
        yield return new("type-repertoire-sheet", "Two static primary faces and ordered fallback show every supported precomposed scalar.",
            RepertoireSheet(), 2, FallbackFonts: ["display", "body"]);
        yield return CollectionAppointment(false);
        yield return CollectionAppointment(true);
        if (hasProofFonts)
            yield return new("type-italic-overhang", "A supplied static italic face next to marked origins, descenders, and a rule.", ItalicOverhang());
    }

    private static StressCase CollectionAppointment(bool wrongSeparator)
    {
        var index = Sheet(Size(280, 220),
            At(Heading("appointment-index", "Appointment index") with { Style = new PdfStyle { Padding = new PdfInsets(0) } },
                18, 16, 244, 30),
            At(new PdfLink("appointment-entry", "Open collection instructions", "collection-instructions"),
                18, 68, 244, 20)) with { Label = "Appointments" };
        var instructions = new PdfPage(Size(240, 120), [], Flow: new PdfPageFlow(
        [
            Heading("collection-instructions", "Collection instructions — LM-17", 2) with
            {
                Style = new PdfStyle { FontSize = 12, LineSpacing = 1.25, Padding = new PdfInsets(0) }
            },
            new PdfParagraph("collection-languages",
            [
                new("LM-17 £1,234.50, 04/12/2026\n", "en-GB"),
                new(wrongSeparator ? "Azélie — 1.234,50 €, 4 déc. 2026\n" : "Azélie — 1 234,50 €, 4 déc. 2026\n", "fr-FR"),
                new("Recogida — 1.234,50 €, 4 dic. 2026\n", "es-ES"),
                new("Hentested — 1.234,50 kr., 4.12.2026\n", "da-DK"),
                new("Présentez le reçu LM-17.\nGardez ce reçu signé.\n", "fr-FR"),
                new("Gem altid kvitteringen.\n", "da-DK"),
                new("Return to the appointment index.", "en-GB")
            ])
            {
                Style = new PdfStyle
                {
                    Font = "partial", FontSize = 10, LineSpacing = 1.2, Padding = new PdfInsets(0), ParagraphSpacing = 0
                }
            },
            new PdfLink("appointment-return", "Return to appointment index", "appointment-index")
        ], new PdfInsets(18))) { Label = "Collection FR" };
        return new StressCase(wrongSeparator ? "type-collection-separator-fault" : "type-collection-appointment",
            "A reader follows an accented in-word fallback across an automatic physical continuation.",
            Document("Collection appointment", index, instructions), MinimumPages: 3, FallbackFonts: ["body"],
            Probe: new VerificationProbe(Fault: wrongSeparator ? "locale-text" : null,
                PageText: "Azélie — 1 234,50 €", TextPage: 2),
            AuthoredPages: wrongSeparator ? default :
            [
                new(280, 220, "Appointment indexOpen collection instructions", "Appointments"),
                new(240, 120, "Collection instructions — LM-17LM-17 £1,234.50, 04/12/2026" +
                    "Azélie — 1 234,50 €, 4 déc. 2026Recogida — 1.234,50 €, 4 dic. 2026" +
                    "Hentested — 1.234,50 kr., 4.12.2026Présentez le reçu LM-17.", "Collection FR"),
                new(240, 120, "Gardez ce reçu signé.Gem altid kvitteringen.Return to the appointment index." +
                    "Return to appointment index", "3")
            ]);
    }

    internal static void VerifyCollectionAppointment(string id, PdfInspector pdf)
    {
        if (id is not ("type-collection-appointment" or "type-collection-separator-fault"))
            return;

        var reading = new BusinessReadback(pdf);
        var separator = id == "type-collection-appointment" ? '\u202f' : '.';
        string[] language = ["fr-FR", "es-ES", "da-DK", "fr-FR", "da-DK"];
        string[] expected =
        [
            "LM-17 £1,234.50, 04/12/2026",
            $"Azélie — 1{separator}234,50 €, 4 déc. 2026",
            "Recogida — 1.234,50 €, 4 dic. 2026",
            "Hentested — 1.234,50 kr., 4.12.2026",
            "Présentez le reçu LM-17.Gardez ce reçu signé.",
            "Gem altid kvitteringen.",
            "Return to the appointment index."
        ];
        int[][] pages = [[1], [1], [1], [1, 2], [2]];
        var paragraph = reading.Root.Descendants("/P").Single(node => node.Children.Any(child => child.Role == "/Span"));
        var spans = paragraph.Children;
        if (paragraph.Value.Language != "en-GB" || paragraph.Value.Text != string.Concat(expected) ||
            spans.Length != language.Length || !spans.Select(span => span.Language).SequenceEqual(language) ||
            !spans.Select(span => span.Value.Text).SequenceEqual(expected.Skip(1).SkipLast(1)) ||
            !spans.Zip(pages).All(pair => pair.First.Value.Pages.SequenceEqual(pair.Second)))
            throw new InvalidDataException("Collection appointment text or language spans do not match the physical pages.");
    }

    private static PdfDocument LostPropertyRegister(string identifierFont)
    {
        var paper = new PdfPageSize(PdfLength.FromMillimetres(105), PdfLength.FromMillimetres(148));
        var records = new PdfTable("receipts", ["Reference", "Object", "Hold"],
        [
            ["LP-I1–O0", "Sølvnøgle", "€0.00"],
            ["LP-l1–OO", "Porte-clés", "€1.10"],
            ["LP-11—0O", "Ås-etikett", "−€1.10"],
            ["LP-Il-00", "Álbum", "€12.50"],
            ["LP-lI—O0", "Malet nøgle", "€0.10"],
            ["LP-I1-00", "Étui gris", "€4.00"]
        ], [PdfColumn.Fixed(82), PdfColumn.Weight(), PdfColumn.Fixed(52) with { Alignment = PdfTextAlignment.Right }])
        {
            StyleName = "matrix",
            Style = new PdfStyle { Font = identifierFont, FontSize = 11.25 },
            CellLanguages = [new(1, 1, "da-DK"), new(2, 1, "fr-FR"), new(3, 1, "nb-NO"),
                new(4, 1, "es-ES"), new(5, 1, "da-DK"), new(6, 1, "fr-FR")]
        };
        return Document("Lost property <register> & handover", Sheet(paper,
            TicketTitle("register-title", "Lost property register", 18, 20, 261, 18),
            At(Text("register-instructions", "Match the entire reference. Use the row key when characters look similar."), 18, 57, 259, 31),
            At(records, 18, 105, 261, 185),
            At(Text("reference-key-label", "Reference key by row. Every reference begins LP-."), 18, 246, 261, 15),
            At(Text("reference-key", "1. Capital I, one / en dash / letter O, zero\n" +
                "2. Lowercase L, one / en dash / letter O, letter O\n" +
                "3. One, one / em dash / zero, letter O\n" +
                "4. Capital I, lowercase L / hyphen / zero, zero\n" +
                "5. Lowercase L, capital I / em dash / letter O, zero\n" +
                "6. Capital I, one / hyphen / zero, zero") with
            {
                Style = new PdfStyle { FontSize = 9.5, LineSpacing = 1.13 }
            }, 18, 265, 261, 68),
            At(new PdfParagraph("accent-proof", [new("A", "da-DK"), new("\u030Ase og Åse", "da-DK"),
                new("\r"), new("\nVérifié par l’équipe.", "fr-FR")]) { Style = Small }, 18, 339, 261, 34),
            Band("foot-rule", 18, 377, 261, 1, Teal),
            At(Text("registration-time", "Collection window 09:30–10:20") with { Style = Small }, 18, 384, 261, 17)));
    }

    private static PdfDocument ItalicOverhang()
    {
        var italic = new PdfStyle { Font = "italic", FontSize = 18, LineSpacing = 1.1 };
        return Document("Italic spacing proof", Sheet(Size(285, 211),
            TicketTitle("italic-title", "Italic spacing proof", 24, 19, 237, 18),
            At(Text("italic-key", "The two guides mark the origin and advance of the isolated letter."), 24, 55, 237, 31),
            Band("origin-guide", 80, 85, .5, 5, Blue),
            Band("advance-guide", 86, 85, .5, 5, Amber),
            At(Text("italic-f", "f") with { Style = italic }, 80, 91, 38, 31),
            At(Text("italic-accents", "Åge Élj gjy") with { Style = italic }, 139, 91, 122, 31),
            Band("descender-rule", 24, 131, 237, .6, Teal),
            At(Text("italic-caption", "The accented and descending letters must stay clear of the rule."), 24, 144, 237, 38)));
    }

    private static PdfDocument ReaderContinuation()
    {
        var body = string.Join(' ', new[]
        {
            "Anchor R14: The red case arrived before the service window opened.",
            "Anchor R15: The canvas bag still carried its torn paper label.",
            "Anchor R16: The folded receipt showed Thursday in small type.",
            "Anchor R17: The silver key was wrapped in unbleached cotton.",
            "Anchor R18: The desk assistant checked both parts of the serial number.",
            "Anchor R19: The return address belonged to the regional office.",
            "Anchor R20: The owner supplied the correct pocket description.",
            "Anchor R21: The witness signed the note at the end of the afternoon."
        });
        var page = new PdfPage(Size(254, 183), [], Flow: new PdfPageFlow([
            TicketHeading(),
            new PdfParagraph("fallback-query", "AVAVAAV") { Style = new PdfStyle { Font = "partial", FontSize = 18 } },
            Text("long-register-note", body) with { Style = new PdfStyle { FontSize = 12, LineSpacing = 1.18 } }
        ], new PdfInsets(18)));
        return Document("Search and continuation", page);

        static PdfHeading TicketHeading() => Heading("reader-heading", "Search and continuation") with
        {
            Style = new PdfStyle { FontSize = 16, ParagraphSpacing = 4 }
        };
    }

    private static PdfDocument RepertoireSheet()
    {
        var characters = Enumerable.Range(0x20, 95)
            .Concat(Enumerable.Range(0xa0, 96).Where(value => value != 0xad)).Select(value => (char)value)
            .Concat("–—‘’“”•…\u202f€−").Chunk(24).ToArray();
        return Document("Supported characters", [.. new[] { "body", "display" }.Select((font, page) =>
        {
            var placements = new List<PdfPlacement>
            {
                TicketTitle($"type-set-{page}", page == 0 ? "Body type repertoire" : "Display type repertoire", 28, 28, 510, 23),
                At(Text($"type-note-{page}", "Read from left to right. The blank cells represent supported spacing characters."), 29, 68, 510, 29)
            };
            for (var row = 0; row < characters.Length; row++)
            {
                var text = new string(characters[row]);
                placements.Add(At(Text($"type-row-{page}-{row}", text) with
                {
                    Style = new PdfStyle { Font = font, FontSize = 18, LineSpacing = 1.25 }
                }, 30, 122 + row * 61, 520, 33));
            }
            return Sheet(PdfPageSize.A4, [.. placements]);
        })]);
    }
}
