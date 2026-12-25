using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static StressCase FinancialTemplate(StressAssets assets, bool detailed)
    {
        var title = detailed ? "Detailed quarterly operations" : "Quarterly operations summary";
        var rowCount = detailed ? 80 : 46;
        var table = new PdfTable("bound-table", ["Entry", "Depot", "Units", "Note"], [],
            [PdfColumn.Fixed(57), PdfColumn.Weight(), PdfColumn.Fixed(65), PdfColumn.Weight(3)]) { StyleName = "matrix" };
        var details = new PdfStack("optional-details", [
            Heading("detail-label", "Detail notes", 2),
            Text("detail-body", "The detailed packet contains an extra reconciliation note and a longer ledger."),
            Image("optional-image", "raster-png", PdfImageFormat.Png, "Reconciliation tile", height: 85)
        ]);
        var chart = new PdfChart("bound-chart", PdfChartKind.Line, "Monthly volume",
            "One series rises as the other falls across the reporting period.", ["A", "B"],
            [new("Incoming", [0, 1]), new("Outgoing", [1, 0])], "kg", detailed ? "da-DK" : "en-GB",
            -10, 18, "Synthetic operations series") { Style = Small };
        var document = Document(title,
            new PdfPage(Size(540, 552), [], Flow: new PdfPageFlow([
                Heading("bound-title", "Template title"), Text("bound-date", "Template date"),
                Text("bound-balance", "Template balance"),
                Image("bound-image", "raster-png", PdfImageFormat.Png, "Bound report tile", height: 85), details,
                table], new PdfInsets(33), "Quarterly packet", "Page {page} of {pages}")),
            Page(At(Heading("analytics", "Operations analysis", 2), 36, 36, 540, 32),
                At(chart, 36, 93, 540, 595)));
        var ledgerFields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("entry", PdfTemplateType.Text)
            .Add("depot", PdfTemplateType.Text).Add("units", PdfTemplateType.Decimal).Add("note", PdfTemplateType.Text);
        var trendFields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("month", PdfTemplateType.Text)
            .Add("in", PdfTemplateType.Decimal).Add("out", PdfTemplateType.Decimal);
        var template = new PdfTemplate(document,
        [
            new("title", PdfTemplateType.Text), new("date", PdfTemplateType.Date),
            new("balance", PdfTemplateType.Decimal, Default: new PdfTemplateNumber(1234.5m)),
            new("detail", PdfTemplateType.Boolean), new("tile", PdfTemplateType.Asset),
            new("ledger", PdfTemplateType.Rows, Fields: ledgerFields), new("trend", PdfTemplateType.Rows, Fields: trendFields)
        ],
        [
            new PdfBindText("bound-title", "title"), new PdfBindText("bound-date", "date", "dd MMMM yyyy", Prefix: "Period ending "),
            new PdfBindText("bound-balance", "balance", "#,##0.00", Prefix: "Reconciled balance: "),
            new PdfBindCondition("optional-details", "detail"), new PdfBindImage("bound-image", "tile"),
            new PdfBindRows("bound-table", "ledger", [new("entry"), new("depot"), new("units", "0"), new("note")]),
            new PdfBindChart("bound-chart", "trend", "month", ["in", "out"])
        ], detailed ? "da-DK" : "en-GB");
        var ledger = Enumerable.Range(1, rowCount).Select(index => ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("entry", new PdfTemplateText(Number(index))).Add("depot", new PdfTemplateText($"Depot {Number(index % 6 + 1)}"))
            .Add("units", new PdfTemplateNumber(13 * index))
            .Add("note", new PdfTemplateText(index % 4 == 0 ? "Check the dispatch count.\nCompare with the synthetic log." : "Count reconciled.")));
        var months = new[] { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul" };
        var trend = months.Select((month, index) => ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("month", new PdfTemplateText(month)).Add("in", new PdfTemplateNumber(-4 + index * 3))
            .Add("out", new PdfTemplateNumber(12 - index * 2)));
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("title", new PdfTemplateText(title)).Add("date", new PdfTemplateDate(new DateOnly(2025, 7, 31)))
            .Add("detail", new PdfTemplateFlag(detailed)).Add("tile", new PdfTemplateAsset(assets.Hash("raster-png-copy")))
            .Add("ledger", new PdfTemplateRows([.. ledger])).Add("trend", new PdfTemplateRows([.. trend])));
        return new StressCase(detailed ? "quarterly-template-expanded" : "quarterly-template-summary",
            "Canonical JSON and record reproduction, typed tables and charts, locale formatting, conditional content and selected assets.",
            document, MinimumPages: 3, Template: template, Data: data);
    }
}
