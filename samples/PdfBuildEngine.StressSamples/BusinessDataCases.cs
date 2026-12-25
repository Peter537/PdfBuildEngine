using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateBusinessDataCases()
    {
        var page = new PdfPage(Size(360, 260), [], Flow: new PdfPageFlow([
            Heading("ledger-heading", "Local allocation ledger"),
            Text("ledger-guide", "Compare the entire record ID. A blank note, an unknown note, and a zero amount have different meanings."),
            new PdfTable("ledger-entries", ["Record\nID", "State", "Note", "Amount\nDKK"], [],
                [PdfColumn.Fixed(50), PdfColumn.Weight(), PdfColumn.Weight(1.3), PdfColumn.Fixed(59) with { Alignment = PdfTextAlignment.Right }])
            {
                StyleName = "matrix",
                CellLanguages = [new(0, 3, "da-DK")]
            }
        ], new PdfInsets(16), Footer: "Ledger {page} of {pages}"));
        var document = Document("Native-culture allocation ledger", page);
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("id", PdfTemplateType.Text)
            .Add("state", PdfTemplateType.Text).Add("note", PdfTemplateType.Text).Add("amount", PdfTemplateType.Decimal);
        var template = new PdfTemplate(document, [new("entries", PdfTemplateType.Rows, Fields: fields)],
            [new PdfBindRows("ledger-entries", "entries",
                [new("id"), new("state"), new("note") { Language = "da-DK" }, new("amount", "#,##0.00") { Language = "da-DK" }])],
            "da-DK");
        var rows = new[]
        {
            Record("MO-01", "Blank", "", 0m),
            Record("MO-0I", "Missing", "Ikke oplyst", 1010.25m),
            Record("MO-O1", "Credit", "Årlig afstemning", -1010.25m),
            Record("MO-l1", "Repeated material", "Årlig afstemning", .05m)
        };
        foreach (var count in new[] { 0, 1, 4 })
            yield return new(FormattableString.Invariant($"business-ledger-{count}"),
                "A saved typed ledger with similar references, explicit missing or blank text, and native decimal formatting.",
                document, Template: template, Data: Data(rows.Take(count)));

        yield return new("business-ledger-absent-field",
            "An absent declared row value is rejected before an output is created.", document, Template: template,
            Data: Data([rows[0].Remove("note")]), ExpectedDiagnostic: "TPL001");

        static ImmutableDictionary<string, PdfTemplateValue> Record(string id, string state, string note, decimal amount) =>
            ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("id", new PdfTemplateText(id))
                .Add("state", new PdfTemplateText(state)).Add("note", new PdfTemplateText(note))
                .Add("amount", new PdfTemplateNumber(amount));

        static PdfTemplateData Data(IEnumerable<ImmutableDictionary<string, PdfTemplateValue>> entries) =>
            new(ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("entries", new PdfTemplateRows([.. entries])));
    }
}
