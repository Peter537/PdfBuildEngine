using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static PdfDocument VectorSurvey()
    {
        var profile = new PdfVectorPath(
            [PdfVectorStep.Move(0, 97), PdfVectorStep.Cubic(43, 15, 102, 10, 146, 45),
             PdfVectorStep.Cubic(175, 82, 220, 35, 250, 70), PdfVectorStep.Line(250, 105), PdfVectorStep.Close()],
            Fill: new(155, 212, 200), Stroke: Teal, StrokeWidth: 4, Opacity: 0.83,
            Transform: new(1, 0.14, -0.12, 0.92, 12, 7), Clip: new(4, 10, 238, 107));
        var reflected = profile with
        {
            Fill = new PdfColor(218, 230, 253), Stroke = Blue, Dashes = [10, 4, 1, 4],
            Transform = new PdfTransform(-0.9, 0.12, 0.12, 1.12, 255, 14)
        };
        var card = new PdfSection("vector-sheet",
        [
            At(Heading("trace-label", "Profile and reflection", 2), 12, 9, 500, 25),
            At(new PdfFigure("profile", profile, "A curved profile within its local clip.", "Transformed original"), 12, 51, 258, 163),
            At(new PdfFigure("reflection", reflected, "A reflected curve drawn with a dash pattern.", "Reflected and dashed"), 278, 51, 256, 163),
            At(Text("vector-notes", "The two placements deliberately use different matrices, clip boundaries and opacity."), 12, 235, 510, 39)
        ]);
        return Document("Vector survey and clipping", Page(
            At(Heading("vector-title", "Vector survey and clipping"), 36, 36, 540, 34),
            At(new PdfArtifact("card-bg", BoxPath(540, 295, new PdfColor(243, 249, 249))), 36, 85, 540, 295),
            At(card, 36, 85, 540, 295),
            At(new PdfList("vector-legend", [new("1", "Match the curves to their captions."),
                new("2", "Check that no paint crosses the outer boxes."),
                new("3", "Compare the outlined and filled edges.")], PdfListNumbering.Decimal), 42, 409, 515, 100)));
    }

    private static PdfDocument RasterAtlas()
    {
        var first = Page(
            At(Heading("atlas", "Raster atlas and alpha"), 36, 36, 540, 34),
            At(Text("atlas-intro", "The two alpha encodings use the same synthetic pixels. The tiles fit differently shaped boxes."), 36, 80, 540, 38),
            At(new PdfArtifact("image-ground", BoxPath(540, 202, Pale)), 36, 128, 540, 202),
            At(Image("rgb", "raster-rgb", PdfImageFormat.RawRgb, "Opaque RGB"), 49, 144, 146, 156),
            At(Image("rgba", "raster-alpha", PdfImageFormat.RawRgba, "Raw RGBA"), 215, 144, 150, 156),
            At(Image("png", "raster-png", PdfImageFormat.Png, "Compressed PNG"), 389, 144, 162, 156),
            At(new PdfTable("image-index", ["Tile", "Expected behavior"], [
                ["RGB", "Full opacity from left to right."], ["Raw RGBA", "Mask increases from transparent to opaque."],
                ["PNG", "Same appearance as the raw RGBA tile."]]) { StyleName = "matrix" }, 36, 360, 540, 160));
        var second = new PdfPage(Landscape,
        [
            At(Heading("repeat-label", "Repeated tiles", 2), 36, 36, 720, 30),
            At(Image("wide-png", "raster-png", PdfImageFormat.Png, "Wide allocation"), 36, 91, 360, 132),
            At(Image("tall-png", "raster-png-copy", PdfImageFormat.Png, "Tall allocation"), 425, 91, 114, 300),
            At(new PdfImage("decorative-tile", "raster-png", PdfImageFormat.Png, IsDecorative: true), 582, 91, 145, 145),
            At(Text("repeat-context", "The wide and tall tiles retain their aspect ratio; the last tile is decorative."), 36, 390, 382, 45)
        ]);
        return Document("Raster atlas and alpha", first, second);
    }

    private static PdfDocument ChartPage(bool line)
    {
        var title = line ? "Coincident monitoring series" : "Signed depot movement";
        var categories = line
            ? ImmutableArray.Create("Jan", "Feb", "Mar", "Apr", "Maj", "Jun", "Jul")
            : ImmutableArray.Create("January", "February", "March", "April", "May", "June");
        var series = line
            ? Enumerable.Range(0, 8).Select(index => new PdfChartSeries($"S{Number(index + 1)}",
                index % 3 == 0 ? [-3.5, -1, 0, 3, 2.4, 1, 5] : [-3.5, -1, 0, 3, 2.4, 1, 4.25])).ToImmutableArray()
            : ImmutableArray.Create(
                new PdfChartSeries("North", [-8, 1, 5, 0, 11, -3]),
                new PdfChartSeries("South", [4, -2, 8, 3, -7, 1.2]),
                new PdfChartSeries("East", [0, 8, -5, 4, 2, -2]),
                new PdfChartSeries("West", [-5, -3, 0, 7, 4, 9]));
        var chart = new PdfChart("comparison", line ? PdfChartKind.Line : PdfChartKind.Bar, title,
            line ? "All eight series coincide from January through June. In July, three reach 5 kg and five reach 4.25 kg."
                 : "Signed movements are grouped by month around an explicit zero baseline.",
            categories, series, "kg", line ? "da-DK" : "en-GB", -10, 12, "The values are synthetic.") { Style = Small };
        return Document(title, Page(At(Heading("chart-label", title), 36, 36, 540, 34),
            At(Text("chart-intro", "The chart shares an axis and includes the complete underlying values below the plot."), 36, 77, 540, 35),
            At(chart, 36, 124, 540, 590)));
    }

    private static PdfDocument TinyScale()
    {
        var chart = new PdfChart("precision-chart", PdfChartKind.Line, "Micro-scale comparison",
            "Series A rises by one millionth of a metre per category and series B falls by the same amount. They meet at the middle category.",
            ["Start", "Middle", "End"], [new("A", [0.000001, 0.000002, 0.000003]), new("B", [0.000003, 0.000002, 0.000001])],
            "m", AxisMinimum: 0, AxisMaximum: 0.000004, Caption: "Both series measure two millionths of a metre at the middle category.") { Style = Small };
        return Document("Micro-scale comparison", Page(At(Heading("micro", "Micro-scale comparison"), 36, 36, 540, 34),
            At(Text("micro-legend", "The measurements range from one millionth to three millionths of a metre."), 36, 78, 530, 38),
            At(chart, 36, 128, 540, 420)));
    }

    private static PdfDocument FlowStroke()
    {
        var rule = new PdfVectorPath([PdfVectorStep.Move(15, 30), PdfVectorStep.Line(135, 30)], Stroke: Amber, StrokeWidth: 12);
        var size = Size(416, 330);
        var flowing = new PdfPage(size, [], Flow: new PdfPageFlow(
        [
            Heading("stroke", "Stroke comparison"),
            Text("flow-label", "Flowed rule. The declared stroke is twelve points wide."),
            new PdfArtifact("flow-rule", rule),
            Text("flow-after", "This paragraph follows the rule in the same flow.")
        ], new PdfInsets(36)));
        var fixedPage = new PdfPage(size,
        [
            At(Heading("fixed-title", "Positioned control", 2), 36, 36, 344, 34),
            At(Text("fixed-label", "Positioned rule. The path and twelve-point stroke match page one."), 36, 81, 344, 40),
            At(new PdfArtifact("fixed-rule", rule), 36, 130, 160, 60),
            At(Text("fixed-after", "The positioned box leaves room on both sides of the path."), 36, 199, 344, 40)
        ]);
        return Document("Stroke comparison", flowing, fixedPage);
    }

    private static PdfDocument ExactFitStrokes(bool dashed)
    {
        var strokes = dashed
            ? new (string Id, PdfVectorPath Path, double Height)[]
            {
                ("dashed-corner", new([PdfVectorStep.Move(20, 20), PdfVectorStep.Line(80, 100), PdfVectorStep.Line(140, 20)],
                    Stroke: Amber, StrokeWidth: 10, Dashes: [50, 170]), 63),
                ("dashed-arch", new([PdfVectorStep.Move(15, 20), PdfVectorStep.Cubic(15, 52, 47, 52, 47, 20)],
                    Stroke: Amber, StrokeWidth: 12, Dashes: [19, 26]), 41.6),
                ("dashed-seam", new([PdfVectorStep.Move(80, 100), PdfVectorStep.Line(20, 20), PdfVectorStep.Line(140, 20),
                    PdfVectorStep.Close()], Stroke: Amber, StrokeWidth: 10, Dashes: [80, 80]), 103),
                ("curve-line-boundary", new([PdfVectorStep.Move(100, 80), PdfVectorStep.Cubic(88, 64, 72, 76, 84, 92),
                    PdfVectorStep.Line(144, 12)], Stroke: Amber, StrokeWidth: 10, Dashes: [20, 20]), 95)
            }
            : new (string Id, PdfVectorPath Path, double Height)[]
            {
                ("cubic-s", new([PdfVectorStep.Move(10, 0), PdfVectorStep.Cubic(10, 100, 110, 0, 110, 100)],
                    Stroke: Amber, StrokeWidth: 12), 100),
                ("cubic-arch", new([PdfVectorStep.Move(15, 20), PdfVectorStep.Cubic(15, 100, 115, 100, 115, 20)],
                    Stroke: Amber, StrokeWidth: 12), 86)
            };

        var pages = new List<PdfPage>();
        foreach (var (id, path, height) in strokes)
        {
            pages.Add(new PdfPage(Size(180, height + 20), [], Flow: new PdfPageFlow(
                [new PdfArtifact(id + "-flow", path)], new PdfInsets(10))));
            pages.Add(new PdfPage(Size(180, 140),
                [At(new PdfArtifact(id + "-control", path), 10, 10, 160, 120)]));
        }
        return Document(dashed ? "Exact-fit dashed strokes" : "Exact-fit curved strokes", [.. pages]);
    }

    private static PdfDocument Caption(bool newline, bool image = false)
    {
        var caption = newline ? "First line\nSecond line" : "First line  Second line";
        PdfBlock figure = image ? Image("caption-probe", "raster-png", PdfImageFormat.Png, caption)
            : new PdfFigure("caption-probe", BoxPath(120, 75, Teal), "A teal rectangle.", caption);
        return Document("Caption comparison", Page(
            At(Heading("caption-title", "Caption comparison"), 36, 36, 540, 34),
            At(Text("caption-lead", "The figure uses a 250 by 150 point box. The two variants differ only in the caption separator."),
                36, 77, 510, 45),
            At(figure, 36, 135, 250, 150),
            At(Text("caption-after", "This paragraph starts below the figure allocation."), 36, 313, 505, 38)));
    }
}
