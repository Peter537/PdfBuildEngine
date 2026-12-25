using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateReleaseLocalizationCases()
    {
        yield return Localized("release-locale-en", "en-GB", "en-GB", null, null);
        yield return Localized("release-locale-da", "da-DK", "da-DK", null, null);
        yield return Localized("release-locale-fr", "fr-FR", "en-GB", "Catégorie", new("Validé", "À revoir", "fr-FR"));

        var good = Localized("release-locale-invalid-template", "en-GB", "en-GB", null, null);
        yield return good with { Template = good.Template! with { Culture = "zz-ZZ" }, ExpectedDiagnostic = "TPL001" };
        var chart = Chart("zz-ZZ", null);
        yield return new("release-locale-invalid-chart", "Reject an unsupported formatting culture before writing.",
            Document("Unavailable chart culture", Page(At(chart, 36, 36, 540, 380))), ExpectedDiagnostic: "CHT001");
    }

    private static StressCase Localized(string id, string culture, string language, string? category, PdfTemplateBooleanLabels? labels)
    {
        var document = new PdfDocument("Monthly inspection", language, "body",
            [
                Page(At(Heading("summary", "Monthly inspection"), 36, 34, 540, 29),
                    At(Text("date", ""), 36, 74, 300, 24),
                    At(Heading("review", "Review", 2), 36, 108, 300, 24),
                    At(new PdfTable("entries", ["Amount", "Review", "Row override", "Inherit"], []), 36, 152, 540, 130),
                    At(new PdfLink("open", "Open the calibration record", "calibration"), 36, 307, 310, 24)) with { Label = "Summary" },
                Page(At(Heading("calibration", "Calibration record", 2), 36, 40, 540, 28),
                    At(Chart(culture, category), 36, 82, 540, 330),
                    At(new PdfLink("return", "Return to the monthly inspection", "summary"), 36, 437, 315, 24)) with { Label = "Calibration" }
            ], Theme);
        var fields = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("amount", PdfTemplateType.Decimal)
            .Add("status", PdfTemplateType.Boolean).Add("override", PdfTemplateType.Text).Add("inherit", PdfTemplateType.Text);
        var template = new PdfTemplate(document,
            [new("date", PdfTemplateType.Date), new("status", PdfTemplateType.Boolean), new("data", PdfTemplateType.Rows, Fields: fields)],
            [
                new PdfBindText("date", "date", "dd MMMM yyyy", Prefix: "Date: "),
                new PdfBindText("review", "status", Prefix: "Review: "),
                new PdfBindRows("entries", "data",
                    [new("amount", "0.00"), new("status"), new("status") { LanguageField = "override" },
                        new("status") { LanguageField = "inherit" }]),
            ], culture) { BooleanLabels = labels };
        var inputs = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("date", new PdfTemplateDate(new DateOnly(2026, 3, 15)))
            .Add("status", new PdfTemplateFlag(true))
            .Add("data", new PdfTemplateRows([Entry(-12.50m, true), Entry(9.25m, false)])));
        return new(id, "Compare authored dates, signed amounts, language tags, and chart graduations.", document,
            MinimumPages: 2, Template: template, Data: inputs);
    }

    private static PdfChart Chart(string culture, string? category) =>
        new("curve", PdfChartKind.Line, "Humidity readings", "Humidity changes from negative to positive.",
            ["April", "May"], [new("Change", [-1.25, 1.25])], Culture: culture, AxisMinimum: -2.5, AxisMaximum: 2.5)
        {
            CategoryHeading = category,
            CategoryHeadingLanguage = category is null ? null : "fr-FR"
        };

    private static ImmutableDictionary<string, PdfTemplateValue> Entry(decimal amount, bool status)
        => ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("amount", new PdfTemplateNumber(amount))
            .Add("status", new PdfTemplateFlag(status))
            .Add("override", new PdfTemplateText("fr-CA"))
            .Add("inherit", new PdfTemplateText(""));
}
