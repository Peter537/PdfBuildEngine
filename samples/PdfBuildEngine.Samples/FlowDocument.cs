using PdfBuildEngine;

namespace PdfBuildEngine.Samples;

internal static class FlowDocument
{
    internal static PdfDocument Create() => PdfDocument.Create("Warehouse counts", "en-GB", "report-font", document =>
        document.Page(new PdfPageSize(PdfLength.FromPoints(240), PdfLength.FromPoints(200)), page => page
            .Place(new PdfArtifact("decoration", new PdfVectorPath(
                [PdfVectorStep.Move(1, 1), PdfVectorStep.Line(10, 1), PdfVectorStep.Line(10, 10), PdfVectorStep.Close()],
                Fill: new PdfColor(20, 85, 140))), new(216, 8, 15, 15))
            .Flow(new PdfPageFlow(
                [new PdfHeading("heading", 1, "Warehouse counts"),
                 new PdfParagraph("overview", "Stock counts are measured at the end of each shift. The table includes every shelf."),
                 new PdfTable("counts", ["Shelf", "Units"],
                     [.. Enumerable.Range(1, 12).Select(i => System.Collections.Immutable.ImmutableArray.Create(
                         FormattableString.Invariant($"Shelf {i}"), (i * 7).ToString(System.Globalization.CultureInfo.InvariantCulture)))],
                     [PdfColumn.Weight(3), PdfColumn.Fixed(45)])],
                new PdfInsets(18), Footer: "Page {page} of {pages}"))));
}
