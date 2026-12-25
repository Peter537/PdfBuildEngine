using System.Collections.Immutable;
using PdfBuildEngine;
using PdfBuildEngine.Tests;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateChartPrecisionCases()
    {
        var chart = new PdfChart("responses", PdfChartKind.Line, "Calibration response",
            "The table gives the exact readings for each calibration.", ["Initial"], [new("Reading", [0])],
            AxisMinimum: -0.2, AxisMaximum: 0.2);
        var skeleton = new PdfDocument("Calibration ledger and chart", "da-DK", "body",
            [Sheet(PdfPageSize.Letter,
                At(Heading("calibration", "Calibration ledger and chart"), 36, 34, 540, 30),
                At(new PdfTable("ledger", ["ID", "Exact reading"], []), 36, 82, 540, 150),
                At(chart, 36, 248, 540, 420)) with { Label = "Calibration" }]);
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty
            .Add("id", PdfTemplateType.Text).Add("reading", PdfTemplateType.Decimal);
        var template = new PdfTemplate(skeleton, [new("rows", PdfTemplateType.Rows, Fields: fields)],
            [new PdfBindRows("ledger", "rows", [new("id"), new("reading")]), new PdfBindChart("responses", "rows", "id", ["reading"])],
            "da-DK");
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("rows", new PdfTemplateRows([
                Row("CAL-A", 0.1000000000000000000000000001m), Row("CAL-B", 0.1000000000000000000000000002m),
                Row("CAL-C", -0.1000000000000000000000000003m), Row("CAL-D", 0.125m),
                Row("CAL-E", 0.0000000000000000000000000001m), Row("CAL-F", -0.0000000000000000000000000001m)
            ])));
        var original = new StressCase("precision-calibration", "A saved ledger and chart share source readings beyond double precision.",
            skeleton, Template: template, Data: data);
        yield return original;
        yield return original with { Id = "precision-calibration-replay", FreshReplay = true };
        yield return new("precision-calibration-bound", "The standalone bound definition is saved, loaded and rendered with exact readings.",
            PdfTemplateBinder.Bind(template, data).Document, VerifyArchive: true);

        static ImmutableDictionary<string, PdfTemplateValue> Row(string id, decimal reading) =>
            ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("id", new PdfTemplateText(id))
                .Add("reading", new PdfTemplateNumber(reading));
    }

    internal static IReadOnlyDictionary<int, List<string>> VerifyChartPrecision(PdfInspector pdf)
    {
        var reading = new BusinessReadback(pdf);
        var tables = reading.Root.Descendants("/Table").ToArray();
        string[][] rows =
        [
            ["CAL-A", "0,1000000000000000000000000001"],
            ["CAL-B", "0,1000000000000000000000000002"],
            ["CAL-C", "-0,1000000000000000000000000003"],
            ["CAL-D", "0,125"],
            ["CAL-E", "0,0000000000000000000000000001"],
            ["CAL-F", "-0,0000000000000000000000000001"]
        ];
        if (reading.Pages.Length != 1 || tables.Length != 2)
            throw new InvalidDataException("The calibration chart and ledger must occupy one page and contain two tagged tables.");
        for (var index = 0; index < tables.Length; index++)
        {
            var table = tables[index];
            string[] header = index == 0 ? ["ID", "Exact reading"] : ["Kategori", "Reading"];
            if (table.Children.Length != rows.Length + 1 ||
                !table.Children[0].Children.Select(cell => cell.Value.Text).SequenceEqual(header) ||
                !table.Children.Skip(1).Select(row => row.Children.Select(cell => cell.Value.Text))
                    .Zip(rows).All(pair => pair.First.SequenceEqual(pair.Second)))
                throw new InvalidDataException("The calibration table differs from the authored decimal readings.");
        }

        return new Dictionary<int, List<string>> { [0] = [.. rows.Select(row => string.Concat(row))] };
    }
}
