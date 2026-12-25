using System.Collections.Immutable;
using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static readonly PdfPageSize A5 = MetricSize(148, 210);
    private static readonly PdfPageSize A6 = MetricSize(105, 148);
    private static readonly PdfPageSize A3Wide = MetricSize(420, 297);
    private static readonly PdfPageSize Legal = Size(612, 1008);
    private static readonly PdfColor Warm = new(250, 242, 226);
    private static readonly PdfColor Dust = new(237, 241, 247);

    private static readonly PdfStyle Compact = new() { FontSize = 8, LineSpacing = 1.2, ParagraphSpacing = 5 };
    private static readonly PdfStyle Amount = new() { Font = "body", FontSize = 11, Alignment = PdfTextAlignment.Right };
    private static readonly PdfStyle TableInk = new()
    {
        FontSize = 9, LineSpacing = 1.2, Padding = new PdfInsets(3), TableHeaderFill = Pale,
        BorderColor = new PdfColor(170, 188, 194), BorderWidth = 0.35
    };

    internal static IEnumerable<StressCase> CreateCorpus()
    {
        yield return new("refund-receipt", "58 mm thermal receipt with linked item and amount cells.", RefundReceipt());
        yield return new("credit-note", "Three VAT buckets with a credit and a zero-rated adjustment.", CreditNote());
        yield return new("remittance-slip", "A5 detachable remittance copy with partial payment and discount.", Remittance());
        yield return new("utility-bill", "Two-page utility bill with different units, a chart and an itemized statement.", UtilityBill(), 2);
        yield return new("trial-balance", "A3 landscape account table with 12 periods and 28 signed rows.", TrialBalance());
        yield return new("audit-register", "450 ordered audit records with short and multiline rows.", AuditRegister(), 11);
        yield return new("statement-batch", "100 labeled statements with account bookmarks and two page-number digit boundaries.", StatementBatch(), 100);
        yield return new("annual-report", "Seven-page annual report with mixed paper sizes and linked financial data.", AnnualReport(), 7);
        yield return new("insurance-policy", "US Legal declaration with a positioned sidebar beside flowing policy terms.", InsurancePolicy(), 3);

        yield return new("library-card", "54 by 86 mm two-sided library card with reciprocal destinations.", LibraryCard(), 2);
        yield return new("transit-alert", "Long narrow rider alert with a timetable and a line-segment diagram.", TransitAlert());
        yield return new("municipal-notice", "A6 bilingual notice with language spans and decomposed accents.", MunicipalNotice());
        yield return new("theatre-programme", "Letter landscape three-panel theatre programme.", TheatreProgramme());
        yield return new("assessment-packet", "Four-page assessment with answer rules, rubric and linked answer key.", AssessmentPacket(), 4);
        yield return new("arts-zine", "Eight A5 pages with matching visual, tagged and text-extraction order.", ArtsZine(), 8);
        yield return new("board-packet", "Board agenda, pagination artifacts and mixed-size decision exhibits.", BoardPacket(), 6);
        yield return new("contract-exhibits", "Legal contract with 18 exhibits and Roman clause labels.", ContractExhibits(), 20);
        yield return new("field-anthology", "6 by 9 inch book with continuous prose that crosses page boundaries.", FieldAnthology(), 90);
        yield return new("language-reference", "Multilingual specimen with typography, money and language-tagged text.", LanguageReference(), 2);

        yield return new("parcel-label", "4 by 6 inch address label with a synthetic routing stripe.", ParcelLabel());
        yield return new("dispatch-sheet", "Landscape floor plan with clipped route and dispatch manifest.", DispatchSheet(), 3);
        yield return new("maintenance-manual", "Six-page maintenance manual with diagrams, numbered procedures and parts.", MaintenanceManual(), 6);
        yield return new("engineering-plate", "A0 landscape engineering drawing with a 90-line grid and inset.", EngineeringPlate());
        yield return new("museum-catalogue", "Eight-page catalogue with repeated landscape and portrait image regions.", MuseumCatalogue(), 8);
        yield return new("graphic-proofs", "Square graphic proof with alpha, rotation, miter joins and path clipping.", GraphicProofs(), 3);
        yield return new("event-tickets", "Three short admissions tickets with counterfoils and rotated page dimensions.", EventTickets(), 3);
        yield return new("lab-poster", "A2 scientific poster with signed data and dense independent annotation.", LabPoster());
        yield return new("site-notebook", "Mixed-size site notebook with captions, foldout map and evidence index.", SiteNotebook(), 5);
        yield return new("wide-wayfinding", "Near-limit 196-inch strip with an asymmetric route and end labels.", WideWayfinding());
        yield return new("inventory-envelopes", "Nine compact envelopes with paired fixed and flowing content.", InventoryEnvelopes(), 9);

        yield return new("control-missing-alternative", "Expected rejection when a meaningful figure omits alternative text.",
            Document("Missing alternative control", Sheet(A6,
                At(new PdfFigure("icon", BoxPath(60, 25, Teal), ""), 12, 20, 80, 40))),
            ExpectedDiagnostic: "DEF005");
        yield return new("control-missing-link", "Expected rejection when an internal link has no target.",
            Document("Dangling link control", Sheet(A6, At(new PdfLink("link", "Read appendix", "absent"), 12, 20, 130, 24))),
            ExpectedDiagnostic: "DEF007");
        yield return new("control-unsupported-script", "Expected rejection for text outside the documented repertoire.",
            Document("Unsupported script control", Sheet(A6, At(Text("script", "\u6C34"), 12, 20, 130, 24))),
            ExpectedDiagnostic: "TXT002");
        yield return new("control-oversize-page", "Expected rejection for an axis above the 14,400-point page limit.",
            Document("Oversize page control", Sheet(Size(14_401, 250), At(Text("label", "Outside the page limit"), 10, 10, 200, 25))),
            ExpectedDiagnostic: "LAY004");
    }

    private static PdfPageSize MetricSize(double width, double height) =>
        new(PdfLength.FromMillimetres(width), PdfLength.FromMillimetres(height));

    private static PdfPage Sheet(PdfPageSize size, params PdfPlacement[] content) => new(size, [.. content]);

    private static PdfPage BookFlow(PdfPageSize size, string title, IEnumerable<PdfBlock> content, double margin = 38) =>
        new(size, [], Flow: new PdfPageFlow([.. content], new PdfInsets(margin), title, "{page} of {pages}"));

    private static PdfPlacement Band(string id, double x, double y, double width, double height, PdfColor color) =>
        At(new PdfArtifact(id, BoxPath(width, height, color)), x, y, width, height);

    private static PdfPlacement TicketTitle(string id, string title, double x, double y, double width, double size = 13) =>
        At(Heading(id, title) with { Style = new PdfStyle { FontSize = size } }, x, y, width, size * 1.4);

    private static PdfTable Rows(string id, string[] headings, IEnumerable<string[]> data, params PdfColumn[] columns) =>
        new(id, [.. headings], [.. data.Select(row => row.ToImmutableArray())], columns.Length == 0 ? default : [.. columns])
        { Style = TableInk };

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.InvariantCulture).Replace('-', '−');

    private static string Label(int value, string format = "00") => value.ToString(format, CultureInfo.InvariantCulture);

    private static PdfVectorPath Rule(double width, PdfColor color, bool dashed = false) =>
        new([PdfVectorStep.Move(0, 1), PdfVectorStep.Line(width, 1)], Stroke: color, StrokeWidth: 0.6,
            Dashes: dashed ? [4, 3] : default);

    private static PdfPlacement Divider(string id, double x, double y, double width, bool dashed = false) =>
        At(new PdfArtifact(id, Rule(width, Blue, dashed)), x, y, width, 3);
}
