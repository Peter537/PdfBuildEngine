using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static PdfDocument LibraryCard()
    {
        var size = MetricSize(54, 86);
        return Document("Library due-date card", Sheet(size,
            Band("card-band", 9, 10, 134, 6, Teal),
            TicketTitle("card-front", "Library returns", 10, 27, 132),
            At(Text("card-id", "Borrower code L-004\nItem group A"), 10, 58, 132, 43),
            At(Text("card-due", "Due 07 October 2025\nReturn to the south desk."), 10, 111, 132, 51),
            At(new PdfLink("card-more", "Renewal details", "card-back"), 10, 192, 132, 25)),
            Sheet(size, TicketTitle("card-back", "Renewal details", 10, 27, 132),
                At(Text("card-terms", "Request a renewal before the due date. Reserved items must be returned on time."),
                    10, 65, 132, 85),
                At(new PdfLink("card-return", "Back to due date", "card-front"), 10, 192, 132, 25)));
    }

    private static PdfDocument TransitAlert()
    {
        var route = new PdfVectorPath([PdfVectorStep.Move(20, 47), PdfVectorStep.Line(52, 47), PdfVectorStep.Line(91, 15),
            PdfVectorStep.Line(163, 15)], Stroke: Teal, StrokeWidth: 4, Dashes: [15, 3]);
        return Document("Transit service strip", Sheet(MetricSize(80, 240),
            Band("transit-band", 13, 13, 199, 10, Amber),
            TicketTitle("transit-title", "Route 14 diversion", 13, 43, 199, 19),
            At(Text("transit-start", "SATURDAY 18 OCTOBER 2025\nTrack works between North Quay and Market Gate."), 14, 88, 191, 56),
            Band("transit-stop-panel", 13, 151, 199, 66, Pale),
            At(Heading("transit-stop-title", "Replacement stop", 2), 22, 158, 181, 19),
            At(Text("transit-stop-address", "Bay 2, north side of Depot Square."), 22, 184, 181, 25),
            At(Text("transit-quay-label", "North Quay") with { Style = Compact }, 15, 253, 61, 16),
            At(Text("transit-depot-label", "Depot, Bay 2") with { Style = Compact }, 81, 253, 63, 16),
            At(Text("transit-market-label", "Market Gate") with { Style = Compact }, 156, 253, 58, 16),
            At(new PdfFigure("transit-route", route, "The replacement bus runs from North Quay through Bay 2 at Depot Square to Market Gate.",
                "Follow the amber signs."), 14, 273, 195, 86),
            Band("transit-quay-marker", 30, 316, 8, 8, Ink),
            Band("transit-depot-marker", 101, 284, 8, 8, Ink),
            Band("transit-market-marker", 173, 284, 8, 8, Ink),
            At(Rows("transit-time", ["Stop", "First", "Last"], [
                ["North Quay", "06:10", "22:40"], ["Depot, Bay 2", "06:17", "22:47"], ["Market Gate", "06:25", "22:55"]],
                PdfColumn.Weight(1.8), PdfColumn.Weight(), PdfColumn.Weight()), 14, 393, 194, 120),
            At(Text("transit-finish", "Normal service resumes Sunday.\n\nT-014-END"), 14, 510, 195, 80)));
    }

    private static PdfDocument MunicipalNotice()
    {
        var bilingual = new PdfParagraph("notice-body", [
            new("The west entrance opens at 08:30 and is accessible. The east entrance remains closed. For assistance, ask at the service desk. Follow the sign by the square.\n\n"),
            new("Vestindgangen a\u030Abner kl. 08.30 og er tilgængelig. Østindgangen er fortsat lukket. Spørg ved serviceskranken, hvis du har brug for hjælp. Følg skiltet ved torvet.", "da-DK")]);
        return Document("Municipal service notice", Sheet(A6,
            Band("municipal-band", 0, 0, A6.Width.Points, 15, Blue),
            TicketTitle("notice-title", "Entrance notice", 22, 35, 250, 23),
            Band("notice-box", 19, 95, 257, 226, Dust),
            At(bilingual, 30, 112, 236, 191),
            At(Text("notice-ref", "Reference CIV-014"), 23, 353, 247, 23)));
    }

    private static PdfDocument TheatreProgramme()
    {
        var size = PdfPageSize.Letter.Rotate();
        var panel = new[] { "Matinee", "Evening", "Credits" };
        var segments = new[] { "Doors open at 13:30. The performance begins at 14:00.",
            "Doors open at 18:30. The performance begins at 19:00.",
            "A stage production by the North Pier Players. Credits and venue teams appear below." };
        var items = new List<PdfPlacement>();
        for (var i = 0; i < panel.Length; i++)
        {
            var left = 24 + 253 * i;
            items.Add(Band($"stage-panel-{i}", left, 35, 238, 537, i == 1 ? Warm : Pale));
            items.Add(TicketTitle($"stage-title-{i}", panel[i], left + 17, 67, 197, 25));
            items.Add(At(Text($"stage-copy-{i}", segments[i]), left + 17, 124, 194, 124));
            items.Add(Divider($"stage-rule-{i}", left + 17, 257, 197, dashed: true));
            var list = i == 2
                ? new PdfList($"stage-list-{i}", [new("•", "Lighting: crew A"), new("•", "Sound: crew B"),
                    new("•", "Stage management: crew C")], PdfListNumbering.Disc)
                : new PdfList($"stage-list-{i}", [new("1", "House opens"), new("2", "First act"),
                    new("3", "Interval"), new("4", "Finale")], PdfListNumbering.Decimal);
            items.Add(At(list, left + 17, 295, 201, 127));
        }
        return Document("Folded theatre programme", Sheet(size, [.. items]));
    }

    private static PdfDocument AssessmentPacket()
    {
        var exercises = new (string Name, string Question, string Unit, string[] Values)[]
        {
            ("Water depth", "Find the largest change in water level and name a possible reading error.", "Depth (cm)", ["12.4", "15.0", "14.6"]),
            ("Cooling", "Calculate the total drop in temperature and explain a possible delay in the readings.", "Temperature (°C)", ["25.5", "21.0", "19.0"]),
            ("Distance", "Find the distance travelled in the last interval and give one source of uncertainty.", "Distance (m)", ["3.1", "6.2", "9.8"])
        };
        var pages = new List<PdfPage>();
        for (var i = 0; i < 3; i++)
        {
            var exercise = exercises[i];
            var items = new List<PdfPlacement>
            {
                TicketTitle($"exam-{i}", $"{i + 1}. {exercise.Name}", 45, 50, 513, 23),
                At(Text($"question-{i}", exercise.Question), 46, 107, 510, 50),
                At(Rows($"readings-{i}", ["Reading", exercise.Unit, "Time"], [
                    ["A", exercise.Values[0], "08:15"], ["B", exercise.Values[1], "08:30"],
                    ["C", exercise.Values[2], "08:45"]]), 46, 195, 510, 116),
                At(new PdfLink($"exam-key-link-{i}", "Open the answer key", "exam-key"), 46, 687, 510, 33)
            };
            for (var line = 0; line < 7; line++)
                items.Add(Divider($"answer-rule-{i}-{line}", 46, 370 + line * 38, 510));
            pages.Add(Sheet(PdfPageSize.Letter, [.. items]));
        }
        pages.Add(Sheet(PdfPageSize.Letter, TicketTitle("exam-key", "Answer key", 45, 50, 513, 23),
            At(Rows("exam-rubric", ["Exercise", "Result", "Example error"], [
                ["Water depth", "2.6 cm rise", "Scale read from above the waterline"],
                ["Cooling", "6.5 °C drop", "Thermometer responds slowly"],
                ["Distance", "3.6 m", "Tape measure starts away from the marker"]],
                PdfColumn.Fixed(112), PdfColumn.Fixed(112), PdfColumn.Weight()),
                46, 118, 510, 134),
            At(new PdfLink("exam-return", "Return to the first practice page", "exam-0"), 46, 286, 510, 29)));
        return Document("Four-page practice assessment", [.. pages]);
    }

    private static PdfDocument ArtsZine()
    {
        var articles = new (string Title, string Left, string Right, string Note)[]
        {
            ("An open doorway", "Visitors tend to pause at the gallery door until someone else steps in. On busy mornings the queue forms across the courtyard.",
                "A bench beside the entrance lets people wait without blocking the path. The staff move it into the shade when the sun reaches the door.",
                "Keep the threshold visible from the street."),
            ("Light on the wall", "In the late afternoon a window throws a long strip of light across the west wall. People stop where it meets the framed photographs.",
                "The east wall stays evenly lit. Its smaller drawings are easier to study without shifting reflections in the glass.",
                "Check the room again at closing time."),
            ("The short route", "A footpath between two buildings saves a block of walking. The paving stones show where people turn toward the water.",
                "After rain, the low corner fills with water. A dry route remains along the edge where the ground rises toward the steps.",
                "Look for the route people actually take."),
            ("A place to sit", "The broad ledge along the square is just high enough to sit on. At lunchtime people choose the end nearest the bakery.",
                "A chair with a back serves people who cannot use the ledge. Leaving room beside it gives friends a place to sit together.",
                "Leave a space in the row of chairs."),
            ("Sound at the corner", "Traffic noise drops at the bend in the lane. A conversation that began on the pavement can continue without raised voices.",
                "At the bus stop a high wall reflects engine noise. An opening in the wall lets the sound disperse toward the yard.",
                "Walk both sides of the lane."),
            ("Shelter from rain", "During a shower the library steps clear in seconds. People gather under the roof and look out toward the crossing.",
                "Water runs off the awning just beyond the kerb. Leaving the ramp clear keeps the drier entrance available to everyone.",
                "Watch where the water lands."),
            ("After the market", "Stallholders fold their tables as the shops switch on their lights. The first long view across the square returns just before dusk.",
                "People who crossed at the edges during the day now take the diagonal. The remaining lanterns mark the route to the station.",
                "Visit once the stalls have gone."),
            ("Along the water", "At low tide a second line of steps appears below the quay. From the landing only the upper handrail is visible.",
                "Near the ferry ramp the surface slopes gently. The painted edge makes the change in level easier to see from the pier.",
                "Follow the quay from land to water.")
        };
        var pages = articles.Select((article, position) =>
        {
            var index = position + 1;
            var title = $"zine-title-{index}";
            var lead = $"zine-lead-{index}";
            var left = $"zine-left-{index}";
            var right = $"zine-right-{index}";
            var pull = $"zine-pull-{index}";
            return new PdfPage(A5, [
                Band($"zine-bg-{index}", 222, 350, 167, 108, Warm),
                TicketTitle(title, article.Title, 30, 41, 360, 27),
                At(Text(lead, $"ISSUE 07 / FOLIO {Label(index)}\nTwo notes on public space"), 30, 102, 362, 48),
                At(Text(left, article.Left), 30, 169, 164, 280),
                At(Text(right, article.Right), 222, 169, 164, 169),
                At(Text(pull, $"ZINE NOTE {index}\n{article.Note}"), 233, 369, 145, 82)
            ], [title, lead, left, right, pull]);
        });
        return Document("Margins and rooms arts zine", [.. pages]);
    }

    private static PdfDocument BoardPacket()
    {
        var motions = new[]
        {
            "Approve the lighting replacement budget for the west access path.",
            "Reserve the service yard for deliveries during the work.",
            "Approve the north-zone boundary shown on the foldout.",
            "Set the weekly inspection schedule for the contractor.",
            "Record the next review date and assign the action owner."
        };
        var agenda = new List<PdfBlock> { Heading("board-title", "Board meeting packet"),
            new PdfLink("board-link", "Open the foldout exhibit", "board-exhibit") };
        for (var i = 1; i <= 5; i++)
        {
            agenda.Add(Heading($"board-item-{i}", "Agenda item " + Label(i), 2));
            agenda.Add(Text($"board-motion-{i}", $"Motion BM-{Label(i)}. {motions[i - 1]}"));
            if (i < 5)
                agenda.Add(new PdfPageBreak($"board-break-{i}"));
        }
        return Document("Board meeting and foldout exhibit", BookFlow(PdfPageSize.A4, "Board packet", agenda), Sheet(Size(1224, 792),
            Band("board-plate", 52, 132, 1120, 464, Dust),
            TicketTitle("board-exhibit", "Exhibit E-01. Maintenance zones", 53, 49, 1110, 28),
            Band("board-zone", 102, 188, 324, 217, Teal),
            Band("board-yard", 550, 308, 150, 97, Amber),
            At(new PdfFigure("board-map", new PdfVectorPath([PdfVectorStep.Move(45, 279), PdfVectorStep.Line(516, 279),
                PdfVectorStep.Line(516, 229)], Stroke: new PdfColor(0, 0, 0), StrokeWidth: 4, Dashes: [12, 5]),
                "The proposed north zone sits above the access road. The service yard is at the east end of the road.",
                "The dashed line marks the access road."), 70, 152, 672, 370),
            At(Text("board-zone-label", "Proposed north zone") with { Style = new PdfStyle { TextColor = new PdfColor(255, 255, 255) } },
                121, 206, 285, 28),
            At(Text("board-yard-label", "Service yard") with { Style = new PdfStyle { TextColor = new PdfColor(0, 0, 0) } },
                565, 329, 122, 28),
            At(Text("board-side", "Retain access to the service yard.\n\nSubject to the main meeting vote."), 792, 171, 335, 175),
            At(new PdfLink("board-back", "Return to the agenda", "board-title"), 55, 659, 890, 32),
            At(Text("board-folio", "6 of 6"), 52, 735, 120, 20)));
    }

    private static PdfDocument ContractExhibits()
    {
        var clauses = new PdfList("contract-clauses", [new("I", "Definitions"), new("II", "Scope"),
            new("III", "Reporting"), new("IV", "Change control")], PdfListNumbering.UpperRoman);
        var pages = new List<PdfPage>
        {
            BookFlow(Legal, "Synthetic terms", [Heading("contract-title", "Facilities agreement"),
                Text("contract-meta", "Reference FC-018. Fictional parties and supplied example terms."),
                clauses, Heading("contract-index", "Exhibit index", 2),
                .. Enumerable.Range(1, 18).Select(i => new PdfLink($"contract-jump-{i}", "Open exhibit EX-" + Label(i),
                    $"contract-exhibit-{i}")),
                new PdfPageBreak("contract-switch"), Heading("contract-terms", "Operating conditions", 2),
                Text("contract-body", "For a change request, record the affected spaces and the earliest safe start date. "
                    + "Each exhibit supplies the relevant reporting interval. The parties retain a copy of the decision log.")])
        };
        for (var i = 1; i <= 18; i++)
        {
            var size = i % 4 == 0 ? PdfPageSize.Letter.Rotate() : Legal;
            var interval = i == 1 ? "1 day" : FormattableString.Invariant($"{i} days");
            pages.Add(Sheet(size,
                TicketTitle($"contract-exhibit-{i}", "Exhibit EX-" + Label(i), 43, 46, 500, 22),
                At(Rows($"contract-table-{i}", ["Owner", "Interval", "Record"], [
                    ["Facilities", interval, "Decision log"], ["Operations", "Monthly", "Inspection sheet"]]),
                    43, 115, 500, 125),
                At(new PdfLink($"contract-back-{i}", "Return to the exhibit index", "contract-index"), 43, 273, 500, 31),
                At(Text($"contract-folio-{i}", $"{i + 2} of 20"), 43, size.Height.Points - 57, 100, 21))
                with { Label = "EX-" + Label(i) });
        }
        return Document("Facilities agreement with exhibits", [.. pages]);
    }

    private static PdfDocument FieldAnthology()
    {
        var places = new[] { "harbour", "dunes", "marsh", "orchard", "quarry", "rail yard", "beacon" };
        var activities = new[] { "The caretaker counted the headlamps", "A bicycle crossed the bridge",
            "The queue moved slowly along the wall", "The last ferry turned into the wind" };
        var content = new List<PdfBlock>();
        for (var chapter = 1; chapter <= 26; chapter++)
        {
            var location = places[(chapter - 1) % places.Length];
            content.Add(Heading($"book-chapter-{chapter}", $"Chapter {Label(chapter)}. The {location}"));
            for (var entry = 1; entry <= 17; entry++)
            {
                var incident = activities[(chapter + entry) % activities.Length];
                content.Add(Text($"book-entry-{chapter}-{entry}",
                    $"Field note F{Label(chapter)}-{Label(entry)}. {incident} beside the {location}. "
                    + "The observer wrote down the direction of the light before turning back toward the village. "
                    + "A second observer waited until the cloud moved off and recorded the same place from the opposite side. "
                    + "The tide marker, the loose board and the gap in the fence helped them compare their notes. "
                    + "They left a blank space for anything they could verify during a return visit. "
                    + "In the evening the wind dropped and the marker remained visible until the streetlights came on. "
                    + "They returned together and wrote the final entry before the last boat left."));
            }
            if (chapter < 26)
                content.Add(new PdfPageBreak($"book-break-{chapter}"));
        }
        var flow = new PdfPageFlow([.. content], new PdfInsets(44), "Field anthology", "\n{page} of {pages}");
        return Document("The corridors of the coast", new PdfPage(Size(432, 648), [], Flow: flow)) with
        {
            Theme = Theme with
            {
                Roles = Theme.Roles!
                    .Add("Header", new PdfStyle { FontSize = 9, TextColor = Teal, LineSpacing = 2.4 })
                    .Add("Footer", new PdfStyle { FontSize = 9, TextColor = Teal, Alignment = PdfTextAlignment.Right })
            }
        };
    }

    private static PdfDocument LanguageReference()
    {
        var phrases = new PdfParagraph("locale-phrases", [
            new("En français, le cafe\u0301 ferme à 19 h. ", "fr-FR"),
            new("På dansk: Køb tre æbler for 12,50\u202F€. ", "da-DK"),
            new("Auf Deutsch: Die Straße ist ab 8 Uhr frei. ", "de-DE"),
            new("En español: El avión llegará mañana. ", "es-ES"),
            new("English: “Use the side door” — room 02…")]);
        return Document("Western European language reference", Sheet(PdfPageSize.Letter,
            TicketTitle("locale-title", "Five languages, one paragraph", 48, 49, 500, 25),
            At(phrases, 50, 123, 300, 175),
            At(Rows("locale-numbers", ["Format", "Example"], [
                ["Narrow no-break space", "1\u202F200,50 €"], ["No-break space", "2\u00A0000 €"],
                ["Unicode minus", "−17.50"], ["Quotes", "“Notice” and ‘sign’"]]), 50, 329, 506, 144)),
            Sheet(PdfPageSize.Letter, At(Heading("locale-type", "Same text, two typefaces", 2), 49, 49, 507, 35),
                At(Text("locale-body", "AVATAR Århus. Café, crème brûlée, groß, piñata.") with
                    { Style = new PdfStyle { Font = "body", FontSize = 21 } }, 50, 121, 504, 53),
                At(Text("locale-display", "AVATAR Århus. Café, crème brûlée, groß, piñata.") with
                    { Style = new PdfStyle { Font = "display", FontSize = 21 } }, 50, 211, 504, 53)));
    }
}
