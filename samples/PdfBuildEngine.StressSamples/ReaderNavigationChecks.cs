using PdfBuildEngine.Tests;
using PdfBuildEngine.Verification;
using static PdfBuildEngine.Tests.PdfInspector;

namespace PdfBuildEngine.StressSamples;

internal static class ReaderNavigationChecks
{
    internal static void Verify(PdfInspector pdf, bool alteredQuad)
    {
        var reading = new BusinessReadback(pdf);
        Require(reading.Pages.Length == 2 && reading.Pages[0].StartsWith("Printed folio 41", StringComparison.Ordinal) &&
            reading.Pages[1].StartsWith("Printed folio 57", StringComparison.Ordinal), "The physical paint order or printed folio changed.");
        var logical = reading.Root.Children;
        Require(logical[0].Value.Text == "Reader bulletin <A>" && logical[0].Role == "/H1" &&
            logical[1].Value.Text == "Go to the index footnote" && logical[2].Value.Text.StartsWith("Open the reading table", StringComparison.Ordinal),
            "The logical headings and link order changed.");
        Require(reading.Root.Descendants("/Span").Select(node => (node.Value.Text, node.Language))
            .SequenceEqual([("Élodie Åse", "fr-FR"), ("Klar til kontrol", "da-DK")]), "Page language spans changed.");
        Require(reading.Root.Descendants("/Lbl").Select(node => node.Value.Text).SequenceEqual(["1", "2"]) &&
            reading.Root.Descendants("/LBody").Select(node => node.Value.Text)
                .SequenceEqual(["Read the row identifier.", "Check the next action."]), "List traversal changed.");
        Require(reading.Root.Descendants("/Caption").Single().Value.Text == "Figure 1. Confirmed reply key",
            "The figure caption changed.");

        var table = reading.Root.Descendants("/Table").Single();
        var rows = table.Children.Select(row => row.Children.Select(cell => cell.Value.Text).ToArray()).ToArray();
        string[][] expected = [["Reference", "Reply", "Next action"], ["R-17", "Åbent", ""],
            ["R-42", "Prêt à vérifier", "Contrôler"], ["R-98", "", "Review"]];
        Require(rows.Length == expected.Length && rows.Zip(expected).All(pair => pair.First.SequenceEqual(pair.Second)) &&
            table.Children[0].Children.All(cell => cell.Role == "/TH") &&
            table.Children[1].Children[1].Language == "da-DK" &&
            table.Children[2].Children[1].Language == "fr-FR" && table.Children[2].Children[2].Language == "fr-FR",
            "Table header context, ordered cells, blanks, or cell languages changed.");

        var pageIds = Array(Element(pdf.Catalog["Pages"])["Kids"]);
        var root = Element(pdf.Catalog["StructTreeRoot"]);
        var physical = Array(Element(Array(root["K"]).Single())["K"]);
        var tableRef = physical.Single(reference => Element(reference)["S"] is "/Table");
        var figure = Element(physical.Single(reference => Element(reference)["S"] is "/Figure"));
        Require(BrowserExpectation.Decode(figure["Alt"]) == "A filled teal block identifies confirmed replies.", "The figure alternative changed.");
        var operations = pdf.Operations(1);
        Require(operations.Where((operation, index) => operation.Name == "BMC" && operation.Operands is ["/Artifact"] &&
                index + 3 < operations.Count && operations[index + 3].Name == "cm" &&
                operations[index + 3].Operands.Select(Number).SequenceEqual([1, 0, 0, 1, 33, 70])).Count() == 1,
            "The decorative table separator lost its artifact marking.");

        var link = Array(pdf.Pages[0]["Annots"]).Select(Element)
            .Single(annotation => BrowserExpectation.Decode(annotation["Contents"]).StartsWith("Open the reading table", StringComparison.Ordinal));
        var action = Dictionary(link["A"]);
        var target = Array(action["D"]);
        Require(Equals(target[0], pageIds[1]) && target[1] is "/XYZ" &&
            target.Skip(2).Select(Number).SequenceEqual([33, 538, 0]), "The link misses the top left of the reading table.");
        if (pdf.Header == "%PDF-2.0")
        {
            var semantic = Array(action["SD"]);
            Require(Equals(semantic[0], tableRef) && semantic.Skip(1).SequenceEqual(target.Skip(1)),
                "The structure destination does not identify the exact table.");
        }
        else
            Require(!action.ContainsKey("SD"), "PDF 1.7 unexpectedly contains a structure destination.");

        var quads = Array(link["QuadPoints"]).Select(Number).ToArray();
        var rect = Array(link["Rect"]).Select(Number).ToArray();
        var underlines = pdf.Operations(0).Where(operation => operation.Name == "re")
            .Select(operation => operation.Operands.Select(Number).ToArray())
            .Where(bounds => bounds[0] == 38 && bounds[3] == 0.6 && bounds[1] is >= 358 and <= 371)
            .OrderByDescending(bounds => bounds[1]).ToArray();
        Require(underlines.Length == 2, "The painted wrapped link must have two underlines.");
        var firstEnd = 38 + underlines[0][2];
        var secondEnd = 38 + underlines[1][2];
        var firstHitEnd = firstEnd + (alteredQuad ? BrowserExpectation.QuadFaultExtension : 0);
        Require(Match(quads, [38, 369.8, firstHitEnd, 369.8, firstHitEnd, 382, 38, 382,
                             38, 357.6, secondEnd, 357.6, secondEnd, 369.8, 38, 369.8]) &&
            Match(rect, [38, 357.6, Math.Max(firstEnd, secondEnd), 382]),
            "The wrapped link regions do not match both painted lines.");
        Require(firstEnd + 10 < secondEnd && rect[2] < 280, "The wrapped link has no whitespace control.");

        Dictionary<string, object> Element(object reference) => Dictionary(pdf.Resolve(reference));
        // Comparing a serialized endpoint with the sum of independently rounded origin and width.
        static bool Match(double[] actual, double[] expected) => actual.Length == expected.Length &&
            actual.Zip(expected).All(pair => Math.Abs(pair.First - pair.Second) <= 0.000002);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }
}
