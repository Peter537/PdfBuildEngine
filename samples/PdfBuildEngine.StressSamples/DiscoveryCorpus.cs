using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static readonly string[] Districts = ["harbour", "ridge", "orchard", "quarry", "market", "dunes"];

    internal static IEnumerable<StressCase> CreateDiscoveryCorpus()
    {
        for (var edition = 0; edition < Districts.Length; edition++)
        {
            var district = Districts[edition];
            yield return new($"claims-{district}", "Narrow claims register with late multiline rows and repeated headers.", ClaimRegister(edition), 2);
            yield return new($"aid-card-{district}", "Two-sided pocket card with mixed page sizes and reciprocal destinations.", AidCard(edition), 2);
            yield return new($"survey-notes-{district}", "Field observations over chapter and page-count boundaries.", SurveyNotes(edition), 4);
            yield return new($"forecast-{district}", "Three-series signed forecast with locale-specific printed data.", MarketForecast(edition));
            yield return new($"restoration-{district}", "Conservation photo sequence with soft masks and multiline captions.", RestorationSequence(edition), 2);
            yield return new($"section-drawing-{district}", "Long architectural section with transformed and clipped overlays.", SectionDrawing(edition));
            yield return new($"schedule-binder-{district}", "Mixed paper sizes, page labels and a bookmark-linked schedule.", ScheduleBinder(edition), 4);
            yield return new($"translation-labels-{district}", "Compact bilingual labels with nonbreaking numbers and decomposed accents.", TranslationLabels(edition), 2);
            yield return new($"clinic-checklist-{district}", "Nested weighted boxes and a printed intake sequence.", ClinicChecklist(edition));
            yield return new($"notice-{district}", "Fixed callout followed by dense flow and a searchable final reference.", PublicMeetingNotice(edition), 2);
        }
        yield return new("proportional-allocation", "Scale-equivalent large weights in a table and a positioned row.", AllocationProof());
        yield return new("multiline-procedure", "Fixed and flowing procedure items with explicit line breaks.", ProcedureHandbook(), 2);
        yield return new("rounded-transform", "A flowing fill uses the same geometry as the emitted transform.", TransformProof());
    }

    private static string CampaignTitle(string title, int edition) => $"{title} / {Districts[edition]}";

    private static PdfDocument ClaimRegister(int edition)
    {
        var title = CampaignTitle("Claims register", edition);
        var rows = Enumerable.Range(1, 32 + edition * 13).Select(i => new[]
        {
            "CL-" + Label(i, "000"),
            Money(i * 13.75m - edition * 42),
            i % 9 == 0 ? "Awaiting receipt\nCheck the repair date\nCall the owner" : i % 4 == 0 ? "In review" : "Reconciled"
        });
        var table = Rows("claims", ["Claim", "EUR", "Action"], rows, PdfColumn.Fixed(65),
            PdfColumn.Fixed(62) with { Alignment = PdfTextAlignment.Right }, PdfColumn.Weight());
        var size = Size(292 + edition * 11, 350 + 21 * edition);
        return Document(title, BookFlow(size, "Weekly claims register",
            [Heading("title", title), Text("summary", "Routed records for the monthly reconciliation."), table,
                Heading("closing", "Register closed", 2), Text("last", "End of claims. Check pending receipts.")], 24));
    }

    private static PdfDocument AidCard(int edition)
    {
        var width = 166 + edition * 5;
        var title = CampaignTitle("Aid stations", edition);
        var front = Sheet(Size(width, 254),
            Band("mast", 10, 10, width - 20, 34, Pale), TicketTitle("front", title, 15, 19, width - 30, 13),
            At(Text("instructions", "Use the marked reception entrance. Ask the steward for the nearest aid station."), 15, 60, width - 30, 86),
            Divider("fold", 15, 146, width - 30, dashed: true),
            At(new PdfLink("next", "Station directory\nHours and access", "stations") with
                { Style = new PdfStyle { Alignment = PdfTextAlignment.Center } }, 15, 172, width - 30, 35));
        var reverse = Sheet(Size(width + 14, 186),
            TicketTitle("stations", "Station directory", 15, 27, width - 16, 17),
            At(Rows("locations", ["Desk", "Hours"], [["Main door", "08:00–18:00"], ["East hall", "12:00–20:00"]]),
                15, 72, width - 16, 65),
            At(new PdfLink("return", "Back to aid card", "front"), 15, 145, width - 16, 24));
        return Document(title, front with { Label = "Front" }, reverse with { Label = "Directory" });
    }

    private static PdfDocument SurveyNotes(int edition)
    {
        var title = CampaignTitle("Survey notebook", edition);
        var blocks = new List<PdfBlock>();
        var visits = edition == 5 ? 24 : 4 + edition * 2;
        var observation = new[] { "recorded the tide marker", "counted the shaded benches", "mapped the service entrance",
            "marked the erosion line", "measured the handrail", "compared the route sketches" };
        for (var chapter = 1; chapter <= visits; chapter++)
        {
            blocks.Add(Heading($"heading-{chapter}", $"Visit {Label(chapter)}. {Districts[edition]}"));
            for (var i = 1; i <= 8 + edition; i++)
            {
                var step = observation[(i + chapter + edition) % observation.Length];
                blocks.Add(Text($"visit-{chapter}-{i}", $"Observation {Label(chapter)}-{Label(i)}. We {step} and recorded the conditions. "
                    + "The second observer repeated the walk from the opposite direction. The two notes agree on the crossing point. "
                    + "A later visit should check the gate position after the maintenance crew leaves."));
            }
            if (chapter != visits)
                blocks.Add(new PdfPageBreak($"next-{chapter}"));
        }
        return Document(title, BookFlow(Size(330 + 11 * edition, 466 + 14 * edition), "Survey notebook", blocks, 31));
    }

    private static PdfDocument MarketForecast(int edition)
    {
        var title = CampaignTitle("Seasonal market forecast", edition);
        var size = edition % 2 == 0 ? Landscape : A3Wide;
        var chart = new PdfChart("forecast", edition % 3 == 0 ? PdfChartKind.Line : PdfChartKind.Bar,
            "Change by quarter", "Forecast revisions by quarter are shown alongside the earlier plan.",
            ["Q1", "Q2", "Q3", "Q4"], [new("Plan", [-4, 1.5, 3, 2 + edition]),
                new("Current", [-2.5, 0, 4 + edition, -1]), new("Low case", [-6, -3, 1, 0])],
            "%", edition % 2 == 0 ? "en-GB" : "da-DK", AxisMinimum: -8, AxisMaximum: 12,
            Caption: "Synthetic revisions as a percentage of plan.") { Style = Small };
        var width = size.Width.Points - 88;
        return Document(title, Sheet(size, TicketTitle("title", title, 44, 30, width, 26),
            At(chart, 44, 112, width, size.Height.Points - 155)));
    }

    private static PdfDocument RestorationSequence(int edition)
    {
        var title = CampaignTitle("Restoration photographs", edition);
        var visits = 2 + edition;
        var pages = Enumerable.Range(1, visits).Select(i =>
        {
            var width = 432 + edition * 24;
            var footer = FormattableString.Invariant($"Image {i} of {visits}");
            return Sheet(Size(width, 540),
                TicketTitle($"title-{i}", $"Treatment stage {Label(i)}", 31, 31, width - 62, 25),
                Band($"ground-{i}", 30, 92, width - 60, 268, Dust),
                At(Image($"photo-{i}", i % 2 == 0 ? "raster-alpha" : "raster-png",
                    i % 2 == 0 ? PdfImageFormat.RawRgba : PdfImageFormat.Png,
                    $"Treatment record {Label(i)}.\nSynthetic comparison of the surface before cleaning."), 40, 103, width - 80, 240),
                At(Text($"note-{i}", $"Workshop: {Districts[edition]}. Record the material and the inspection date before treatment."),
                    32, 398, width - 64, 45),
                At(Text($"folio-{i}", footer) with { Style = Amount }, 32, 472, width - 64, 24));
        });
        return Document(title, [.. pages]);
    }

    private static PdfDocument SectionDrawing(int edition)
    {
        var title = CampaignTitle("Building section", edition);
        var width = 1400 + edition * 275;
        var ground = new PdfVectorPath([PdfVectorStep.Move(0, 310), PdfVectorStep.Line(750, 310),
            PdfVectorStep.Cubic(815, 310, 860, 170, 920, 170), PdfVectorStep.Line(width - 180, 170)],
            Stroke: Teal, StrokeWidth: 8);
        var services = new PdfVectorPath([PdfVectorStep.Move(-40, 190), PdfVectorStep.Line(width - 170, 190)],
            Stroke: Blue, StrokeWidth: 5, Dashes: [19, 6, 2, 6],
            Transform: new PdfTransform(1, .045, 0, 1, 10, 0), Clip: new PdfBox(0, 0, width - 195, 370));
        return Document(title, Sheet(Size(width, 650),
            TicketTitle("title", title, 51, 42, width - 100, 45),
            Band("paper", 50, 138, width - 100, 394, Dust),
            At(new PdfArtifact("ground", ground), 65, 151, width - 130, 365),
            At(new PdfFigure("services", services, "Dashed conduit follows a shallow incline beneath the section.",
                "Service conduit / synthetic geometry") with { Style = new PdfStyle { FontSize = 20 } },
                78, 145, width - 155, 437)));
    }

    private static PdfDocument ScheduleBinder(int edition)
    {
        var title = CampaignTitle("Workshop schedule binder", edition);
        var tools = new[] { "Intake", "Calibration", "Inspection", "Cleaning", "Assembly", "Signoff", "Storage", "Release" };
        var count = edition + 3;
        var pages = new List<PdfPage>
        {
            BookFlow(Legal, "Schedule binder", [Heading("index", title),
                .. tools.Take(count).Select((task, i) => new PdfLink($"jump-{i}", $"Open {task}", $"station-{i}"))])
        };
        for (var i = 0; i < count; i++)
        {
            var size = i % 2 == 0 ? A5 : Landscape;
            var width = size.Width.Points - 64;
            pages.Add(Sheet(size, TicketTitle($"station-{i}", tools[i], 32, 27, width, 22),
                At(Text($"record-{i}", $"Station {Label(i + 1)} confirms the equipment and entry time for {Districts[edition]}."), 32, 100, width, 52),
                At(new PdfLink($"back-{i}", "Return to the workshop index", "index"), 32, 193, width, 27))
                with { Label = tools[i] });
        }
        return Document(title, [.. pages]);
    }

    private static PdfDocument TranslationLabels(int edition)
    {
        var title = CampaignTitle("Translation labels", edition);
        var size = Size(163 + edition * 14, 225);
        var pages = new[]
        {
            new PdfParagraph("french", [new("Entrance / "), new("Entre\u0301e par le cote\u0301 ouest.", "fr-FR"),
                new("\nHours 08:00–18:00.\nFee 12,50\u202F€.")]),
            new PdfParagraph("danish", [new("Desk / "), new("Spørg ved skranken. A\u030Abner kl. 08.30.", "da-DK"),
                new("\nDistance 125\u00A0m.\nShed ", "en-GB"), new(Label(edition + 1))])
        };
        return Document(title, [.. pages.Select((p, i) => Sheet(size,
            TicketTitle($"label-{i}", i == 0 ? "Visitor entrance" : "Information desk", 13, 22, size.Width.Points - 26, 13),
            Band($"note-ground-{i}", 12, 61, size.Width.Points - 24, 126, Dust),
            At(p, 20, 76, size.Width.Points - 40, 98)))]);
    }

    private static PdfDocument ClinicChecklist(int edition)
    {
        var title = CampaignTitle("Intake checklist", edition);
        var grid = new PdfRow("intake", [
            new(PdfColumn.Fixed(110), new PdfStack("check", [Heading("before", "Before opening", 2),
                Text("hours", "Check the posted opening hours. Count the available chairs.")])),
            new(PdfColumn.Weight(2), new PdfStack("tasks", [Heading("actions", "Reception tasks", 2),
                new PdfList("steps", [new("1", "Set out the information cards."), new("2", "Check the names in the booking list."),
                    new("3", "Record accessibility requests.")], PdfListNumbering.Decimal)]))
        ]) { Style = new PdfStyle { Padding = new PdfInsets(4) } };
        var width = 425 + edition * 24;
        return Document(title, Sheet(Size(width, 360),
            TicketTitle("title", title, 25, 22, width - 50, 20),
            Band("panel", 23, 75, width - 46, 180, Pale),
            At(grid, 28, 86, width - 56, 154),
            At(Text("copy", "Staff reference. Record only the facts needed for the visit."), 28, 280, width - 56, 42)));
    }

    private static PdfDocument PublicMeetingNotice(int edition)
    {
        var title = CampaignTitle("Meeting comment digest", edition);
        var width = 415 + edition * 12;
        var topics = new[] { "crossing", "opening hours", "cycle parking", "hearing loop", "street trees", "noticeboard" };
        var comments = Enumerable.Range(1, 35 + edition * 4).Select(i => Text($"comment-{i}",
            $"Comment {Label(i)} concerns the {topics[(i + edition) % topics.Length]}. "
            + "The secretariat will record this at the next meeting and circulate the response with the minutes."));
        var flow = new PdfPageFlow([Heading("title", title), .. comments, Heading("closing", "End of public comments", 2)],
            new PdfInsets(140, 26, 25, 26), "Public meeting", "{page} of {pages}");
        return Document(title, new PdfPage(Size(width, 600),
            [Band("callout", 25, 48, width - 50, 65, Pale),
                At(Text("address", "The meeting takes place at the community hall. Doors open thirty minutes before the first item."),
                    36, 62, width - 72, 45)], Flow: flow));
    }

    private static PdfDocument AllocationProof()
    {
        var cells = new PdfRow("check", [
            new(PdfColumn.Fixed(72), Text("code", "Plan A")),
            new(PdfColumn.Weight(1e308), Text("morning", "75 units")),
            new(PdfColumn.Weight(1e308), Text("evening", "56 units"))
        ]);
        return Document("Fibre inventory", Sheet(PdfPageSize.Letter,
            TicketTitle("title", "Fibre inventory", 40, 36, 500, 23),
            At(cells, 40, 90, 500, 44),
            At(Rows("table", ["Plan", "Morning", "Evening"], [["Plan A", "75 units", "56 units"]],
                PdfColumn.Fixed(72), PdfColumn.Weight(1e308), PdfColumn.Weight(1e308)), 40, 160, 500, 80)));
    }

    private static PdfDocument ProcedureHandbook()
    {
        var steps = new PdfList("fixed", [new("1", "Check the seal.\r\nRecord the result."),
            new("2", "Use a clean tray."), new("3", "Date the inspection.\nSign the release slip.")], PdfListNumbering.Decimal);
        return Document("Seal inspection handbook", Sheet(A5,
            TicketTitle("title", "Seal inspection", 35, 32, 335, 22), At(steps, 35, 93, 335, 242)),
            BookFlow(A5, "Seal inspection", [Heading("followup", "End of shift", 2),
                steps with { Id = "flow" }, Text("end", "Place the spare seals on the marked shelf.")], 35));
    }

    private static PdfDocument TransformProof()
    {
        var path = new PdfVectorPath([PdfVectorStep.Move(0, 0), PdfVectorStep.Line(30000, 0),
            PdfVectorStep.Line(30000, 100), PdfVectorStep.Line(0, 100), PdfVectorStep.Close()],
            Fill: Teal, Transform: new PdfTransform(.001, .00000051, 0, 1, 0, 0));
        return Document("Slight shear plate", BookFlow(PdfPageSize.Letter, "Geometry proof",
            [Heading("title", "Slight shear across a filled plate"),
                new PdfFigure("patch", path, "The right side of the teal patch sits slightly below the left."),
                Text("end", "Reference scale: 30 by approximately 100 points.")], 30));
    }
}
