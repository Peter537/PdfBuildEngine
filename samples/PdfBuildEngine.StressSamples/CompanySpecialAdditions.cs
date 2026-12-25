using System.Collections.Immutable;
using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateCompanySpecialAdditions()
    {
        for (var region = 0; region < CompanyRegions.Length; region++)
        for (var cycle = 0; cycle < CompanyCycles.Length; cycle++)
        {
            var edition = new CompanyEdition(region, cycle);
            yield return CompanyServiceAmendment(edition);
            yield return CompanyVenueSign(edition);
            yield return CompanyInspectionExhibits(edition);
            yield return CompanyProxyInsert(edition);
        }
    }

    private static StressCase CompanyServiceAmendment(CompanyEdition e)
    {
        var title = $"Service schedule amendment / Edition {e.Key}";
        var lineCount = 3 + e.Cycle * 2;
        var lineValues = Enumerable.Range(1, lineCount).Select(i =>
        {
            var rate = 12.50m + e.Region * 1.25m + i * .75m;
            var units = 2 + (i + e.Number) % 7;
            return ImmutableDictionary<string, PdfTemplateValue>.Empty
                .Add("service", new PdfTemplateText(new[] { "Site inspection", "Filter exchange", "Access audit", "Call-out cover", "Meter reading", "Parts handling" }[(i + e.Region) % 6]))
                .Add("units", new PdfTemplateNumber(units))
                .Add("rate", new PdfTemplateNumber(rate))
                .Add("line-total", new PdfTemplateNumber(units * rate))
                .Add("note", new PdfTemplateText(i % 3 == 0 ? "By appointment" : "Included window"));
        }).ToArray();
        var total = lineValues.Sum(row => ((PdfTemplateNumber)row["line-total"]).Value);
        var document = Document(title,
            new PdfPage(Size(448, 620), [], Flow: new PdfPageFlow([
                Heading("letter-heading", "Service schedule amendment"),
                Text("letter-recipient", "Named account contact"),
                Text("letter-period", "Effective period"),
                Text("letter-intro", "This typed notice records the revised service allocation for the next review period. Charges and quantities below come from the synthetic account schedule."),
                Rows("charge-table", ["Service", "Units", "Rate EUR", "Line EUR", "Delivery note"], [],
                    PdfColumn.Weight(2.5), PdfColumn.Fixed(36), PdfColumn.Fixed(59), PdfColumn.Fixed(64), PdfColumn.Weight(2)),
                Text("letter-total", "Schedule total"),
                new PdfStack("optional-enclosure", [
                    Heading("enclosure-heading", "Enclosure: access update", 2),
                    Text("enclosure-body", "The duty contact should confirm badge access before the first scheduled visit.")
                ]),
                Text("letter-signoff", "Prepared by the synthetic account services desk.")
            ], new PdfInsets(32), "ACCOUNT SERVICES / AMENDMENT", "Reference {page} of {pages}")),
            Sheet(Size(448, 224),
                Band("reply-strip", 0, 0, 448, 17, Teal),
                TicketTitle("reply-title", "Detachable acceptance slip", 25, 31, 398, 19),
                At(Text("reply-reference", $"Account SA-{e.Key} / {e.Firm("Building Care")}"), 25, 72, 398, 26),
                At(Text("reply-choice", "Accept the revised schedule:    [   ] Yes     [   ] Discuss changes"),
                    25, 111, 398, 34),
                At(Text("reply-signature", "Authorised name ____________________   Date ____________"),
                    25, 165, 398, 27)) with { Label = "Reply" });

        var lineFields = ImmutableDictionary<string, PdfTemplateType>.Empty
            .Add("service", PdfTemplateType.Text).Add("units", PdfTemplateType.Decimal)
            .Add("rate", PdfTemplateType.Decimal).Add("line-total", PdfTemplateType.Decimal)
            .Add("note", PdfTemplateType.Text);
        var template = new PdfTemplate(document, [
            new("recipient", PdfTemplateType.Text),
            new("effective-date", PdfTemplateType.Date),
            new("amount", PdfTemplateType.Decimal),
            new("include-enclosure", PdfTemplateType.Boolean),
            new("charges", PdfTemplateType.Rows, Fields: lineFields)
        ], [
            new PdfBindText("letter-recipient", "recipient", Prefix: "To: "),
            new PdfBindText("letter-period", "effective-date", "dd MMMM yyyy", Prefix: "Effective from "),
            new PdfBindText("letter-total", "amount", "#,##0.00", Prefix: "Schedule total EUR "),
            new PdfBindCondition("optional-enclosure", "include-enclosure"),
            new PdfBindRows("charge-table", "charges", [
                new("service"), new("units", "0"), new("rate", "0.00"), new("line-total", "0.00"), new("note")
            ])
        ]);
        var values = ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("recipient", new PdfTemplateText($"Synthetic account contact, {e.Firm("Building Care")}"))
            .Add("effective-date", new PdfTemplateDate(new DateOnly(2026, 2 + e.Cycle, 8 + e.Region)))
            .Add("amount", new PdfTemplateNumber(total))
            .Add("include-enclosure", new PdfTemplateFlag(e.Cycle % 2 == 0))
            .Add("charges", new PdfTemplateRows([.. lineValues]));
        return new StressCase($"company-service-amendment-{e.Key}",
            "Typed service amendment with bound dates, charge rows, conditional enclosure and a detachable reply card.",
            document, MinimumPages: 2, Template: template, Data: new PdfTemplateData(values));
    }

    private static StressCase CompanyVenueSign(CompanyEdition e)
    {
        var width = 1_440 + 72 * e.Region;
        var height = 770 + 12 * e.Cycle;
        var destinations = new[]
        {
            "AUDITORIUM / MAIN STAGE",
            $"EXHIBITOR HALL / LEVEL {1 + e.Region}",
            "REGISTRATION AND HELP DESK",
            "STEP-FREE LIFT AND QUIET ROOM",
            "CLOAKROOM AND REFRESHMENTS",
            "DELIVERY AND SERVICE DESK"
        };
        var directions = new[]
        {
            "Continue straight through the public foyer.",
            "Follow the marked route beside the east gallery.",
            "Accessible route available from the north entrance.",
            "Staff can provide a step-free route on request.",
            "Open during all public session times.",
            "Deliveries use the signed rear access lane."
        };
        var left = e.Region % 2 != 0;
        var count = 3 + e.Cycle;
        var placements = new List<PdfPlacement>
        {
            Band("sign-header", 0, 0, width, 118, Teal),
            At(Text("sign-eyebrow", $"PUBLIC WAYFINDING  /  {e.Firm("Arts Hall").ToUpperInvariant()}") with
                { Style = new PdfStyle { FontSize = 20, TextColor = new(255, 255, 255) } },
                42, 17, width - 84, 31),
            At(Heading("sign-title", $"VISITOR ROUTES  •  EDITION {e.Key}") with
                { Style = new PdfStyle { FontSize = 52, TextColor = new(255, 255, 255) } },
                42, 50, width - 84, 67)
        };
        var tileWidth = (width - 102) / 2;
        const double tileHeight = 132;
        for (var i = 0; i < count; i++)
        {
            var column = i % 2;
            var row = i / 2;
            var destination = (i + e.Region) % destinations.Length;
            var x = 34 + column * (tileWidth + 34);
            var y = 154 + row * 151;
            placements.Add(Band($"route-panel-{i + 1}", x, y, tileWidth, tileHeight, Pale));
            placements.Add(Band($"route-marker-{i + 1}", x, y, 10, tileHeight, i % 2 == 0 ? Amber : Blue));
            placements.Add(At(new PdfFigure($"direction-arrow-{i + 1}", VenueArrow(left),
                    left ? "Large left-pointing direction arrow." : "Large right-pointing direction arrow."),
                x + 28, y + 31, 112, 66));
            placements.Add(At(Heading($"destination-{i + 1}", destinations[destination], 2)
                with { Style = new PdfStyle { FontSize = 27, TextColor = Ink } },
                x + 160, y + 20, tileWidth - 176, 52));
            placements.Add(At(Text($"route-note-{i + 1}", directions[destination])
                with { Style = new PdfStyle { FontSize = 15, TextColor = Ink } },
                x + 160, y + 80, tileWidth - 176, 37));
        }
        placements.Add(At(Text("sign-footer", "For assistance, ask the nearest information host. Keep the marked emergency lane clear.")
            with { Style = new PdfStyle { FontSize = 16, TextColor = Ink, Alignment = PdfTextAlignment.Center } },
            42, height - 47, width - 84, 26));
        var page = new PdfPage(Size(width, height), [.. placements]) { Label = "Visitor board" };
        var doc = Document("Oversize venue wayfinding board", page);
        return CompanyCase("venue-wayfinding-board",
            "Oversize directional board with regional destinations, accessible route notes and variable sign-panel topology.",
            e, doc, verifyArchive: e.Cycle == 0);
    }

    private static PdfVectorPath VenueArrow(bool left) => left
        ? new PdfVectorPath([
            PdfVectorStep.Move(108, 13), PdfVectorStep.Line(35, 13), PdfVectorStep.Line(35, 0),
            PdfVectorStep.Line(0, 33), PdfVectorStep.Line(35, 66), PdfVectorStep.Line(35, 53),
            PdfVectorStep.Line(108, 53), PdfVectorStep.Close()
        ], Fill: Teal)
        : new PdfVectorPath([
            PdfVectorStep.Move(0, 13), PdfVectorStep.Line(73, 13), PdfVectorStep.Line(73, 0),
            PdfVectorStep.Line(108, 33), PdfVectorStep.Line(73, 66), PdfVectorStep.Line(73, 53),
            PdfVectorStep.Line(0, 53), PdfVectorStep.Close()
        ], Fill: Teal);

    private static StressCase CompanyInspectionExhibits(CompanyEdition e)
    {
        var evidenceCount = 2 + e.Cycle + e.Region;
        var surveyDate = new DateOnly(2027, 5 + e.Cycle, 12 + e.Region).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var evidence = Enumerable.Range(1, evidenceCount).Select(i =>
        {
            var code = $"PH-{e.Key}-{Label(i, "00")}";
            var location = new[] { "north landing", "east loading door", "service corridor", "upper gallery", "west stair", "roof access" }[(i + e.Region) % 6];
            var time = OperationClock(8 * 60 + i * 17 + e.Number * 2);
            var width = i % 2 == 0 ? 792 : 612;
            var height = i % 2 == 0 ? 612 : 792;
            var imageHeight = i % 2 == 0 ? 295 : 314;
            var measure = 840 - (i * 27 + e.Region * 13);
            var page = Sheet(Size(width, height),
                Band($"photo-frame-{i}", 26, 102, width - 52, imageHeight + 20, Pale),
                TicketTitle(code, $"Photograph {code}", 30, 26, width - 60, 20),
                At(Text($"photo-context-{i}", $"{e.Firm("Property Survey")} / {location} / {surveyDate} {time}"), 32, 66, width - 64, 26),
                At(Image($"photo-image-{i}", "raster-png", PdfImageFormat.Png,
                    $"Synthetic reference image used for photograph plate {code}.", imageHeight - 4),
                    34, 110, width - 68, imageHeight),
                At(Text($"finding-{i}", $"Observation: clear width {measure} mm. Verify the marked edge and compare with the site plan."), 32,
                    imageHeight + 138, width - 64, 43),
                At(new PdfFigure($"measure-{i}", new PdfVectorPath([
                    PdfVectorStep.Move(0, 12), PdfVectorStep.Line(width - 74, 12)
                ], Stroke: Teal, StrokeWidth: 2, Dashes: [8, 4]), "Measured span between the two marked survey points."),
                    37, imageHeight + 187, width - 74, 24),
                At(new PdfLink($"return-index-{i}", "Return to the exhibit index", "survey-index"),
                    32, height - 42, width - 64, 25)) with { Label = code };
            return (Code: code, Location: location, Time: time, Measure: measure, Page: page);
        }).ToArray();
        var indexRows = evidence.Select(item => new[]
        {
            item.Code, item.Time, item.Location, $"{item.Measure} mm"
        });
        var indexContent = new List<PdfPlacement>
        {
            Band("index-band", 0, 0, PdfPageSize.A4.Width.Points, 16, Teal),
            TicketTitle("survey-index", "Condition survey / exhibit index", 34, 30, 520, 23),
            At(Text("survey-site", $"{e.Firm("Property Survey")} / Site CS-{e.Key} / {surveyDate}\nPrepared for a synthetic facilities review. Exhibit references and clear-width readings are generated values."),
                36, 76, 532, 56),
            At(Rows("exhibit-index-table", ["Exhibit", "Time", "Location", "Clear width"], indexRows,
                PdfColumn.Fixed(89), PdfColumn.Fixed(47), PdfColumn.Weight(2.5), PdfColumn.Fixed(80)),
                36, 147, 540, 310),
            At(new PdfLink("site-plan-link", "Open the marked inspection plan", "survey-plan"), 36, 482, 540, 28)
        };
        for (var i = 0; i < evidence.Length; i++)
            indexContent.Add(At(new PdfLink($"open-exhibit-{i + 1}", $"Open photograph {evidence[i].Code}", evidence[i].Code),
                36 + (i / 4) * 273, 522 + (i % 4) * 32, 260, 26));
        var index = Sheet(PdfPageSize.A4, [.. indexContent]);
        var planPath = new PdfVectorPath([
            PdfVectorStep.Move(20, 20), PdfVectorStep.Line(520, 20), PdfVectorStep.Line(520, 295),
            PdfVectorStep.Line(338, 295), PdfVectorStep.Line(338, 232), PdfVectorStep.Line(196, 232),
            PdfVectorStep.Line(196, 295), PdfVectorStep.Line(20, 295), PdfVectorStep.Close(),
            PdfVectorStep.Move(196, 128), PdfVectorStep.Line(338, 128),
            PdfVectorStep.Move(268, 232), PdfVectorStep.Line(268, 128)
        ], Fill: new PdfColor(235, 241, 243), Stroke: Ink, StrokeWidth: 3,
            Clip: new PdfBox(12, 6, 530, 306));
        var route = new PdfVectorPath([
            PdfVectorStep.Move(48, 264), PdfVectorStep.Line(112, 264), PdfVectorStep.Line(112, 154),
            PdfVectorStep.Line(281, 154), PdfVectorStep.Line(281, 52), PdfVectorStep.Line(468, 52)
        ], Stroke: Amber, StrokeWidth: 6, Dashes: [13, 5]);
        (int X, int Y)[] markerPositions = [(94, 391), (176, 365), (175, 323), (172, 279),
            (247, 279), (344, 223), (344, 176), (442, 176)];
        var plan = Sheet(Landscape, [
            TicketTitle("survey-plan", "Marked inspection plan", 34, 27, 710, 22),
            At(new PdfFigure("room-layout", planPath, "Synthetic site plan with a corridor, landing, loading door and stairwell."), 36, 88, 720, 350),
            At(new PdfFigure("inspection-route", route, "Dashed route shows the order of the synthetic inspection."), 54, 112, 674, 306),
            .. evidence.Select((item, i) => At(Text($"point-{i}", item.Code) with { Style = Compact },
                markerPositions[i].X, markerPositions[i].Y, 78, 14)),
            At(Text("plan-key", $"Photo plates PH-{e.Key}-01 through PH-{e.Key}-{Label(evidenceCount, "00")} correspond to the marked survey points."), 38, 453, 716, 40),
            At(new PdfLink("plan-index-link", "Return to exhibit index", "survey-index"), 38, 524, 716, 27)
        ]) with { Label = "Plan" };
        var doc = Document("Condition survey photographic exhibits",
            [index with { Label = "Index" }, plan, .. evidence.Select(item => item.Page)]);
        return CompanyCase("condition-survey-exhibits",
            "Cross-linked building survey with a marked route plan, dated photo plates and a measured exhibit index.",
            e, doc, 4, verifyArchive: e.Cycle == 0);
    }

    private static StressCase CompanyProxyInsert(CompanyEdition e)
    {
        var meetingDate = new DateOnly(2027, 4, 7 + e.Region + e.Cycle).ToString("dd MMMM yyyy", CultureInfo.InvariantCulture);
        var meetingTime = e.Cycle % 2 == 0 ? "17:30" : "18:00";
        var proposalCount = 2 + e.Cycle;
        var proposals = new[]
        {
            "Approve the synthetic annual accounts for the year ended 30 September.",
            $"Confirm a scheduled distribution of EUR {Money(0.18m + e.Region * .03m + e.Cycle * .02m)} per share.",
            "Reappoint Fern Ivers as independent reviewer for a one-year term.",
            "Renew the regional depot lease within the published cost cap.",
            "Adopt the revised document-retention schedule for member records."
        };
        var quarters = new[] { "Q1", "Q2", "Q3", "Q4" };
        var marginValues = quarters.Select((_, i) => (double)(11 + (e.Number + i * 3) % 13)).ToArray();
        var chart = new PdfChart("member-margin", PdfChartKind.Line, "Operating margin",
            "Quarterly operating margin in this fictional member-owned issuer.", [.. quarters],
            [new("Margin", [.. marginValues])], "percent", AxisMinimum: 0, AxisMaximum: 26);
        var notice = Sheet(PdfPageSize.A4,
            Band("notice-band", 0, 0, PdfPageSize.A4.Width.Points, 16, Teal),
            TicketTitle("meeting-notice", "Annual member meeting / investor insert", 34, 29, 530, 23),
            At(Text("issuer", $"{e.Firm("Renewable Storage")}\nSynthetic shareholder communication / reference IV-{e.Key}"),
                36, 77, 530, 49),
            At(Text("meeting-details", $"Meeting date: {meetingDate}\nStart: {meetingTime} local time\nLocation: {e.Firm("Harbour Exchange")} / public chamber\nProxy deadline: 12:00 on the second business day before the meeting."),
                36, 139, 255, 100),
            At(Text("notice-explainer", "This insert combines meeting logistics, selected operating information and a detachable proxy card. Figures and named parties are synthetic."),
                306, 139, 268, 100),
            At(chart, 36, 249, 538, 279),
            At(Rows("member-highlights", ["Quarter transition", "Margin change (percentage points)"],
                    Enumerable.Range(1, quarters.Length - 1).Select(i => new[]
                    {
                        $"{quarters[i - 1]} to {quarters[i]}", Label((int)(marginValues[i] - marginValues[i - 1]), "+0;-0;0")
                    })), 36, 543, 538, 112),
            At(new PdfLink("notice-resolutions-link", "Read the resolutions and chair's advice", "resolutions"),
                36, 680, 538, 28),
            At(new PdfLink("notice-proxy-link", "Go to the detachable proxy card", "proxy-card"),
                36, 719, 538, 28)) with { Label = "Notice" };
        var resolutionRows = Enumerable.Range(0, proposalCount).Select(i => new[]
        {
            $"R-{Label(i + 1)}", proposals[(i + e.Cycle) % proposals.Length],
            i == proposalCount - 1 ? "Abstain" : "For"
        });
        var resolutions = Sheet(PdfPageSize.A4,
            Band("resolution-band", 0, 0, PdfPageSize.A4.Width.Points, 16, Amber),
            TicketTitle("resolutions", "Resolutions for consideration", 34, 29, 530, 23),
            At(Text("resolution-context", $"Meeting IV-{e.Key} / {meetingDate}\nEach item is a separate vote. Refer to the proxy card for return instructions."),
                36, 78, 535, 48),
            At(Rows("resolution-table", ["Item", "Proposed resolution", "Chair's advice"], resolutionRows,
                PdfColumn.Fixed(54), PdfColumn.Weight(4), PdfColumn.Fixed(96)), 36, 148, 538, 355),
            At(Text("resolution-note", "Supporting records are retained by the synthetic company secretary for inspection by registered holders."),
                36, 523, 538, 47),
            At(new PdfLink("resolution-proxy-link", "Continue to the detachable proxy card", "proxy-card"),
                36, 596, 538, 28)) with { Label = "Resolutions" };
        var ballotRows = Enumerable.Range(0, proposalCount).Select(i => new[]
        {
            $"R-{Label(i + 1)}", "[   ]", "[   ]", "[   ]"
        });
        var cardWidth = 612 + e.Region * 14;
        var cardHeight = 442 + e.Cycle * 13;
        var afterBallot = 153 + proposalCount * 22;
        var proxy = Sheet(Size(cardWidth, cardHeight),
            Band("perforation", 20, 19, cardWidth - 40, 2, Teal),
            TicketTitle("proxy-card", "Detach and return / proxy instruction", 32, 34, cardWidth - 64, 21),
            At(Text("holder-reference", $"Holder reference IV-{e.Key} / Synthetic register ID {Label(e.Number * 173, "0000")}"),
                34, 78, cardWidth - 68, 29),
            At(Rows("ballot", ["Resolution", "For", "Against", "Abstain"], ballotRows,
                PdfColumn.Weight(2), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight()),
                34, 123, cardWidth - 68, 22 + proposalCount * 22),
            At(Text("proxy-appointment", "I appoint the meeting chair as proxy. Leave the boxes for a resolution blank to follow the chair's advice on the resolutions page."),
                34, afterBallot, cardWidth - 68, 52),
            At(Text("holder-signature", "Holder name __________________________   Signature __________________________"),
                34, afterBallot + 59, cardWidth - 68, 28),
            At(Text("proxy-return", $"{e.Firm("Renewable Storage")} / Member Services\nSynthetic reply address: 12 Compass Quay, {CompanyRegions[e.Region]}"),
                34, afterBallot + 96, cardWidth - 68, 50),
            At(new PdfLink("proxy-resolutions-link", "Review the resolution wording", "resolutions"),
                34, cardHeight - 49, cardWidth - 68, 27)) with { Label = "Proxy card" };
        var doc = Document("Annual member meeting and proxy insert", notice, resolutions, proxy);
        return CompanyCase("member-proxy-insert",
            "Investor insert pairing meeting details and synthetic operating data with resolutions and a detachable proxy ballot.",
            e, doc, 3, verifyArchive: e.Cycle == 0);
    }
}
