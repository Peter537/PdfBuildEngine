using PdfBuildEngine;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private const string WrappedNavigationLabel = "Open the reading table\nfrom the revised bulletin index";

    private static StressCase ReaderBulletin(bool alteredQuad = false)
    {
        var index = new PdfPage(Size(560, 460),
        [
            At(Text("index-folio", "Printed folio 41"), 38, 425, 150, 20),
            At(new PdfLink("revised-table", WrappedNavigationLabel, "reader-table"), 38, 78, 240, 42),
            At(new PdfLink("index-footnote", "Go to the index footnote", "index-notes"), 340, 78, 185, 22),
            At(Heading("reader-index", "Reader bulletin <A>"), 38, 33, 450, 38),
            At(Heading("index-notes", "Footnote marker F-140", 2), 340, 338, 185, 23),
            At(new PdfLink("notes-return", "Return to the bulletin index", "reader-index"), 340, 379, 185, 22),
            At(new PdfParagraph("bilingual-index", [new("Index copy: "), new("Élodie Åse", "fr-FR"), new(" — excerpt L-17")]),
                38, 178, 370, 28)
        ], ["reader-index", "index-footnote", "revised-table", "bilingual-index", "index-notes", "notes-return", "index-folio"])
        {
            Label = "Index <A>"
        };
        var table = new PdfTable("reader-table", ["Reference", "Reply", "Next action"],
            [["R-17", "Åbent", ""], ["R-42", "Prêt à vérifier", "Contrôler"], ["R-98", "", "Review"]])
        {
            StyleName = "matrix",
            CellLanguages = [new(1, 1, "da-DK"), new(2, 1, "fr-FR"), new(2, 2, "fr-FR")]
        };
        var sheet = new PdfPage(Size(425, 640),
        [
            At(Text("sheet-folio", "Printed folio 57"), 33, 603, 150, 20),
            At(new PdfList("review-steps", [new("1", "Read the row identifier."), new("2", "Check the next action.")],
                PdfListNumbering.Decimal), 33, 214, 357, 65),
            At(new PdfArtifact("separator", BoxPath(355, 1, Pale)), 33, 70, 357, 2),
            At(Heading("sheet-top", "Reading sheet", 2), 33, 34, 357, 26),
            At(new PdfParagraph("sheet-cue", [new("Sheet cue: "), new("Klar til kontrol", "da-DK")]), 33, 79, 350, 20),
            At(table, 33, 102, 355, 105),
            At(new PdfFigure("status-diagram", BoxPath(120, 30, Teal), "A filled teal block identifies confirmed replies.",
                "Figure 1. Confirmed reply key"), 33, 295, 355, 71),
            At(new PdfLink("sheet-to-bottom", "Jump to lower marker B-57", "sheet-bottom"), 33, 405, 350, 22),
            At(Heading("sheet-bottom", "Lower marker B-57", 3), 33, 525, 350, 25),
            At(new PdfLink("sheet-return", "Return to the bulletin index", "reader-index"), 33, 573, 350, 22)
        ], ["sheet-top", "sheet-cue", "reader-table", "review-steps", "status-diagram", "sheet-to-bottom",
            "sheet-bottom", "sheet-return", "sheet-folio"])
        {
            Label = "Evidence B-3"
        };
        var quad = new VerificationQuad(1, WrappedNavigationLabel, [38, 357.6, 170.84668, 382],
            [38, 369.8, 139.743165, 369.8, 139.743165, 382, 38, 382,
             38, 357.6, 170.84668, 357.6, 170.84668, 369.8, 38, 369.8]);
        return new(alteredQuad ? "nav-reader-bulletin-quad-fault" : "nav-reader-bulletin",
            "Wrapped link hit areas, typed page labels, reading order and an exact table destination.",
            Document("Reader bulletin", index, sheet), MinimumPages: 2, VerifyArchive: true,
            Probe: new VerificationProbe(Fault: alteredQuad ? "quad" : null, Quad: quad));
    }
}
