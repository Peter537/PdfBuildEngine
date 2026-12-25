namespace PdfBuildEngine.Samples;

internal static class MediaDocument
{
    internal static ReadOnlyMemory<byte> Swatch { get; } = new byte[]
    {
        180, 35, 20, 255, 240, 170, 35, 128,
        39, 150, 98, 200, 70, 110, 195, 32
    };

    internal static PdfDocument Create() => PdfDocument.Create("Collection results", "en-GB", "report-font", document =>
        document.Page(PdfPageSize.Letter, page => page
            .Place(new PdfHeading("heading", 1, "Collection results"), new(36, 36, 540, 25))
            .Place(new PdfImage("image", "owned-swatch", PdfImageFormat.RawRgba,
                "A four-color grid showing four levels of opacity.", "Opacity sample", Width: 2, Height: 2), new(36, 70, 120, 110))
            .Place(new PdfChart("chart", PdfChartKind.Bar, "Collection by depot",
                "North starts below zero and both depots rise. South reaches four kg in February.",
                ["Jan", "Feb"], [new("North", [-2.5, 1.5]), new("South", [0, 4])], "kg",
                AxisMinimum: -4, AxisMaximum: 4, Caption: "Depot totals"), new(36, 200, 540, 330))));
}
