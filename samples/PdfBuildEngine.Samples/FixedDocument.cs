using System.Collections.Immutable;

namespace PdfBuildEngine.Samples;

internal static class FixedDocument
{
    private const string Title = "Monthly inventory";
    private const string Language = "en-GB";
    private const string Font = "report-font";
    private static readonly ImmutableArray<string> Order = ["heading", "description", "items", "table", "figure", "top", "site"];

    internal static PdfDocument Typed() => new(Title, Language, Font,
        [new PdfPage(PdfPageSize.A4, Placements(), Order)]);

    internal static PdfDocument Fluent() => PdfDocument.Create(Title, Language, Font, document =>
        document.Page(PdfPageSize.A4, page =>
        {
            foreach (var placement in Placements())
                page.Place(placement.Block, placement.Box);
            page.ReadingOrder(Order.ToArray());
        }));

    private static ImmutableArray<PdfPlacement> Placements()
    {
        var symbol = new PdfVectorPath(
            [new(PdfVectorOperator.Move, 4, 4), new(PdfVectorOperator.Line, 24, 4),
             new(PdfVectorOperator.Line, 24, 24), new(PdfVectorOperator.Close, 0, 0)],
            Fill: new PdfColor(25, 90, 140));
        return
        [
            new(new PdfTable("table", ["Product", "Count"], [["Paper", "12"], ["Karton", "8"]]), new(36, 126, 350, 60)),
            new(new PdfArtifact("trim", symbol), new(540, 30, 30, 30)),
            new(new PdfHeading("heading", 1, "Inventory"), new(36, 36, 350, 25)),
            new(new PdfParagraph("description", [new("Status: "), new("På lager", "da-DK"), new(". Updated.")]), new(36, 70, 350, 18)),
            new(new PdfList("items", [new("1.", "Counted"), new("2.", "Filed")], PdfListNumbering.Decimal), new(36, 90, 350, 34)),
            new(new PdfFigure("figure", symbol, "Triangle marking the confirmed count.", "Confirmation marker"), new(36, 205, 350, 50)),
            new(new PdfLink("top", "Back to heading", "heading"), new(36, 266, 105, 15)),
            new(new PdfLink("site", "Inventory guidance", "https://example.com/report", true), new(36, 287, 110, 15))
        ];
    }
}
