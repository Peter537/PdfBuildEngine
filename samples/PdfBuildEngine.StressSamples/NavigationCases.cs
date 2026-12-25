using PdfBuildEngine;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IReadOnlyDictionary<string, VerificationPoint>? NavigationWitnesses(string id) => id switch
    {
        "nav-site-audit" => SiteAuditWitnesses(),
        "nav-service-decisions" => ServiceDecisionWitnesses(),
        "nav-inspection-annexes" => InspectionAnnexWitnesses(),
        "nav-hearing-digest" => HearingDigestWitnesses(),
        "business-pickup-account" or "business-pickup-sign-fault" => new Dictionary<string, VerificationPoint>
        {
            ["pickup-index"] = new(1, 18, 342), ["pickup-balance"] = new(1, 18, 112)
        },
        "business-shipment-foldout" or "business-foldout-amount-fault" or "business-foldout-clip-fault" =>
            new Dictionary<string, VerificationPoint>
            {
                ["foldout-cover"] = new(1, 30, 756), ["foldout-table"] = new(2, 24, 204),
                ["foldout-approved"] = new(4, 30, 692), ["foldout-held"] = new(4, 320, 692)
            },
        "pagination-valve-audit-298" => ValveWitnesses(298),
        "pagination-valve-audit-299" or "pagination-valve-audit-299-amount-fault" or
            "pagination-valve-audit-299-destination-fault" or "pagination-valve-audit-299-row-order-fault" => ValveWitnesses(299),
        "pagination-serialized-kept-heading" => new Dictionary<string, VerificationPoint>
        {
            ["kept-title"] = new(2, 3.85, 40), ["fresh-title"] = new(4, 3.85, 31.500003), ["shifted-title"] = new(6, 3.85, 52.400002)
        },
        "type-collection-appointment" or "type-collection-separator-fault" => new Dictionary<string, VerificationPoint>
        {
            ["appointment-index"] = new(1, 18, 204), ["collection-instructions"] = new(2, 18, 102)
        },
        _ => null
    };

    private static Dictionary<string, VerificationPoint> SiteAuditWitnesses()
    {
        var points = new Dictionary<string, VerificationPoint> { ["audit"] = new(1, 36, 468) };
        foreach (var (id, x) in new[] { ("gate", 36), ("bay", 391), ("roof", 746) })
        {
            points.Add(id + "-station", new(1, x, 326));
            points.Add(id + "-review", new(1, x, 281));
            points.Add(id + "-evidence", new(1, x, 208));
        }
        return points;
    }

    private static Dictionary<string, VerificationPoint> ServiceDecisionWitnesses()
    {
        var points = new Dictionary<string, VerificationPoint>();
        FlowWitnesses(points, 1, 30, 440, [("service-index", 24.4m)]);
        FlowWitnesses(points, 2, 32, 670,
        [
            ("north", 17.08m), ("north-decision", 13.42m), (null, 17.2m),
            ("north-evidence", 19.52m), (null, 17.2m), ("north-exceptions", 19.52m), (null, 17.2m),
            ("north-escalation", 19.52m), (null, 17.2m), (null, 12.2m),
            ("south", 17.08m), ("south-decision", 13.42m), (null, 17.2m),
            ("south-evidence", 19.52m), (null, 17.2m), ("south-exceptions", 19.52m), (null, 17.2m),
            ("south-escalation", 19.52m)
        ]);
        return points;
    }

    private static Dictionary<string, VerificationPoint> InspectionAnnexWitnesses()
    {
        var points = new Dictionary<string, VerificationPoint>();
        FlowWitnesses(points, 1, 28, 380, [("annex-index", 24.4m)]);
        Annex(2, "tunnel", 430);
        Annex(3, "yard", 385);
        return points;

        void Annex(int page, string id, int height) => FlowWitnesses(points, page, 28, height,
        [
            (id, 24.4m), (null, 12.2m), (id + "-exceptions", 17.08m), (null, 17.2m),
            (id + "-evidence", 13.42m), (id + "-source", 19.52m)
        ]);
    }

    private static Dictionary<string, VerificationPoint> HearingDigestWitnesses()
    {
        var points = new Dictionary<string, VerificationPoint>();
        FlowWitnesses(points, 1, 28, 700,
        [
            ("digest", 24.4m), (null, 48.8m), ("hearing-b", 17.08m),
            ("b06", 13.42m), (null, 17.2m), ("b06-record", 19.52m), (null, 17.2m),
            ("b11", 13.42m), (null, 17.2m), ("b11-record", 19.52m), (null, 17.2m),
            ("hearing-c", 17.08m),
            ("c14", 13.42m), (null, 17.2m), ("c14-record", 19.52m), (null, 17.2m),
            ("c19", 13.42m), (null, 17.2m), ("c19-record", 19.52m)
        ]);
        return points;
    }

    // The authored schedules use one line in each running header and body row.
    private static void FlowWitnesses(Dictionary<string, VerificationPoint> points, int page, int margin, int height,
        (string? Id, decimal Advance)[] rows)
    {
        var top = height - margin - 12.2m;
        foreach (var (id, advance) in rows)
        {
            if (id is not null)
                points.Add(id, new(page, margin, (double)top));
            top -= advance;
        }
    }

    internal static IEnumerable<StressCase> CreateNavigationCases()
    {
        yield return new("nav-site-audit", "Three fixed columns share bookmark titles and vertical coordinates, with links between columns.",
            SiteAuditNavigation(), VerifyArchive: true);
        yield return new("nav-service-decisions", "A flow index jumps to two branches of identical headings through level six on the same page.",
            ServiceDecisionNavigation(), MinimumPages: 2, VerifyArchive: true);
        yield return new("nav-inspection-annexes", "An index and two mixed-size annexes link across page labels and between same-page sections.",
            InspectionAnnexNavigation(), MinimumPages: 3, VerifyArchive: true);
        yield return new("nav-hearing-digest", "Identically titled sibling findings and their child bookmarks have distinct destinations on a single page.",
            HearingDigestNavigation(), VerifyArchive: true);
        yield return ReaderBulletin();
    }

    private static PdfDocument SiteAuditNavigation()
    {
        var page = new PdfPage(Size(1080, 500),
        [
            At(Heading("audit", "Equipment site audit"), 36, 32, 1008, 34),
            At(Text("audit-scope", "Inspection record SA-17 / Dispatch gate, test bay and roof access"), 36, 76, 1008, 22),
            At(new PdfLink("index-roof", "Open roof access evidence", "roof-evidence"), 36, 109, 295, 24),
            At(new PdfLink("index-gate", "Open gate evidence", "gate-evidence"), 391, 109, 295, 24),
            At(new PdfLink("index-bay", "Open test bay evidence", "bay-evidence"), 746, 109, 295, 24),
            At(AuditStation("roof", "Roof access", "SA-17-R / The upper latch closed without play.",
                "Return to the audit index", "audit"), 746, 174, 295, 250),
            At(AuditStation("gate", "Dispatch gate", "SA-17-G / The lower hinge needs a new retaining pin.",
                "Compare with test bay evidence", "bay-evidence"), 36, 174, 295, 250),
            At(AuditStation("bay", "Test bay", "SA-17-B / The isolation relay passed the reset test.",
                "Compare with roof access evidence", "roof-evidence"), 391, 174, 295, 250)
        ], ["audit", "audit-scope", "index-roof", "index-gate", "index-bay", "gate", "bay", "roof"]) { Label = "Site audit" };
        return Document("Equipment site audit", page);
    }

    private static PdfSection AuditStation(string id, string name, string evidence, string link, string target) => new(id,
    [
        At(Heading(id + "-station", name, 2), 0, 0, 295, 27),
        At(Heading(id + "-review", "Review", 3), 0, 45, 295, 22),
        At(Text(id + "-inspection", "Close the station record after checking the job reference."), 0, 71, 295, 37),
        At(Heading(id + "-evidence", "Evidence", 4), 0, 118, 295, 22),
        At(Text(id + "-record", evidence), 0, 146, 295, 37),
        At(new PdfLink(id + "-next", link, target), 0, 198, 295, 24)
    ]);

    private static PdfDocument ServiceDecisionNavigation()
    {
        var index = BookFlow(Size(430, 440), "Service assurance / Review pack",
        [
            Heading("service-index", "Service decision index"),
            Text("service-remit", "Read the decision, review evidence and follow escalation for each fictional service desk."),
            new PdfLink("south-decision-link", "South desk decision", "south-decision"),
            new PdfLink("north-evidence-link", "North desk evidence", "north-evidence"),
            new PdfLink("south-escalation-link", "South desk escalation", "south-escalation"),
            new PdfLink("north-decision-link", "North desk decision", "north-decision"),
            new PdfLink("south-evidence-link", "South desk evidence", "south-evidence"),
            new PdfLink("north-escalation-link", "North desk escalation", "north-escalation")
        ], 30) with { Label = "Desk index" };
        var decisions = BookFlow(Size(525, 670), "Service assurance / Decision record",
        [
            Heading("north", "North desk", 2),
            Heading("north-decision", "Decision", 3),
            Text("north-action", "N-07 / Reopen the counter on Monday."),
            Heading("north-evidence", "Evidence", 4),
            Text("north-record", "N-07E / Twelve delayed bookings cleared in the morning shift."),
            Heading("north-exceptions", "Exceptions", 5),
            Text("north-condition", "N-07X / Leave the west shutter locked until the hinge arrives."),
            Heading("north-escalation", "Escalation", 6),
            Text("north-owner", "N-07Q / The duty supervisor owns the shutter repair."),
            new PdfLink("north-to-south", "Compare the South desk decision", "south-decision"),
            Heading("south", "South desk", 2),
            Heading("south-decision", "Decision", 3),
            Text("south-action", "S-12 / Keep the counter closed until the drill is complete."),
            Heading("south-evidence", "Evidence", 4),
            Text("south-record", "S-12E / Four bookings moved to the afternoon shift."),
            Heading("south-exceptions", "Exceptions", 5),
            Text("south-condition", "S-12X / Admit the scheduled interpreter at the side door."),
            Heading("south-escalation", "Escalation", 6),
            Text("south-owner", "S-12Q / The team lead records the drill outcome."),
            new PdfLink("south-to-north", "Compare the North desk evidence", "north-evidence"),
            new PdfLink("service-return", "Return to the service decision index", "service-index")
        ], 32) with { Label = "Desk decisions" };
        return Document("Service desk decisions", index, decisions);
    }

    private static PdfDocument InspectionAnnexNavigation()
    {
        var index = BookFlow(Size(455, 380), "Facilities / Field inspections",
        [
            Heading("annex-index", "Inspection annex index"),
            Text("annex-scope", "The tunnel and yard have separate field copies. Use the site name to locate each source record."),
            new PdfLink("tunnel-exceptions-link", "Open tunnel exceptions", "tunnel-exceptions"),
            new PdfLink("yard-record-link", "Open yard source record", "yard-source"),
            new PdfLink("tunnel-record-link", "Open tunnel source record", "tunnel-source"),
            new PdfLink("yard-exceptions-link", "Open yard exceptions", "yard-exceptions")
        ], 28) with { Label = "Annex index" };
        var tunnel = InspectionAnnex("tunnel", "Tunnel inspection", "Annex T", Size(420, 430),
            "T-308 / Replace the west vent clamp before the next flood drill.",
            "T-583 / Check the clamp measurement in shift log 33.", "yard");
        var yard = InspectionAnnex("yard", "Yard inspection", "Annex Y", Size(640, 385),
            "Y-114 / Renew the north loading line before reopening the lane.",
            "Y-296 / Check the stencil clearance in shift log 61.", "tunnel");
        return Document("Inspection annexes", index, tunnel, yard);
    }

    private static PdfPage InspectionAnnex(string id, string title, string label, PdfPageSize size,
        string exception, string record, string other) => BookFlow(size, "Facilities / Field copy",
    [
        Heading(id, title),
        new PdfLink(id + "-jump", "Skip to this annex's source record", id + "-source"),
        Heading(id + "-exceptions", "Exceptions", 2),
        Text(id + "-measurement", exception),
        Heading(id + "-evidence", "Evidence", 3),
        Heading(id + "-source", "Source record", 4),
        Text(id + "-log", record),
        new PdfLink(id + "-previous", "Back to this annex's exceptions", id + "-exceptions"),
        new PdfLink(id + "-compare", $"Compare with the {other} source record", other + "-source"),
        new PdfLink(id + "-index", "Return to the annex index", "annex-index")
    ], 28) with { Label = label };

    private static PdfDocument HearingDigestNavigation()
    {
        var digest = BookFlow(Size(520, 700), "Public hearings / Decision digest",
        [
            Heading("digest", "Hearing digest"),
            new PdfLink("digest-c14", "Open finding C-14", "c14"),
            new PdfLink("digest-b06", "Open finding B-06", "b06"),
            new PdfLink("digest-c19", "Open finding C-19", "c19"),
            new PdfLink("digest-b11", "Open finding B-11", "b11"),
            Heading("hearing-b", "Market access hearing", 2),
            Heading("b06", "Finding", 3),
            Text("b06-summary", "B-06 / Retain the north loading window."),
            Heading("b06-record", "Record", 4),
            Text("b06-evidence", "B-06R / Evidence from the traders' morning count."),
            Heading("b11", "Finding", 3),
            Text("b11-summary", "B-11 / Trial a later closing window on Fridays."),
            Heading("b11-record", "Record", 4),
            Text("b11-evidence", "B-11R / Evidence from the last bus timetable."),
            Heading("hearing-c", "River access hearing", 2),
            Heading("c14", "Finding", 3),
            Text("c14-summary", "C-14 / Reserve the lower ramp for reception staff."),
            Heading("c14-record", "Record", 4),
            Text("c14-evidence", "C-14R / Evidence from the access inspection."),
            Heading("c19", "Finding", 3),
            Text("c19-summary", "C-19 / Open the signed lock gate on Sundays."),
            Heading("c19-record", "Record", 4),
            Text("c19-evidence", "C-19R / Evidence from the boat handling rota."),
            new PdfLink("digest-back", "Return to the hearing digest index", "digest")
        ], 28) with { Label = "Hearing digest" };
        return Document("Public hearing digest", digest);
    }
}
