using System.Collections.Immutable;
using PdfBuildEngine;
using PdfBuildEngine.Tests;
using PdfBuildEngine.Verification;
using static PdfBuildEngine.Tests.PdfInspector;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static readonly PdfTheme LocalizedTheme = new()
    {
        Defaults = new PdfStyle { FontSize = 12, LineSpacing = 1.25, ParagraphSpacing = 0 }
    };

    internal static IEnumerable<StressCase> CreateFlowInteractionCases()
    {
        yield return SettlementIndex(expanded: false);
        yield return SettlementIndex(expanded: true);

        yield return LocalizedContinuation(split: false);
        yield return LocalizedContinuation(split: true);
        yield return LimitedContinuation("intact", "\r\n", "A");
        yield return LimitedContinuation("split", "\r", "\nA");
        yield return LimitedContinuation("overflow", "\r\n", "\nA", "LAY003");
    }

    private static StressCase LocalizedContinuation(bool split)
    {
        var paragraph = new PdfParagraph("multilingual-lines", [new("Index M91\nGate "),
            new(split ? "Cafe\u0301 Azur\r" : "Cafe\u0301 Azur\r\n", "fr-FR"), new("", "de-DE"),
            new((split ? "\n" : "") + "Klar Sølvbro\nMidt Brovægt\nÅben Nordspor", "da-DK"), new(" M96\nClose M97")]);
        var document = new PdfDocument("Localized continuation", "en-GB", "body",
            [new(Size(250, 58), [], Flow: new PdfPageFlow([paragraph], new PdfInsets(12)))], LocalizedTheme);
        return new(split ? "pagination-cross-run-language" : "pagination-intact-run-language",
            "The same CRLF and language transition occupy an exact physical page boundary.", document, 3,
            AuthoredPages: [new(250, 58, "Index M91Gate Cafe\u0301 Azur", Baselines: [34, 19]),
                new(250, 58, "Klar SølvbroMidt Brovægt", Baselines: [34, 19]),
                new(250, 58, "Åben Nordspor M96Close M97", Baselines: [34, 19])]);
    }

    private static StressCase LimitedContinuation(string edition, string french, string inherited, string? diagnostic = null)
    {
        var paragraph = new PdfParagraph("p", [new(french, "fr-FR"), new(inherited)]);
        var flow = new PdfPageFlow([paragraph], new PdfInsets(12));
        var document = new PdfDocument("Localized line limit", "en-GB", "body",
            [new(Size(250, 40), [], ReadingOrder: ["p"], Flow: flow)], LocalizedTheme);
        return new($"pagination-crlf-limit-{edition}", "One explicit line break fits a two-line layout budget.",
            document, 2, Limits: new() { MaxOperations = 2 }, ExpectedDiagnostic: diagnostic,
            AuthoredPages: [new(250, 40, ""), new(250, 40, "A", Baselines: [16])]);
    }

    private static StressCase SettlementIndex(bool expanded)
    {
        var cover = Sheet(Size(220, 150),
            At(Heading("settlement-index", "Settlement index"), 18, 20, 184, 20),
            At(new PdfLink("go-table", "Go to status table", "settlement-table"), 18, 56, 184, 18),
            At(new PdfLink("go-review", "Go to review", "settlement-review"), 18, 86, 184, 18),
            At(new PdfLink("go-evidence", "Go to evidence", "settlement-evidence"), 18, 116, 184, 18)) with { Label = "Index" };
        var table = new PdfTable("settlement-table", ["ID", "Status"], [],
            [PdfColumn.Fixed(54), PdfColumn.Weight()])
        {
            Style = new PdfStyle { FontSize = 10, Padding = new PdfInsets(0), LineSpacing = 1 }
        };
        var register = new PdfPage(Size(180, 110), [], Flow: new PdfPageFlow(
            [table, Heading("settlement-review", "Review", 2),
                new PdfLink("return-index", "Return to index", "settlement-index")], new PdfInsets(10), Footer: "F{page}/{pages}"))
        { Label = "Register" };
        var evidence = Sheet(Size(165, 85),
            At(Heading("settlement-evidence", "Evidence", 2), 14, 15, 137, 20),
            At(new PdfLink("evidence-index", "Evidence to index", "settlement-index"), 14, 45, 137, 20)) with { Label = "Evidence" };
        var source = new PdfDocument("Settlement review", "en-GB", "body", [cover, register, evidence], PaginationTheme);
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("id", PdfTemplateType.Text)
            .Add("status", PdfTemplateType.Text).Add("language", PdfTemplateType.Text);
        var template = new PdfTemplate(source, [new("rows", PdfTemplateType.Rows, Fields: fields)],
            [new PdfBindRows("settlement-table", "rows", [new("id"), new("status") { LanguageField = "language" }])], "en-GB");
        var rows = new[] { Row("R1", "Åben", "da-DK"), Row("R2", "Prêt", "fr-FR"),
            Row("R3", "Ready", ""), Row("R4", "Révisé", "fr-FR"), Row("R5", "Lukket", "da-DK") };
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("rows", new PdfTemplateRows(expanded ? [.. rows] : [rows[0]])));
        var index = new AuthoredPage(220, 150, "Settlement indexGo to status tableGo to reviewGo to evidence", "Index");
        var evidencePage = new AuthoredPage(165, 85, "EvidenceEvidence to index", "Evidence");
        AuthoredPage[] pages = expanded
            ? [index, new(180, 110, "IDStatusR1ÅbenR2PrêtR3ReadyF2/4", "Register"),
                new(180, 110, "IDStatusR4RéviséR5LukketReviewReturn to indexF3/4", "3"), evidencePage]
            : [index, new(180, 110, "IDStatusR1ÅbenReviewReturn to indexF2/3", "Register"), evidencePage];
        return new(expanded ? "nav-bound-table-expanded" : "nav-bound-table-short",
            "Bound rows move a linked review heading while the table link keeps its first fragment.",
            source, pages.Length, Template: template, Data: data, AuthoredPages: [.. pages]);

        static ImmutableDictionary<string, PdfTemplateValue> Row(string id, string status, string language) =>
            ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("id", new PdfTemplateText(id))
                .Add("status", new PdfTemplateText(status)).Add("language", new PdfTemplateText(language));
    }

    internal static void VerifyFlowInteractions(string id, PdfInspector pdf)
    {
        if (id is "pagination-crlf-limit-intact" or "pagination-crlf-limit-split")
        {
            var read = new BusinessReadback(pdf);
            var paragraph = read.Root.Descendants("/P").Single();
            if (paragraph.Value.Text != "A" || !paragraph.Value.Pages.SequenceEqual([1]) ||
                read.Root.Descendants("/Span").Any())
                throw new InvalidDataException("A blank language run changed the continuation or tag ownership.");
            return;
        }
        if (id is "pagination-cross-run-language" or "pagination-intact-run-language")
        {
            var read = new BusinessReadback(pdf);
            var spans = read.Root.Descendants("/Span").ToArray();
            if (read.Root.Value.Text != "Index M91Gate Cafe\u0301 AzurKlar SølvbroMidt BrovægtÅben Nordspor M96Close M97" ||
                spans.Length != 2 || !spans.Select(span => (span.Value.Text, span.Language)).SequenceEqual(
                    [("Cafe\u0301 Azur", "fr-FR"), ("Klar SølvbroMidt BrovægtÅben Nordspor", "da-DK")]) ||
                !spans[0].Value.Pages.SequenceEqual([0]) || !spans[1].Value.Pages.SequenceEqual([1, 2]))
                throw new InvalidDataException("A split line ending changed text, language, or fragment order.");
            return;
        }
        if (id is not ("nav-bound-table-short" or "nav-bound-table-expanded"))
            return;

        var pages = Array(Element(pdf.Catalog["Pages"])["Kids"]);
        var tree = Element(Array(Element(pdf.Catalog["StructTreeRoot"])["K"]).Single());
        var children = Array(tree["K"]);
        var table = children.Single(child => Element(child)["S"] is "/Table");
        var indexHeading = children.Single(child => Element(child)["S"] is "/H1");
        var sectionHeadings = children.Where(child => Element(child)["S"] is "/H2").ToArray();
        var expanded = id == "nav-bound-table-expanded";
        var reviewPage = expanded ? 2 : 1;
        var reviewY = expanded ? 46 : 64;

        CheckLink(0, "Go to status table", 1, 10, 100, table);
        CheckLink(0, "Go to review", reviewPage, 10, reviewY, sectionHeadings[0]);
        CheckLink(0, "Go to evidence", reviewPage + 1, 14, 70, sectionHeadings[1]);
        CheckLink(reviewPage, "Return to index", 0, 18, 130, indexHeading);
        CheckLink(reviewPage + 1, "Evidence to index", 0, 18, 130, indexHeading);

        var indexOutline = Element(Element(pdf.Catalog["Outlines"])["First"]);
        var reviewOutline = Element(indexOutline["First"]);
        var evidenceOutline = Element(reviewOutline["Next"]);
        CheckOutline(indexOutline, "Settlement index", 0, 18, 130);
        CheckOutline(reviewOutline, "Review", reviewPage, 10, reviewY);
        CheckOutline(evidenceOutline, "Evidence", reviewPage + 1, 14, 70);

        var marks = new BusinessReadback(pdf);
        var body = marks.Root.Descendants("/Table").Single().Children;
        var expected = new[] { ("R1", "Åben", "da-DK", 1), ("R2", "Prêt", "fr-FR", 1),
            ("R3", "Ready", (string?)null, 1), ("R4", "Révisé", "fr-FR", 2), ("R5", "Lukket", "da-DK", 2) };
        if (body.Length != (expanded ? 6 : 2) ||
            !body[0].Children.Select(cell => (cell.Role, cell.Value.Text)).SequenceEqual([("/TH", "ID"), ("/TH", "Status")]) ||
            !body.Skip(1).Select(row => (row.Children[0].Value.Text, row.Children[1].Value.Text,
                row.Children[1].Language, row.Children[1].Value.Pages.Single())).SequenceEqual(expected.Take(expanded ? 5 : 1)))
            throw new InvalidDataException("Flowing rows lost source order, ownership, or per-cell language.");

        Dictionary<string, object> Element(object reference) => Dictionary(pdf.Resolve(reference));

        void CheckOutline(Dictionary<string, object> outline, string title, int targetPage, double x, double y)
        {
            if (BrowserExpectation.Decode(outline["Title"]) != title ||
                !AtTarget(Array(outline["Dest"]), targetPage, x, y))
                throw new InvalidDataException("A bookmark misses the authored heading.");
        }

        bool AtTarget(IReadOnlyList<object> destination, int targetPage, double x, double y) =>
            Equals(destination[0], pages[targetPage]) && destination[1] is "/XYZ" &&
            destination.Skip(2).Select(PdfInspector.Number).SequenceEqual([x, y, 0]);

        void CheckLink(int source, string title, int targetPage, double x, double y, object structure)
        {
            var annotations = Array(pdf.Pages[source]["Annots"]);
            var match = annotations.Select(Element).Single(item => BrowserExpectation.Decode(item["Contents"]) == title);
            var action = Dictionary(match["A"]);
            var destination = Array(action["D"]);
            if (!AtTarget(destination, targetPage, x, y))
                throw new InvalidDataException("The link misses the authored page or section.");
            if (pdf.Header == "%PDF-2.0")
            {
                var semantic = Array(action["SD"]);
                if (!Equals(semantic[0], structure) || !semantic.Skip(1).SequenceEqual(destination.Skip(1)))
                    throw new InvalidDataException("The structure destination misses the authored node.");
            }
            else if (action.ContainsKey("SD"))
                throw new InvalidDataException("The version 1.7 link contains a structure destination.");
        }
    }
}
