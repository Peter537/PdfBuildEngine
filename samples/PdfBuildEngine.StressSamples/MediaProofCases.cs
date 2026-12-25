using PdfBuildEngine;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateMediaProofs()
    {
        yield return RasterColors(moveCaption: false);
        yield return RasterColors(moveCaption: true);
        yield return LineChartPair();
        foreach (var rejected in InvalidChartControls())
            yield return rejected;
    }

    private static IEnumerable<StressCase> InvalidChartControls()
    {
        var valid = new PdfChart("invalid-chart", PdfChartKind.Bar, "Collections", "North falls below zero in January.",
            ["Jan", "Feb"], [new("North", [-2.5, 1.5]), new("South", [0, 4])], "kg", AxisMinimum: -4, AxisMaximum: 4);
        var invalidAxis = valid with { AxisMinimum = 5, AxisMaximum = 9 };
        yield return new("visual-chart-axis-rejection", "An axis that excludes the authored signed observations is rejected.",
            Document("Invalid chart axis", Sheet(PdfPageSize.Letter, At(invalidAxis, 20, 20, 540, 540))), ExpectedDiagnostic: "CHT001");
        yield return new("visual-chart-fit-rejection", "A valid chart in a box too small for its labels is rejected before output.",
            Document("Invalid chart placement", Sheet(PdfPageSize.Letter, At(valid, 20, 20, 540, 30))), ExpectedDiagnostic: "CHT002");
    }

    private static StressCase RasterColors(bool moveCaption)
    {
        var papers = new[] { new PdfColor(250, 245, 235), new PdfColor(46, 66, 79) };
        var pages = new List<PdfPage>();
        var samples = new List<RasterSample>();
        for (var i = 0; i < papers.Length; i++)
        {
            var key = FormattableString.Invariant($"{i}");
            var number = i + 1;
            var ground = papers[i];
            pages.Add(Sheet(Size(410, 331),
                TicketTitle($"title-{key}", i == 0 ? "Raster colors on light paper" : "Raster colors on dark paper",
                    23, 20, 362, 24),
                Band($"background-{key}", 24, 63, 362, 215, ground),
                At(Image($"raw-{key}", "alpha-bands-raw", PdfImageFormat.RawRgba), 30, 68, 128, 128),
                At(Image($"png-{key}", "alpha-bands-png", PdfImageFormat.Png), 178, 68, 128, 128),
                At(new PdfImage($"keyed-{key}", "visual-color-key", PdfImageFormat.Png,
                    "The left half is transparent and the right half is blue."), 30, 216, 100, 50),
                At(new PdfImage($"gray-{key}", "visual-jpeg-gray", PdfImageFormat.Jpeg,
                    "Neutral gray encoded as a single-component baseline image."), 149, 216, 100, 50),
                At(new PdfImage($"color-{key}", "visual-jpeg-color", PdfImageFormat.Jpeg,
                    "Neutral gray encoded as a three-component baseline image."), 268, 216, 100, 50),
                At(Text($"caption-{key}", "Top: raw RGBA and PNG. Bottom: a transparency key, grayscale JPEG, and three-component JPEG."),
                    24, moveCaption && i == 0 ? 264 : 292, 362, 32)));

            foreach (var origin in new[] { 30, 178 })
            {
                samples.Add(new(number, origin + 14, 134, ground));
                samples.Add(new(number, origin + 58, 134, Mix(new(126, 144, 88), ground, 128), Tolerance: 3));
                samples.Add(new(number, origin + 102, 134, new(192, 144, 196)));
                samples.Add(new(number, origin + 102, 86, new(192, 72, 88)));
            }
            samples.Add(new(number, 55, 243, ground));
            samples.Add(new(number, 105, 243, new(0, 0, 255)));
            samples.Add(new(number, 199, 241, new(128, 128, 128), Tolerance: 5));
            samples.Add(new(number, 318, 241, new(128, 128, 128), Tolerance: 5));
            samples.Add(new(number, 199, 208, ground));
        }
        pages.Add(Sheet(Size(410, 205),
            TicketTitle("twin-title", "Repeated and edited swatches", 23, 22, 362, 24),
            At(Swatch("original", "visual-twin"), 25, 62, 100, 100),
            At(Swatch("repeat", "visual-twin"), 155, 62, 100, 100),
            At(Swatch("edited", "visual-twin-edited"), 285, 62, 100, 100),
            At(Text("twin-caption", "The right swatch adds one blue level to the single source pixel."), 25, 175, 365, 19)));
        samples.Add(new(3, 75, 112, new(56, 104, 214), Tolerance: 0));
        samples.Add(new(3, 205, 112, new(56, 104, 214), Tolerance: 0));
        samples.Add(new(3, 335, 112, new(56, 104, 215), Tolerance: 0));
        var probe = new VerificationProbe(Fault: moveCaption ? "paint" : null, Ink: new(24, 298, 130, 16));
        return new(moveCaption ? "visual-raster-caption-fault" : "visual-raster-colors",
            "Alpha, a binary transparency key, baseline JPEG, and a single-pixel raster difference.",
            Document("Raster format and background comparison", [.. pages]), 3, Probe: probe, RasterSamples: [.. samples]);

        static PdfImage Swatch(string id, string asset) =>
            new(id, asset, PdfImageFormat.RawRgb, "A solid blue swatch.", Width: 1, Height: 1);

        static PdfColor Mix(PdfColor ink, PdfColor ground, int alpha)
        {
            byte Blend(byte a, byte b) => (byte)((a * alpha + b * (255 - alpha) + 127) / 255);
            return new(Blend(ink.Red, ground.Red), Blend(ink.Green, ground.Green), Blend(ink.Blue, ground.Blue));
        }
    }

    private static StressCase LineChartPair()
    {
        var chart = new PdfChart("lines", PdfChartKind.Line, "Materials by collection month",
            "North peaks in February at 3 kg and South peaks in March at 4 kg. The tables give the signed values in display order.",
            ["January", "February", "March", "April"],
            [new("North", [-2.5, 3, 1.5, -1]), new("South", [0, -4, 4, 2])], "kg",
            AxisMinimum: -4, AxisMaximum: 4, Caption: "Values are shown in kilograms.", FlowHeight: 220);
        var reflected = chart with
        {
            Id = "reverse",
            Categories = [.. chart.Categories.Reverse()],
            Series = [.. chart.Series.Select(series => series with { Values = [.. series.Values.Reverse()] })]
        };
        return new("visual-line-order", "Mirrored plot and reversed data rows, with tiny and extreme signed scales.",
            Document("Line chart category reversal",
                Sheet(PdfPageSize.Letter, At(chart, 30, 38, 552, 450)),
                Sheet(PdfPageSize.Letter, At(reflected, 30, 38, 552, 450)),
                Sheet(PdfPageSize.Letter, At(Scale("tiny", "Tiny signed range", 1e-120), 30, 38, 552, 450)),
                Sheet(PdfPageSize.Letter, At(Scale("extreme", "Extreme signed range", 1e120), 30, 38, 552, 450))), 4);

        static PdfChart Scale(string id, string title, double limit) =>
            new(id, PdfChartKind.Line, title, "Two series share the extreme values and separate at the central category.",
                ["Reduced operating shift", "Full service period", "Return inspection window"],
                [new("North collection", [-limit, 0, limit]), new("South collection", [-limit, limit / 2, limit])],
                "kg", AxisMinimum: -limit, AxisMaximum: limit, Caption: "The table preserves the signed values.");
    }
}
