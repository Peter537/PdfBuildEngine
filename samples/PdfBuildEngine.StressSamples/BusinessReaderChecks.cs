using System.Globalization;
using PdfBuildEngine.Tests;
using static PdfBuildEngine.Tests.PdfInspector;

namespace PdfBuildEngine.StressSamples;

internal static class BusinessReaderChecks
{
    internal static void Verify(string id, PdfInspector pdf)
    {
        if (id.StartsWith("business-pickup-", StringComparison.Ordinal))
            VerifyPickup(id.EndsWith("-fault", StringComparison.Ordinal), new BusinessReadback(pdf));
        else if (id == "business-shipment-foldout" || id.StartsWith("business-foldout-", StringComparison.Ordinal))
            VerifyFoldout(id == "business-foldout-amount-fault", pdf, new BusinessReadback(pdf));
        else if (id == "org-client-account-statement-004")
            VerifyAccountStatement(new BusinessReadback(pdf));
    }

    private static void VerifyAccountStatement(BusinessReadback reading)
    {
        string[][] expected =
        [
            ["C004-001", "Monthly service", "4.50", "Under review"],
            ["C004-002", "Debit adjustment", "4.88", "Posted"],
            ["C004-003", "Additional support", "-5.25", "Reconciled"],
            ["C004-004", "Opening balance", "5.63", "Under review"],
            ["C004-005", "Monthly service", "0.00", "Posted"],
            ["C004-006", "Credit adjustment", "-6.38", "Reconciled"]
        ];
        var records = reading.Root.Descendants("/Table").Single().Children.Skip(1).Select(Value).ToArray();
        Require(records.Length == expected.Length && records.Zip(expected).All(pair => pair.First.SequenceEqual(pair.Second)),
            "AC-004 does not match the authored reference, direction, signed amount and posting state.");
        Require(records.Sum(row => Parse(row[2])) == 3.38m &&
            reading.Pages.Single().Contains("Account balance EUR 3.38", StringComparison.Ordinal),
            "AC-004 closing balance differs from the signed entries.");
    }

    private static void VerifyPickup(bool changed, BusinessReadback reading)
    {
        var table = reading.Root.Descendants("/Table").Single();
        var rows = table.Children.Skip(1).Select(Value).ToArray();
        string[][] expected =
        [
            ["F-017", "Pickup fee", "+4.88"],
            ["CN-017", "Fee cancellation", "−4.88"],
            ["RC-017", "Receipt", "−10.00"]
        ];
        Require(rows.Length == expected.Length, "Pickup transaction count differs.");
        var mismatches = new List<string>();
        for (var index = 0; index < expected.Length; index++)
        {
            Require(rows[index].Length == 3 && rows[index].Take(2).SequenceEqual(expected[index].Take(2)),
                "Pickup reference or description differs.");
            if (rows[index][2] != expected[index][2])
                mismatches.Add(rows[index][0]);
            Require(table.Children[index + 1].Value.Pages.SequenceEqual([0]), "A pickup row is missing from the receipt.");
        }
        Require(mismatches.SequenceEqual(changed ? new[] { "F-017", "CN-017" } : System.Array.Empty<string>()),
            "The pickup sign oracle must isolate the two swapped references.");
        Require(!changed || rows[0][2] == "−4.88" && rows[1][2] == "+4.88", "The control must exchange the two authored signs.");
        Require(reading.Pages.Single().Contains("Opening EUR 10.00", StringComparison.Ordinal) &&
            reading.Pages[0].Contains("Amount due EUR 0.00", StringComparison.Ordinal) &&
            10m + rows.Sum(row => Parse(row[2])) == 0m, "Pickup balance disagrees with the signed transactions.");
    }

    private static void VerifyFoldout(bool changed, PdfInspector pdf, BusinessReadback reading)
    {
        var table = reading.Root.Descendants("/Table").Single();
        var rows = table.Children.Skip(1).Select(Value).ToArray();
        string[] columns = ["Ref", "Account", "Units", "Amount", "State", "Note"];
        string[] amounts = ["10.01", "20.02", "30.03", "40.04", "−50.05", "0.00", "", "80.08", "90.09", "100.10", "110.11", "120.12"];
        Require(Value(table.Children[0]).SequenceEqual(columns), "The foldout header differs.");
        Require(table.Children[0].Children.Select(cell => cell.Role).SequenceEqual(Enumerable.Repeat("/TH", 6)),
            "The logical header must contain six column headers.");
        Require(CountColumnHeaders(pdf) == 6, "Exactly one logical header declares column scope for all six cells.");
        Require(rows.Length == 12 && reading.Pages.Length == 4, "The foldout must contain 12 rows and 4 physical pages.");
        var mismatches = new List<string>();
        for (var index = 0; index < rows.Length; index++)
        {
            var n = index + 1;
            var suffix = n.ToString("00", CultureInfo.InvariantCulture);
            var expected = new[] { "W-" + suffix, "A-" + suffix, n.ToString(CultureInfo.InvariantCulture),
                amounts[index], n % 2 == 0 ? "Held" : "Posted", "N-" + suffix };
            var cells = table.Children[n].Children;
            Require(rows[index].Where((_, c) => c != 3).SequenceEqual(expected.Where((_, c) => c != 3)),
                "A foldout identifier, position, state or note differs.");
            if (rows[index][3] != expected[3])
                mismatches.Add(rows[index][0]);
            Require(table.Children[n].Value.Pages.SequenceEqual(n <= 7 ? [1] : [2]), "A foldout row moved to a different physical sheet.");
            Require(cells.Length == 6 && cells.All(cell => cell.Role == "/TD") &&
                cells[5].Language == (n == 5 ? "fr-FR" : n == 9 ? "da-DK" : null),
                "A foldout cell role or language differs.");
        }
        Require(mismatches.SequenceEqual(changed ? new[] { "W-04", "W-09" } : System.Array.Empty<string>()),
            "The foldout value oracle must isolate the two swapped amounts.");
        Require(!changed || rows[3][3] == amounts[8] && rows[8][3] == amounts[3], "The control must exchange the two authored amounts.");
        Require(rows.Sum(row => row[3].Length == 0 ? 0m : Parse(row[3])) == 550.55m &&
            reading.Pages[3].Contains("Total EUR 550.55", StringComparison.Ordinal), "The foldout total differs.");
        for (var index = 0; index < reading.Pages.Length; index++)
            Require(reading.Pages[index].EndsWith(FormattableString.Invariant($"Print {index + 1}/4"), StringComparison.Ordinal),
                "A physical foldout folio is missing or out of sequence.");
        const string header = "RefAccountUnitsAmountStateNote";
        foreach (var sheet in reading.Pages[1..3])
        {
            var first = sheet.IndexOf(header, StringComparison.Ordinal);
            Require(first >= 0 && sheet.LastIndexOf(header, StringComparison.Ordinal) == first,
                "The foldout needs one visual table header on each sheet.");
        }
    }

    private static int CountColumnHeaders(PdfInspector pdf)
    {
        var root = Dictionary(pdf.Resolve(pdf.Catalog["StructTreeRoot"]));
        return Count(Array(root["K"]).OfType<Ref>().Single());

        int Count(Ref reference)
        {
            var node = Dictionary(pdf.Resolve(reference));
            if (node["S"] is "/TH")
            {
                var attribute = node["A"];
                var attr = Dictionary(attribute is Ref target ? pdf.Resolve(target) : attribute);
                Require(attr["O"] is "/Table" && attr["Scope"] is "/Column", "A foldout header has the wrong scope.");
                return 1;
            }
            return Array(node["K"]).OfType<Ref>().Sum(Count);
        }
    }

    private static string[] Value(BusinessReadback.Node row) => row.Children.Select(cell => cell.Value.Text).ToArray();

    private static decimal Parse(string text) => decimal.Parse(text.Replace('−', '-'), NumberStyles.Number, CultureInfo.InvariantCulture);

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }
}
