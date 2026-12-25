using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static IEnumerable<StressCase> CreateCommunityCases(OrganisationEdition e)
    {
        yield return OrganisationCase("community-grant-docket",
            "Foundation award ledger with conditional holds, funding totals and repeated headers in the annual edition.",
            e, CommunityGrantDocket(e), e.Profile == 7 ? 2 : 1);
        yield return OrganisationCase("community-member-ballot",
            "Member-owned cooperative ballot with a separate counterfoil, printed selection boxes and reciprocal destinations.",
            e, CommunityMemberBallot(e), 2);
        yield return OrganisationCase("community-booking-handover",
            "Hospital booking office handover with a fixed first-page summary, flowing capacity register and aggregate counts.",
            e, CommunityBookingHandover(e), e.Profile == 7 ? 2 : 1);
        yield return OrganisationCase("community-research-abstracts",
            "University research review booklet with two indexed tracks, different abstract lengths and a forced track break.",
            e, CommunityResearchAbstracts(e), 2, verifyArchive: e.Profile == 0);
        yield return OrganisationCase("community-gallery-route",
            "Cultural association gallery foldout with a nested reading order, clipped route diagram and bilingual pocket card.",
            e, CommunityGalleryRoute(e), 2);
        yield return OrganisationCase("community-volunteer-shifts",
            "Repair charity shift allocation with reconciled staffing counts and individually labeled volunteer slips for printing.",
            e, CommunityVolunteerShifts(e), e.Profile == 7 ? 8 : 3);
        yield return OrganisationCase("community-water-returns",
            "Watershed consortium meter returns with paired measurements, native charts and localized data tables.",
            e, CommunityWaterReturns(e));
        yield return OrganisationCase("community-aid-stock",
            "Aid network warehouse handover with linked stock register, paired duty columns and a reconciled closing inventory.",
            e, CommunityAidStock(e), 2);
    }

    private static PdfDocument CommunityGrantDocket(OrganisationEdition e)
    {
        string[] themes = ["Tool library", "After-school textiles", "Listening archive", "Outdoor reading",
            "Community kiln", "Seed exchange", "Repair bench", "Accessible rehearsal"];
        var awards = Enumerable.Range(1, e.Profile == 7 ? 62 + 8 * e.Region : 5 + e.Profile * 2)
            .Select(i =>
            {
                var requested = 360m + 45m * (i + e.Number) + 12.50m * (i % 4);
                var decision = (i + e.Number) % 7;
                var committed = decision switch
                {
                    0 => 0,
                    2 => requested - 100m,
                    _ => requested
                };
                var note = decision switch
                {
                    0 => "Reserve list",
                    1 => "Hold payment\nAccess plan due",
                    2 => "Adjusted scope\naccepted",
                    _ => "Award issued"
                };
                return (Code: $"GF-{e.Key}-{Label(i, "000")}", Project: themes[(i + e.Region) % themes.Length],
                    Requested: requested, Committed: committed, Note: note);
            }).ToArray();
        var rows = awards.Select(award => new[]
        {
            award.Code, award.Project, Money(award.Requested), Money(award.Committed), award.Note
        });
        var title = "Community grants decision docket";
        var period = e.Profile == 7 ? "2027 annual review" : $"2027 panel round {Number(e.Profile + 1)}";
        return Document(title, BookFlow(Size(503 + e.Region * 13, 495), $"Foliofield Foundation / {e.RegionName}", [
            Heading("grant-title", title),
            Text("grant-series", $"Foliofield Foundation · {e.RegionName} panel · FA-{e.Key}\n{period}"),
            Text("grant-totals", $"{Number(awards.Length)} applications · Requested EUR {Money(awards.Sum(award => award.Requested))} · "
                + $"Committed EUR {Money(awards.Sum(award => award.Committed))}"),
            Text("grant-method", "Held payments remain in the committed total. Reserve-list projects carry no commitment."),
            Rows("grant-awards", ["Reference", "Project", "Asked EUR", "Award EUR", "Panel decision"], rows,
                PdfColumn.Fixed(77), PdfColumn.Weight(1.8),
                PdfColumn.Fixed(72) with { Alignment = PdfTextAlignment.Right },
                PdfColumn.Fixed(77) with { Alignment = PdfTextAlignment.Right }, PdfColumn.Weight(1.6)),
            Text("grant-review", "The grants secretary releases held payments after recording the panel's written clearance.")
        ], 33) with { Label = "Awards" });
    }

    private static PdfDocument CommunityMemberBallot(OrganisationEdition e)
    {
        string[] proposals = ["Evening collection lockers", "Bulk pantry shelves", "Shared bicycle trailer",
            "Low counter at member desk", "Reusable jar return bins", "Seed swap cabinet", "Repair café bench"];
        var choices = Enumerable.Range(0, 3 + e.Profile % 3)
            .Select(i => proposals[(e.Number + i) % proposals.Length]).ToArray();
        var width = 460 + 10 * e.Region;
        var height = 335 + 34 * choices.Length;
        var date = new DateOnly(2027, e.Profile + 2, e.Region + 11).ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
        var leftWidth = 145.0;
        var choiceX = 211.0;
        var choiceWidth = width - choiceX - 28;
        var items = new List<PdfPlacement>
        {
            Band("ballot-accent", 0, 0, width, 14, Teal),
            TicketTitle("ballot-title", "Members’ assembly ballot", 28, 34, width - 56, 25),
            At(Text("ballot-edition", $"Lanternmile Grocery Cooperative · {e.RegionName} assembly\n{date} · Pack MC-{e.Key}"),
                28, 85, width - 56, 49),
            Band("ballot-guide-panel", 25, 151, 169, height - 217, Pale),
            At(new PdfStack("ballot-guide", [
                Heading("ballot-guide-title", "How to vote", 2),
                new PdfList("ballot-instructions", [
                    new("1", "Mark one project."),
                    new("2", "Leave it blank\nto abstain."),
                    new("3", "Fold it and put it\nin the ballot box.")
                ], PdfListNumbering.Decimal)
            ]), 36, 164, leftWidth, height - 239),
            At(Heading("ballot-question", "Which project should\nthe common fund support?", 2),
                choiceX, 152, choiceWidth, 48)
        };
        var ballotOrder = new List<string> { "ballot-title", "ballot-edition", "ballot-guide", "ballot-question" };
        for (var i = 0; i < choices.Length; i++)
        {
            var y = 211 + i * 34;
            var choiceId = $"ballot-choice-{i + 1}";
            items.Add(At(new PdfArtifact($"ballot-square-{i + 1}",
                new PdfVectorPath([
                    PdfVectorStep.Move(1, 1), PdfVectorStep.Line(13, 1), PdfVectorStep.Line(13, 13),
                    PdfVectorStep.Line(1, 13), PdfVectorStep.Close()
                ], Stroke: Ink, StrokeWidth: 1)), choiceX, y + 2, 15, 15));
            items.Add(At(Text(choiceId, $"{(char)('A' + i)}. {choices[i]}"), choiceX + 24, y, choiceWidth - 24, 29));
            ballotOrder.Add(choiceId);
        }
        items.Add(At(new PdfLink("ballot-receipt-link", "Open the check-in counterfoil", "ballot-receipt"),
            28, height - 43, width - 56, 27));
        ballotOrder.Add("ballot-receipt-link");
        var ballot = Sheet(Size(width, height), [.. items]) with { Label = "Ballot", ReadingOrder = [.. ballotOrder] };
        var counterfoil = Sheet(Size(width, 193),
            Divider("counterfoil-tear", 18, 17, width - 36, dashed: true),
            TicketTitle("ballot-receipt", "Assembly check-in counterfoil", 27, 31, width - 54, 19),
            At(Text("counterfoil-detail", $"Pack MC-{e.Key} · {date}\nThe registration desk keeps this slip with the attendance count."),
                27, 66, width - 54, 43),
            At(Text("counterfoil-entry", "Registration clerk _____________________   Checked at __________"),
                27, 113, width - 54, 24),
            At(new PdfLink("counterfoil-return", "Return to the unsigned ballot", "ballot-title"),
                27, 154, width - 54, 23)) with { Label = "Counterfoil" };
        return Document("Members’ assembly ballot", ballot, counterfoil);
    }

    private static PdfDocument CommunityBookingHandover(OrganisationEdition e)
    {
        string[] desks = ["Central bookings", "East appointments", "Imaging reception", "Therapy scheduling",
            "Community clinic", "Day unit diaries", "Follow-up office", "Access desk"];
        var count = e.Profile == 7 ? 46 + e.Region * 3 : 5 + e.Profile * 2;
        var slots = Enumerable.Range(0, count).Select(i =>
        {
            var capacity = 8 + (e.Number * 2 + i * 7) % 29;
            var open = (e.Number + i * 5) % 7;
            var desk = desks[(e.Region + i) % desks.Length];
            var date = new DateOnly(2027, e.Profile + 1, e.Region + 2).AddDays(i / desks.Length);
            return (Date: date, Desk: desk, Available: open, Booked: capacity - open);
        }).ToArray();
        var rows = slots.Select(slot => new[]
        {
            slot.Date.ToString("ddd d MMM", CultureInfo.InvariantCulture), slot.Desk, Number(slot.Booked),
            Number(slot.Available), slot.Available == 0 ? "Full\nCheck release list" : "Open"
        });
        var body = new PdfBlock[]
        {
            Heading("booking-title", "Booking office handover"),
            Text("booking-summary", $"Paperfern Hospital · {e.RegionName} scheduling office\nDesk run BH-{e.Key} · Aggregate appointment counts"),
            Rows("booking-diary", ["Date", "Desk", "Booked", "Open", "Queue"], rows,
                PdfColumn.Fixed(63), PdfColumn.Weight(1.7), PdfColumn.Fixed(46), PdfColumn.Fixed(38), PdfColumn.Weight(1.3)),
            Heading("booking-notes", "Diary reconciliation", 2),
            Text("booking-next", "The incoming scheduler reviews full diaries against the room allocations, then sends each desk its updated open count."),
            Text("booking-totals", $"{Number(slots.Sum(slot => slot.Booked))} booked and "
                + $"{Number(slots.Sum(slot => slot.Available))} open appointments across the listed diaries.")
        };
        var page = new PdfPage(Size(558 + e.Region * 13, 490), [
            Band("booking-summary-panel", 27, 50, 132, 215, Dust),
            At(Text("booking-tally", $"RUN BH-{e.Key}\n\n{Number(slots.Length)} desk diaries\n"
                + $"{Number(slots.Count(slot => slot.Available == 0))} full diaries\n\nPrepared for the incoming scheduler."),
                38, 65, 110, 127),
            At(new PdfLink("booking-notes-link", "Closing notes", "booking-notes"), 38, 207, 110, 39)
        ], ReadingOrder: ["booking-title", "booking-summary", "booking-tally", "booking-notes-link",
            .. body.Skip(2).Select(block => block.Id)],
            Flow: new PdfPageFlow([.. body], new PdfInsets(32, 30, 34, 176),
                "Scheduling operations", "Booking office · {page} of {pages}")) { Label = "Diary" };
        return Document("Hospital booking office handover", page);
    }

    private static PdfDocument CommunityResearchAbstracts(OrganisationEdition e)
    {
        (string Title, string Method, string Topic, string Observation)[] projects =
        [
            ("Sound maps in reading rooms", "a repeated listening walk", "shared reading rooms",
                "occupied tables and loose chairs each accounted for a distinct cluster of recorded events"),
            ("Captions for archive objects", "a paired reading exercise", "local history display cases",
                "short captions prompted more questions about provenance than captions with production dates alone"),
            ("Notes across rehearsal groups", "a diary comparison", "amateur rehearsal ensembles",
                "groups kept more complete session records when they used a fixed vocabulary for changes"),
            ("Queue patterns in studio hours", "an arrival log comparison", "open teaching studios",
                "arrival groups were larger in the first quarter-hour of a session than near closing"),
            ("Shadow length in model streets", "a scaled tabletop trial", "models of narrow public streets",
                "the offset model produced the largest reduction in afternoon shade at the eastern threshold"),
            ("Rain trays in courtyard plots", "a paired tray survey", "covered and open courtyard plots",
                "returns from the covered trays varied less between rounds than the returns from exposed trays"),
            ("Light diffusion in paper screens", "a bench measurement trial", "folded paper screens",
                "the double-fold panels reduced reflected glare most consistently around the measurement grid"),
            ("Mapping shade in study gardens", "a paired map annotation", "campus study gardens",
                "a common annotation legend reduced disagreement on the edges of the longest shaded areas")
        ];
        var perTrack = 2 + e.Profile % 3;
        var content = new List<PdfBlock>
        {
            Heading("abstract-title", "Research abstracts"),
            Text("abstract-imprint", $"Palinode Fen University · {e.RegionName} review cohort · Abstract book PU-{e.Key}"),
            new PdfLink("abstract-first-track", "Open Track I · observed spaces", "abstract-track-0"),
            new PdfLink("abstract-next-track", "Open Track II · modelled spaces", "abstract-track-1")
        };
        for (var track = 0; track < 2; track++)
        {
            if (track != 0)
                content.Add(new PdfPageBreak("abstract-track-break"));
            content.Add(Heading($"abstract-track-{track}",
                track == 0 ? "I. Observed spaces" : "II. Modelled spaces", 2));
            for (var i = 0; i < perTrack; i++)
            {
                var project = projects[track * 4 + (i + e.Region + e.Profile) % 4];
                var entry = track * perTrack + i + 1;
                var records = 12 + (e.Number * 7 + entry * 11) % 43;
                var retained = records - (entry + e.Region) % 5;
                content.Add(Heading($"abstract-entry-{entry}", project.Title, 3));
                content.Add(Text($"abstract-body-{entry}", $"PU-{e.Key}-{Label(entry)} · The team used {project.Method} "
                    + $"to study {project.Topic}. Of {Number(records)} observations, {Number(retained)} included both "
                    + $"measurements required for comparison. Among those, they found that {project.Observation}."));
                if ((entry + e.Profile) % 3 == 0)
                    content.Add(Text($"abstract-review-{entry}", "Review question. Which parts of this observation could be repeated "
                        + "at another site using the same instructions? Identify the observation interval and the names of the fields "
                        + "before comparing the new records."));
            }
            content.Add(new PdfLink($"abstract-index-{track}", "Back to the abstract book index", "abstract-title"));
        }
        return Document("Research project abstracts for peer review",
            BookFlow(Size(353 + e.Region * 12, 473 + (e.Profile % 3) * 20), "Palinode Fen University", content, 31)
                with { Label = "Abstracts" });
    }

    private static PdfDocument CommunityGalleryRoute(OrganisationEdition e)
    {
        (string English, string Danish)[] rooms =
        [
            ("Paper and shadow", "Papir og skygge"), ("Clay and glaze", "Ler og glasur"),
            ("Glass and reflection", "Glas og spejling"), ("Cloth and colour", "Stof og farve"),
            ("Wood and grain", "Træ og årer"), ("Light and space", "Lys og rum")
        ];
        var first = rooms[e.Number % rooms.Length];
        var second = rooms[(e.Number + 2 + e.Profile % 2) % rooms.Length];
        var foyer = new PdfVectorPath([
            PdfVectorStep.Move(2, 75), PdfVectorStep.Line(2, 92), PdfVectorStep.Line(257, 92),
            PdfVectorStep.Line(257, 2), PdfVectorStep.Line(2, 2), PdfVectorStep.Line(2, 63),
            PdfVectorStep.Move(86, 2), PdfVectorStep.Line(86, 55),
            PdfVectorStep.Move(171, 2), PdfVectorStep.Line(171, 55)
        ], Fill: Dust, Stroke: Blue, StrokeWidth: 1.2);
        var route = new PdfVectorPath([
            PdfVectorStep.Move(-12, 69), PdfVectorStep.Line(132, 69), PdfVectorStep.Line(132, 28),
            PdfVectorStep.Line(132, 69), PdfVectorStep.Line(216, 69), PdfVectorStep.Line(216, 29)
        ], Stroke: Teal, StrokeWidth: 2.5, Dashes: [7, 3], Clip: new PdfBox(3, 3, 251, 87));
        var width = 695 + e.Region * 12;
        var gallery = new PdfSection("gallery-map-panel", [
            At(new PdfFigure("gallery-floor", foyer, "The entrance at the left leads into a corridor serving three rooms."),
                0, 42, 262, 97),
            At(new PdfFigure("gallery-route", route, $"The dashed route enters the centre room for {first.English}, "
                + $"then continues along the corridor to the end room for {second.English}."), 0, 42, 262, 97),
            At(Heading("gallery-plan-title", "Foldout floor plan", 2), 0, 0, 262, 30),
            At(Text("gallery-floor-key", $"Centre room · {first.English}\nEnd room · {second.English}"), 0, 151, 262, 49)
        ], ["gallery-plan-title", "gallery-floor", "gallery-route", "gallery-floor-key"]);
        var guide = Sheet(Size(width, 321),
            Band("gallery-colour", 0, 0, width, 13, Blue),
            TicketTitle("gallery-title", "Two rooms, one route", 25, 29, width - 50, 23),
            At(Text("gallery-imprint", $"Folded Reed Arts Association · {e.RegionName} · Route GR-{e.Key}"),
                26, 71, width - 52, 28),
            At(gallery, 218, 104, 262, 202),
            At(Heading("gallery-visit", "Begin at the desk", 2), 26, 104, 162, 43),
            At(new PdfParagraph("gallery-visit-notes", [
                new("Collect a pocket card before entering the corridor.\n\n"),
                new("Hent et kort ved skranken, før du går ind i gangen.", "da-DK")
            ]), 26, 149, 162, 102),
            At(new PdfLink("open-gallery-card", "Open the pocket card", "gallery-card-title"), 510, 104, width - 535, 27),
            At(Text("gallery-stop-note", "The second room has bench seating. Return pocket cards to the rack at the desk."),
                510, 145, width - 535, 90)) with
        {
            Label = "Foldout",
            ReadingOrder = ["gallery-title", "gallery-imprint", "gallery-visit", "gallery-visit-notes", "gallery-map-panel",
                "open-gallery-card", "gallery-stop-note"]
        };
        var pocket = Sheet(Size(258, 191 + e.Profile * 4),
            TicketTitle("gallery-card-title", "Gallery pocket card", 18, 16, 222, 18),
            At(new PdfParagraph("gallery-card-list", [
                new($"1. {first.English}\n"), new($"{first.Danish}\n\n", "da-DK"),
                new($"2. {second.English}\n"), new(second.Danish, "da-DK")
            ]), 18, 57, 222, 86),
            At(new PdfLink("gallery-card-return", "Back to the floor plan", "gallery-plan-title"), 18, 149, 222, 25)) with
        { Label = "Pocket card" };
        return Document("Two rooms, one route", guide, pocket);
    }

    private static PdfDocument CommunityVolunteerShifts(OrganisationEdition e)
    {
        string[] stations = ["Textile mending", "Tool intake", "Furniture fixes", "Welcome table",
            "Materials sorting", "Borrowing desk", "Workshop reset"];
        var shiftDate = new DateOnly(2027, e.Profile + 2, 9 + e.Region).ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture);
        var sessionCount = e.Profile == 7 ? 7 : 2 + e.Profile % 3;
        var shifts = Enumerable.Range(1, sessionCount).Select(i =>
        {
            var required = 2 + (e.Region + i) % 5;
            var booked = required - (e.Number + i) % 3;
            var time = i % 2 == 1 ? "09:30–11:30" : "12:00–14:00";
            return (Code: $"VR-{e.Key}-{Label(i)}", Station: stations[(i + e.Number) % stations.Length],
                Required: required, Booked: booked, Time: time);
        }).ToArray();
        var main = Sheet(A5, [
            Band("roster-accent", 0, 0, A5.Width.Points, 12, Amber),
            TicketTitle("roster-title", "Repair day staffing", 30, 31, 359, 23),
            At(Text("roster-session", $"Sparebutton Repair Trust · {e.RegionName}\n{shiftDate} · Volunteer set VR-{e.Key}"),
                30, 79, 359, 44),
            At(Rows("roster-stations", ["Station", "Window", "Needed", "Booked"],
                shifts.Select(shift => new[] { shift.Station, shift.Time, Number(shift.Required), Number(shift.Booked) }),
                PdfColumn.Weight(2.3), PdfColumn.Fixed(76), PdfColumn.Fixed(53), PdfColumn.Fixed(53)), 30, 133, 359, 166),
            At(Text("roster-gap", $"Booked {Number(shifts.Sum(shift => shift.Booked))} of {Number(shifts.Sum(shift => shift.Required))} places."),
                30, 312, 359, 27),
            .. shifts.Select((shift, i) => At(new PdfLink($"roster-slip-{i + 1}", $"Open slip · {shift.Station}", shift.Code),
                30, 354 + i * 28, 359, 23))]) with { Label = "Roster" };
        var slips = shifts.Select((shift, i) =>
        {
            var slipWidth = 285 + (i % 2 * 22);
            var slipHeight = 190 + (i % 3 * 12);
            return Sheet(Size(slipWidth, slipHeight),
                Divider($"roster-perforation-{i}", 11, 14, slipWidth - 22, dashed: true),
                TicketTitle(shift.Code, shift.Station, 19, 28, slipWidth - 38, 17),
                At(Text($"roster-time-{i}", $"{shift.Code} · {shiftDate} · {shift.Time}\nReport to the shift lead five minutes before opening."),
                    19, 63, slipWidth - 38, 58),
                At(Text($"roster-sign-{i}", "Volunteer __________________________"), 19, 123, slipWidth - 38, 25),
                At(new PdfLink($"roster-return-{i}", "Return to the staffing roster", "roster-title"),
                    19, slipHeight - 32, slipWidth - 38, 22)) with { Label = shift.Code };
        });
        return Document("Repair day staffing", [main, .. slips]);
    }

    private static PdfDocument CommunityWaterReturns(OrganisationEdition e)
    {
        var danish = e.Region % 2 != 0;
        var culture = danish ? "da-DK" : "en-GB";
        string[] months = danish
            ? ["Jan", "Feb", "Mar", "Apr", "Maj", "Jun", "Jul", "Aug", "Sep"]
            : ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep"];
        var count = 4 + e.Profile % 6;
        var meters = Enumerable.Range(0, count).Select(i => new
        {
            Upstream = 3.25m + ((i * 7 + e.Number) % 30) * .125m,
            Downstream = 2.50m + ((i * 11 + e.Number) % 24) * .125m
        }).ToArray();
        var title = danish ? "Måleraflæsninger for oplandet" : "Catchment meter returns";
        var chart = new PdfChart("water-flow", e.Profile % 2 == 0 ? PdfChartKind.Line : PdfChartKind.Bar,
            danish ? "Målt vandmængde pr. måned" : "Metered volume by month",
            danish ? "Månedlige målinger fra den øvre og den nedre station."
                : "Monthly volume readings from the upper and lower monitoring stations.",
            [.. months.Take(count)],
            [
                new(danish ? "Øvre station" : "Upper station", [.. meters.Select(meter => (double)meter.Upstream)]),
                new(danish ? "Nedre station" : "Lower station", [.. meters.Select(meter => (double)meter.Downstream)])
            ], "ML", culture, AxisMinimum: 0, AxisMaximum: 8,
            Caption: danish ? "Begge stationer indberetter for hele kalendermåneder." : "Both stations report on full calendar months.",
            FlowHeight: 237);
        var totals = CultureInfo.GetCultureInfo(culture);
        var upperTotal = meters.Sum(meter => meter.Upstream).ToString("0.000", totals);
        var lowerTotal = meters.Sum(meter => meter.Downstream).ToString("0.000", totals);
        return Document(title, BookFlow(Size(530 + e.Region * 14, 535 + (count - 4) * 15),
            danish ? "Rørstjerne Oplandsforum" : "Reedstar Watershed Consortium", [
                Heading("water-title", title),
                Text("water-ref", $"{e.RegionName} · WR-{e.Key}"),
                chart,
                Text("water-totals", danish ? $"Samlet mængde. Øvre station {upperTotal} ML · nedre station {lowerTotal} ML."
                    : $"Period totals. Upper station {upperTotal} ML · lower station {lowerTotal} ML.")
            ]) with { Label = danish ? "Målinger" : "Returns" }) with { Language = culture };
    }

    private static PdfDocument CommunityAidStock(OrganisationEdition e)
    {
        string[] supplies = ["Blankets", "Storage tubs", "Tarpaulins", "Work gloves", "Hand towels",
            "Lanterns", "Carrier bags", "Lashing straps"];
        var batches = Enumerable.Range(1, 8 + e.Profile * 2).Select(i =>
        {
            var opening = 18 + (e.Number * 13 + i * 7) % 64;
            var arrived = (i * 11 + e.Region) % 41;
            var issued = (opening + arrived) * ((i + e.Profile) % 5) / 5;
            var closing = opening + arrived - issued;
            var held = (i + e.Number) % 6 == 0 ? Math.Min(closing, 4 + e.Region) : 0;
            return (Code: $"AW-{e.Key}-{Label(i)}", Item: supplies[(i + e.Region) % supplies.Length],
                Opening: opening, Arrived: arrived, Issued: issued, Closing: closing, Held: held);
        }).ToArray();
        var overview = BookFlow(Size(578 + 11 * e.Region, 333), "Folio Lantern Aid Network", [
            Heading("aid-title", "Depot changeover brief"),
            Text("aid-imprint", $"Folio Lantern Aid Network · {e.RegionName} partner depot · Run AW-{e.Key}"),
            new PdfRow("aid-duty-handover", [
                new(PdfColumn.Weight(), new PdfStack("aid-outgoing", [
                    Heading("aid-dispatch-title", "Outgoing duty", 2),
                    new PdfList("aid-dispatch-list", [
                        new("a", "Close the outgoing distribution log."),
                        new("b", "Count held items in their marked bay."),
                        new("c", "Initial the final bin count.")
                    ], PdfListNumbering.LowerAlpha)
                ])),
                new(PdfColumn.Weight(), new PdfStack("aid-incoming", [
                    Heading("aid-receive-title", "Incoming duty", 2),
                    new PdfList("aid-receive-list", [
                        new("a", "Confirm the count for each open batch."),
                        new("b", "Check why each held item was set aside."),
                        new("c", "Transfer cleared items\nafter sign-off.")
                    ], PdfListNumbering.LowerAlpha)
                ]))
            ]),
            Text("aid-quick-tally", $"{Number(batches.Length)} batches · {Number(batches.Sum(batch => batch.Held))} held items · "
                + $"{Number(batches.Sum(batch => batch.Closing))} total on hand"),
            new PdfLink("aid-register-link", "Open the stock reconciliation register", "aid-register")
        ], 31) with { Label = "Changeover" };
        var register = BookFlow(Size(510 + 10 * e.Region, 400), "Stock reconciliation", [
            Heading("aid-register", "Stock reconciliation register"),
            Text("aid-control", "Units are individual items. Held stock is included in the closing count."),
            Rows("aid-stock", ["Batch", "Stock item", "Open", "In", "Out", "Close", "Held"],
                batches.Select(batch => new[] { batch.Code, batch.Item, Number(batch.Opening), Number(batch.Arrived),
                    Number(batch.Issued), Number(batch.Closing), Number(batch.Held) }).Append([
                        "Total", "All batches", Number(batches.Sum(batch => batch.Opening)), Number(batches.Sum(batch => batch.Arrived)),
                        Number(batches.Sum(batch => batch.Issued)), Number(batches.Sum(batch => batch.Closing)),
                        Number(batches.Sum(batch => batch.Held))
                    ]), PdfColumn.Fixed(80), PdfColumn.Weight(), PdfColumn.Fixed(43), PdfColumn.Fixed(40),
                PdfColumn.Fixed(40), PdfColumn.Fixed(44), PdfColumn.Fixed(40)),
            new PdfLink("aid-return", "Return to the duty brief", "aid-title")
        ], 31) with { Label = "Stock" };
        return Document("Aid network depot changeover", overview, register);
    }
}
