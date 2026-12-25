using System.Collections.Immutable;
using System.Globalization;

namespace PdfBuildEngine.Samples;

internal static class Gallery
{
    private static readonly PdfColor Navy = new(25, 50, 67);
    private static readonly PdfColor Teal = new(20, 99, 100);
    private static readonly PdfColor Paper = new(255, 255, 255);

    internal static readonly IReadOnlyDictionary<string, Func<PdfDocument>> Recipes =
        new Dictionary<string, Func<PdfDocument>>(StringComparer.Ordinal)
        {
            ["invoice"] = Invoice,
            ["receipt"] = Receipt,
            ["shipping-label"] = ShippingLabel,
            ["annual-report"] = AnnualReport,
            ["field-manual"] = FieldManual,
            ["photo-inspection"] = () => PhotoInspection(false),
            ["catalogue"] = Catalogue,
            ["event-programme"] = EventProgramme,
            ["landscape-schedule"] = Schedule
        };

    private static PdfPageSize Millimetres(double width, double height) =>
        new(PdfLength.FromMillimetres(width), PdfLength.FromMillimetres(height));

    private static PdfDocument Flow(string title, PdfPageSize size, PdfInsets margins,
        ImmutableArray<PdfBlock> content, string? footer = null) =>
        new(title, "en-GB", "report-font", [new PdfPage(size, [], Flow: new PdfPageFlow(content, margins, Footer: footer))]);

    private static PdfHeading Title(string id, string text) =>
        new(id, 1, text) { Style = new PdfStyle { TextColor = Navy, FontSize = 22 } };

    private static PdfHeading Section(string id, string text) =>
        new(id, 2, text) { Style = new PdfStyle { TextColor = Teal, FontSize = 13 } };

    private static PdfParagraph Note(string id, string text) =>
        new(id, text) { Style = new PdfStyle { FontSize = 11, ParagraphSpacing = 9 } };

    private static PdfTable Table(string id, ImmutableArray<string> headers,
        ImmutableArray<ImmutableArray<string>> rows, ImmutableArray<PdfColumn> columns = default) =>
        new(id, headers, rows, columns)
        {
            Style = new PdfStyle
            {
                FontSize = 10.5, Padding = new PdfInsets(3, 5, 3, 5),
                TableHeaderFill = new(216, 233, 232), TableFill = new(247, 249, 249)
            }
        };

    private static PdfDocument Invoice() => Flow("Invoice HW-104", PdfPageSize.A4, new(54),
        [
            Title("invoice-title", "Invoice HW-104"),
            Note("from", "Harbour Workshop\n14 Harbour Lane\nInvoice date: 4 December 2026"),
            Note("bill-to", "Bill to: Alder Community Centre\nPayment due: 18 December 2026"),
            Section("invoice-items", "Work completed"),
            Table("invoice-lines", ["Description", "Quantity", "Amount"],
                [["Bench repair", "2", "EUR 120.00"], ["Replacement latch", "1", "EUR 18.00"],
                 ["Delivery", "1", "EUR 12.00"]],
                [PdfColumn.Weight(3), PdfColumn.Fixed(80), PdfColumn.Fixed(100) with { Alignment = PdfTextAlignment.Right }]),
            Section("invoice-total", "Amount due: EUR 150.00"),
            Note("invoice-payment", "Use invoice HW-104 as the payment reference.")
        ]);

    private static PdfDocument Receipt() => Flow("Receipt HW-221", Millimetres(80, 145), new(14),
        [
            Title("receipt-title", "Workshop receipt"),
            Note("receipt-id", "HW-221\n4 December 2026"),
            Table("receipt-lines", ["Item", "EUR"], [["Hinge set", "8.00"], ["Fixings", "2.50"]],
                [PdfColumn.Weight(), PdfColumn.Fixed(44) with { Alignment = PdfTextAlignment.Right }]),
            Section("receipt-total", "Paid EUR 10.50"),
            Note("receipt-method", "Card payment approved.\nKeep this receipt for returns.")
        ]);

    private static PdfDocument ShippingLabel() => new("Parcel HW-614", "en-GB", "report-font",
        [new PdfPage(Millimetres(100, 150),
        [
            new(Title("parcel-title", "Parcel HW-614"), new(20, 22, 240, 36)),
            new(Note("recipient", "SHIP TO\nAlex Reed\nAlder Community Centre\n6 Market Street\nBristol BS1 4QA"), new(20, 84, 240, 120)),
            new(Section("parcel-service", "Service: next working day"), new(20, 241, 240, 28)),
            new(Note("parcel-route", "Route B4 | Box 1 of 1 | 2.4 kg"), new(20, 280, 240, 32)),
            new(Note("parcel-return", "Return to Harbour Workshop\n14 Harbour Lane"), new(20, 349, 240, 55))
        ])]);

    private static PdfDocument AnnualReport()
    {
        var rows = Enumerable.Range(1, 225).Select(i => Row($"AR-{i:D3}",
            i % 2 == 0 ? "Tool lending" : "Repair clinic", i % 3 == 0 ? "North depot" : "South depot", $"{8 + i % 27}"));

        return Flow("Harbour Workshop annual report", PdfPageSize.A4, new(50, 52, 48, 52),
            [
                Title("report-title", "Harbour Workshop annual report"),
                Note("report-period", "Reporting year 2026 | Community operations"),
                new PdfLink("go-register", "Open the activity register", "activity-register"),
                Section("report-overview", "A year of practical repairs"),
                Note("report-overview-body", "This year we moved the weekly repair clinic into a shared community workshop. The new lease gave volunteers a place to sort equipment and gave visitors a regular time to bring items in. This report records the sessions that made up the year's programme."),
                Section("report-finance", "How we used the budget"),
                Note("report-finance-body", "The largest purchases were workbench lighting and replacement tool batteries. The committee compared rates from three suppliers before choosing the lighting fixtures. The remaining grant balance is reserved for spring training and replacement parts."),
                Section("report-outlook", "What changes next year"),
                Note("report-outlook-body", "The north and south depots will use the same sign-in sheet. Each depot will send its records at the end of the month. That should make it easier to arrange volunteers for busy periods and reconcile the annual totals."),
                Section("activity-register", "Activity register"),
                Note("activity-note", "One booking appears on each row. Group visits under one booking share a single reference."),
                Table("activity-table", ["Reference", "Programme", "Location", "Participants"], [.. rows],
                    [PdfColumn.Fixed(72), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Fixed(96) with { Alignment = PdfTextAlignment.Right }]),
                Section("report-close", "Review and approval"),
                Note("report-close-body", "The committee approved this record at the December meeting. Corrections can be sent to the coordinator with the affected booking reference."),
                new PdfLink("report-return", "Return to the report title", "report-title")
            ], "Harbour Workshop annual report | Page {page} of {pages}");
    }

    private static PdfDocument FieldManual()
    {
        var rows = Enumerable.Range(1, 225).Select(i => Row($"FM-{i:D3}",
            i % 3 == 0 ? "Check mounting bolts" : i % 2 == 0 ? "Check housing seal" : "Read panel label",
            i % 2 == 0 ? "Before servicing" : "At handover"));

        return Flow("Field manual", PdfPageSize.A4, new(50, 52, 48, 52),
            [
                Title("manual-title", "Field manual"),
                Note("manual-revision", "Housing inspection | Revision 3, December 2026"),
                new PdfLink("go-checklist", "Open the inspection checklist", "manual-checklist"),
                Section("manual-prepare", "Before arriving"),
                Note("manual-prepare-body", "Read the job card and confirm the equipment reference with the site contact. Pack a lamp, a ruler and an inspection card. Ask the site contact about access and agree on a place to record measurements before work starts."),
                Section("manual-check", "Inspect the housing"),
                Note("manual-check-body", "Start at the supply side and follow each seam in order. Record any mark wide enough to measure. Photograph the whole panel before photographing a close detail, and include the reference card in the second image."),
                Section("manual-record", "Record the condition"),
                Note("manual-record-body", "Write the inspection time and the equipment reference on the record. Where the panel cannot be reached, record the obstruction and arrange a follow-up visit. Keep the date of the missed inspection in the record."),
                Section("manual-checklist", "Inspection checklist"),
                Note("manual-legend", "Read each checkpoint against the job card. Use the reference when entering an exception."),
                Table("manual-table", ["Checkpoint", "Inspection action", "When"], [.. rows],
                    [PdfColumn.Fixed(88), PdfColumn.Weight(3), PdfColumn.Weight(2)]),
                Section("manual-close", "Handover complete"),
                Note("manual-close-body", "Ask the site contact to confirm receipt of the record and photographs. Attach the exception list if any checkpoints need a follow-up visit."),
                new PdfLink("manual-return", "Return to the manual title", "manual-title")
            ], "Field manual | Page {page} of {pages}");
    }

    internal const string PhotoCaption = "North housing - upper access plate";

    internal static PdfDocument PhotoInspection(bool hideCaption)
    {
        var check = new PdfVectorPath(
            [PdfVectorStep.Move(2, 8), PdfVectorStep.Line(6, 12), PdfVectorStep.Line(14, 3)],
            Stroke: Teal, StrokeWidth: 2);
        PdfImage Logo(string id) => new(id, "gallery-logo", PdfImageFormat.Png, IsDecorative: true);

        return new("Condition inspection R-17", "en-GB", "report-font",
            [
                new PdfPage(PdfPageSize.A4,
                [
                    new(Logo("logo-cover"), new(492, 36, 58, 34)),
                    new(Title("inspection-title", "Condition inspection R-17"), new(44, 44, 420, 42)),
                    new(Note("inspection-date", "4 December 2026 | Mill Street pump enclosure"), new(44, 93, 500, 35)),
                    new(new PdfImage("upper-photo", "gallery-upper", PdfImageFormat.Jpeg,
                        "A brass nameplate beside the upper housing seam.", PhotoCaption)
                        { Style = hideCaption ? new PdfStyle { TextColor = Paper } : null },
                        new(44, 145, 507, 302)),
                    new(new PdfFigure("inspection-status-icon", check, "Inspection signed off."), new(44, 480, 20, 20)),
                    new(Section("inspection-status", "Inspection status: signed off"), new(74, 479, 460, 28)),
                    new(Note("inspection-summary", "The access plate is secure. The seam needs cleaning during the next planned service."), new(44, 526, 507, 64)),
                    new(new PdfLink("inspection-detail-link", "Open lower seam detail", "lower-inspection"), new(44, 619, 240, 22))
                ]),
                new PdfPage(PdfPageSize.A4,
                [
                    new(Logo("logo-detail"), new(492, 36, 58, 34)),
                    new(Section("lower-inspection", "Lower seam detail"), new(44, 48, 405, 28)),
                    new(new PdfImage("lower-photo", "gallery-lower", PdfImageFormat.Jpeg,
                        "The lower housing seam beside two dark fasteners.", "South housing - lower seam"),
                        new(44, 93, 507, 323)),
                    new(new PdfImage("fastener-diagram", "gallery-diagram", PdfImageFormat.Png,
                        "A transparent diagram highlighting the two fastener positions.", "Fastener positions"),
                        new(44, 447, 186, 128)),
                    new(Note("detail-note", "Check both fasteners at the next service. The marks in the diagram show where to place the inspection light."), new(256, 463, 287, 85)),
                    new(new PdfLink("inspection-back", "Return to inspection summary", "inspection-title"), new(44, 619, 260, 22))
                ])
            ]);
    }

    private static PdfDocument Catalogue() => Flow("Small objects catalogue", Millimetres(148, 210), new(34),
        [
            Title("catalogue-title", "Small objects catalogue"),
            Note("catalogue-intro", "Three objects from the local workshop collection."),
            Section("catalogue-one", "01 | Brass door plate"),
            Note("catalogue-one-body", "The plate came from a repair shop on the harbour. The old screw holes show that it was fitted twice."),
            Section("catalogue-two", "02 | Beech handle"),
            Note("catalogue-two-body", "The dark patch near the end records where the former owner gripped the handle."),
            Section("catalogue-three", "03 | Copper shim"),
            Note("catalogue-three-body", "A thin shim kept a loose bearing in place. The folded edge made it easier to remove."),
            Note("catalogue-credit", "Collection reference: HW-26-03.")
        ]);

    private static PdfDocument EventProgramme() => Flow("Winter repair fair programme", PdfPageSize.Letter, new(48),
        [
            Title("event-title", "Winter repair fair"),
            Note("event-date", "Saturday 12 December | Harbour Workshop | Doors open at 9:45 am"),
            Section("event-sessions", "Today's programme"),
            Table("event-table", ["Time", "Session", "Room"], [
                ["10:00", "Welcome and safety briefing", "Main hall"],
                ["10:40", "Hand tools clinic", "Bench room"],
                ["12:00", "Lunch and open questions", "Main hall"],
                ["13:30", "Repair demonstration", "Bench room"]]),
            Section("event-access", "Visitor information"),
            Note("event-access-body", "The north entrance has step-free access. A volunteer at reception can direct you to either room.")
        ]);

    private static PdfDocument Schedule() => Flow("Workshop shift schedule", PdfPageSize.A4.Rotate(), new(42),
        [
            Title("schedule-title", "Workshop shift schedule"),
            Note("schedule-period", "Week beginning 7 December 2026 | South depot"),
            Table("schedule-table", ["Session", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"],
                [["Morning", "Alex", "Jordan", "Morgan", "Sam", "Taylor"],
                 ["Afternoon", "Taylor", "Sam", "Alex", "Jordan", "Morgan"],
                 ["Closing check", "Morgan", "Alex", "Sam", "Taylor", "Jordan"]]),
            Note("schedule-contact", "Report a change to the depot coordinator before the day of the shift.")
        ]);

    private static ImmutableArray<string> Row(FormattableString id, string second, string third,
        FormattableString? fourth = null) => fourth is null
        ? [id.ToString(CultureInfo.InvariantCulture), second, third]
        : [id.ToString(CultureInfo.InvariantCulture), second, third, fourth.ToString(CultureInfo.InvariantCulture)];
}
