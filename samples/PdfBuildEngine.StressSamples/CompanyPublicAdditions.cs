using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateCompanyPublicAdditions()
    {
        for (var region = 0; region < CompanyRegions.Length; region++)
        for (var cycle = 0; cycle < CompanyCycles.Length; cycle++)
        {
            var e = new CompanyEdition(region, cycle);
            yield return CompanyCase("meeting-calendar", "Cooperative meeting calendar with submission deadline and numbered agenda.", e, PublicMeetingCalendar(e));
            yield return CompanyCase("museum-access", "Visitor access guide with route, services and venue-specific contact instructions.", e, PublicMuseumAccess(e));
            yield return CompanyCase("utility-tariffs", "Future utility tariff comparison with calculated example costs and conditions.", e, PublicUtilityTariffs(e));
            yield return CompanyCase("disclosure-appendices", "Public disclosure index with independently labelled linked appendices.", e, PublicDisclosure(e), 3);
        }
    }

    private static PdfDocument PublicMeetingCalendar(CompanyEdition e)
    {
        var count = 3 + e.Cycle;
        var year = 2028 + e.Region;
        var dates = Enumerable.Range(1, count).Select(i => new[] {
            $"MT-{e.Key}-{Label(i)}", $"{year}-{Label(i * 2)}-{Label(8 + e.Region)}",
            i % 2 == 0 ? "18:30 / Hall" : "17:00 / Library"
        });
        return CompanyFlow("Members' meeting calendar", e.Firm("Community Cooperative"), e,
            Size(432 + 18 * e.Region, 510), [
                Text("calendar-intro", $"Calendar MC-{e.Key}: members and observers are welcome. Times are local."),
                Rows("meeting-dates", ["Meeting", "Date", "Time / place"], dates,
                    PdfColumn.Weight(1.3), PdfColumn.Weight(), PdfColumn.Weight(1.4)),
                Heading("next-steps", "Before the first meeting", 2),
                new PdfList("meeting-actions", [
                    new("1", $"Send agenda requests by {year}-01-{Label(12 + e.Region)}."),
                    new("2", "Ask the secretary for a large-print agenda or remote access details."),
                    new("3", "Bring your member number if you intend to vote.")
                ], PdfListNumbering.Decimal),
                Text("calendar-end", $"Calendar MC-{e.Key} ends after {count} listed meetings.")
            ]);
    }

    private static PdfDocument PublicMuseumAccess(CompanyEdition e)
    {
        string[] entrances = ["Quay entrance", "Garden entrance", "Square entrance", "North entrance"];
        var entrance = entrances[e.Region];
        var width = 418 + e.Region * 20;
        List<string[]> facilities = [
            ["Entrance", entrance, "Step-free route from the street"],
            ["Lift", $"Lift L-{e.Cycle + 1}", "Serves the exhibition and cafe"],
            ["Seating", $"{4 + e.Number} seats", "Benches in the main gallery"],
            ["Quiet space", e.Cycle % 2 == 0 ? "Room Q" : "Reading room", "Ask at the welcome desk"]
        ];
        if (e.Cycle >= 2)
            facilities.Add(["Audio guide", "At the desk", "A transcript is available"]);
        return CompanyFlow("Plan an accessible visit", e.Firm("Museum"), e, Size(width, 590), [
            Text("access-reference", $"Visitor guide VA-{e.Key}. Use the {entrance}; the welcome desk is immediately inside."),
            Heading("services", "Routes and facilities", 2),
            Rows("access-table", ["Service", "Location", "Details"], facilities,
                PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight(1.8)),
            Heading("assistance", "Arrange assistance", 2),
            Text("contact", $"Contact the welcome desk before your visit and quote VA-{e.Key}. Staff can explain the route and available formats."),
            Text("access-end", $"Access guide VA-{e.Key}: {facilities.Count} facilities listed.")
        ]);
    }

    private static PdfDocument PublicUtilityTariffs(CompanyEdition e)
    {
        var width = 720 + e.Region * 18;
        var usage = 100 + 25 * e.Cycle;
        var effective = $"{2029 + e.Region}-0{e.Cycle + 1}-01";
        var placements = new List<PdfPlacement> {
            TicketTitle("tariff-title", "Compare electricity tariffs", 32, 27, width - 64, 23),
            At(Text("tariff-intro", $"{e.Firm("Energy Cooperative")} / TC-{e.Key}\nEffective {effective}; example uses {usage} kWh per month."),
                32, 71, width - 64, 58)
        };
        var cardWidth = (width - 88) / 3;
        string[] names = ["Steady", "Daylight", "Flexible"];
        string[] terms = ["Fixed unit price for one year.", "No fixed term; example assumes daytime use.", "Monthly price may change with notice."];
        for (var i = 0; i < names.Length; i++)
        {
            var standing = 4m + i * 1.25m + e.Region * .50m;
            var unit = .18m + i * .03m + e.Cycle * .01m;
            var total = standing + unit * usage;
            var x = 32 + i * (cardWidth + 12);
            placements.Add(Band($"tariff-card-{i}", x, 145, cardWidth, 215, i == 1 ? Warm : Pale));
            placements.Add(TicketTitle($"tariff-name-{i}", names[i], x + 12, 160, cardWidth - 24, 16));
            placements.Add(At(Text($"tariff-rate-{i}", $"Standing EUR {Money(standing)} / month\nUnit EUR {Money(unit)} / kWh\nExample EUR {Money(total)} / month"),
                x + 12, 201, cardWidth - 24, 91));
            placements.Add(At(Text($"tariff-term-{i}", terms[i]) with { Style = Compact }, x + 12, 308, cardWidth - 24, 43));
        }
        placements.Add(At(Text("tariff-end", $"TC-{e.Key}: example excludes taxes; compare actual use before choosing."),
            32, 386, width - 64, 38));
        return Document("Electricity tariff comparison", Sheet(Size(width, 448), [.. placements]));
    }

    private static PdfDocument PublicDisclosure(CompanyEdition e)
    {
        var count = 2 + e.Cycle;
        var blocks = new List<PdfBlock> {
            Heading("disclosure-index", "Public disclosure register"),
            Text("disclosure-ref", $"{e.Firm("Harbour Trust")} / disclosure PD-{e.Key}\nThe following records are published for public inspection.")
        };
        for (var i = 1; i <= count; i++)
            blocks.Add(new PdfLink($"open-record-{i}", $"Open appendix PA-{e.Key}-{Label(i)}", $"public-record-{i}"));
        blocks.Add(Text("disclosure-count", $"Register PD-{e.Key} lists {count} appendices."));
        var pages = new List<PdfPage> { BookFlow(A5, e.Firm("Harbour Trust"), blocks) with { Label = "Register" } };
        for (var i = 1; i <= count; i++)
        {
            var code = $"PA-{e.Key}-{Label(i)}";
            var width = 390 + e.Region * 20;
            pages.Add(Sheet(Size(width, 370 + (i % 2) * 45),
                TicketTitle($"public-record-{i}", $"Appendix {code}", 30, 28, width - 60, 19),
                At(Text($"public-entry-{i}", $"Record {code}\nSubject: berth maintenance decision {i}.\nReleased for public inspection in {2028 + e.Region}."),
                    30, 86, width - 60, 95),
                At(Text($"public-detail-{i}", $"Decision reference D-{e.Key}-{Label(i)}. The trust approved {i + e.Cycle + 1} inspection visits."),
                    30, 192, width - 60, 65),
                At(new PdfLink($"return-register-{i}", "Return to the disclosure register", "disclosure-index"),
                    30, 295, width - 60, 32)) with { Label = code });
        }
        return Document("Public disclosure packet", [.. pages]);
    }
}
