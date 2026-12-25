using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static IEnumerable<StressCase> CreateMinistryCases(OrganisationEdition e)
    {
        yield return OrganisationCase("ministry-estimates", "Supplementary estimates reconcile transfers, expenditure and unspent authority.", e, MinistryEstimates(e));
        yield return OrganisationCase("ministry-questions", "Parliamentary question index links to quantified written answers.", e, MinistryQuestions(e), 2);
        yield return OrganisationCase("ministry-consultation", "Consultation ballots link to a published disposition for each proposal.", e, MinistryConsultation(e), 2);
        yield return OrganisationCase("ministry-permit", "A permit decision links to conditions or corrective steps for two measured criteria.", e, MinistryPermit(e), 2);
        yield return OrganisationCase("ministry-procurement", "A procurement award ranks scored bids against a published price formula and tie rule.", e, MinistryProcurement(e));
        yield return OrganisationCase("ministry-infrastructure", "Planned and completed site work reconciles to a rolling outstanding balance.", e, MinistryInfrastructure(e));
        yield return OrganisationCase("ministry-grants", "Priority-ordered awards exhaust a finite fund and record the unfunded demand.", e, MinistryGrants(e));
        yield return OrganisationCase("ministry-service-notice", "A bilingual public counter notice links to a dated replacement shuttle timetable.", e, MinistryServiceNotice(e), 2, verifyArchive: e.Number == 1);
    }

    private static PdfDocument MinistryEstimates(OrganisationEdition e)
    {
        string[] services = ["Public archives", "Counter services", "Building repairs", "Mobile offices",
            "Map revision", "Visitor access", "Records storage", "Training"];
        var count = 3 + e.Profile % 6;
        var lines = new List<string[]>();
        var originalTotal = 0;
        var spentTotal = 0;
        var transferTotal = 0;
        for (var i = 0; i < count; i++)
        {
            var original = 600 + e.Number * 9 + i * 48;
            var transfer = i == count - 1 ? -transferTotal : ((e.Number + i * 3) % 11 - 5) * 9;
            var revised = original + transfer;
            var spent = revised * (48 + (e.Number + i * 7) % 46) / 100;
            lines.Add([services[(i + e.Region) % services.Length], Number(original), Number(transfer),
                Number(revised), Number(spent), Number(revised - spent)]);
            originalTotal += original;
            transferTotal += transfer;
            spentTotal += spent;
        }
        lines.Add(["Portfolio total", Number(originalTotal), Number(transferTotal), Number(originalTotal + transferTotal),
            Number(spentTotal), Number(originalTotal + transferTotal - spentTotal)]);
        var numeric = PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right };
        return Document("Supplementary estimates", BookFlow(Size(652 + 12 * e.Region, 350 + count * 13),
            "Treasury / Supply Committee", [
                Heading("estimates", "Supplementary estimates"),
                Text("vote", $"Treasury of {e.RegionName} / Vote SE-{e.Key} / financial year {2030 + e.Profile}"),
                Text("motion", "The committee is asked to transfer spending authority between the services below. Amounts are in thousands of crowns."),
                Rows("appropriations", ["Service", "Original", "Transfer", "Revised", "Spent", "Unspent"], lines,
                    PdfColumn.Weight(2.1), numeric, numeric, numeric, numeric, numeric),
                Heading("supply", "Supply motion", 2),
                Text("balance", $"The transfers leave the portfolio ceiling at {Number(originalTotal + transferTotal)} thousand crowns. After recorded expenditure, {Number(originalTotal + transferTotal - spentTotal)} thousand crowns remain available.")
            ], 30));
    }

    private static PdfDocument MinistryQuestions(OrganisationEdition e)
    {
        (string Topic, string Unit, string Evidence)[] subjects = [
            ("Reading room access", "seat requests", "Reading room booking ledger"),
            ("Map corrections", "map amendments", "Weekly cartography return"),
            ("Crossing inspections", "inspection requests", "District crossing register"),
            ("Record copies", "copy requests", "Records counter receipt book"),
            ("Venue access", "access enquiries", "Public venues duty log"),
            ("Mobile service", "requests for mobile visits", "Travelling desk return"),
            ("Public enquiries", "written enquiries", "Correspondence register"),
            ("Sign renewal", "sign orders", "Wayfinding work order book")
        ];
        var index = new List<PdfBlock> {
            Heading("question-index", "Questions for written answer"),
            Text("sitting", $"{e.RegionName} Assembly / Sitting paper WQ-{e.Key} / Office of Public Services"),
            Text("scope", "The clerk asked each desk for its intake, completed work and outstanding cases from the same reporting period.")
        };
        var answers = new List<PdfBlock>();
        for (var i = 0; i < 2 + e.Profile % 7; i++)
        {
            var (topic, unit, evidence) = subjects[(e.Region + i) % subjects.Length];
            var code = $"WQ-{e.Key}-{Label(i + 1)}";
            var received = 23 + e.Number * 2 + i * 7;
            var pending = (e.Number + i * 4) % 15;
            index.Add(new PdfLink($"entry-{i}", $"{code}   {topic}", $"answer-{i}"));
            answers.Add(Heading($"answer-{i}", $"{code} / {topic}", 2));
            answers.Add(Text($"question-{i}", $"How many {unit} did the desk receive, and how many were still open at the close of the period?"));
            answers.Add(Text($"reply-{i}", $"Minister's reply. Of {received} new {unit}, staff completed {received - pending}. Outstanding from this intake: {pending}."));
            answers.Add(Text($"source-{i}", $"Source: {evidence}, return {e.Number * 20 + i}.") with { Style = Small });
            answers.Add(new PdfLink($"return-{i}", "Question index", "question-index"));
        }
        return Document("Questions for written answer",
            BookFlow(Size(411, 484), "Assembly / Order paper", index, 30) with { Label = "Question index" },
            BookFlow(Size(435 + 9 * e.Region, 490), "Assembly / Written answers", answers, 32) with { Label = "Answers" });
    }

    private static PdfDocument MinistryConsultation(OrganisationEdition e)
    {
        (string Proposal, string Trial)[] topics = [
            ("Extend Saturday hours", "alternate Saturdays at one desk"),
            ("Offer paper reminders", "paper reminders at the archive desk"),
            ("Add an evening counter", "one late opening each month"),
            ("Publish queue times", "queue times at the busiest entrance"),
            ("Accept walk-in bookings", "a reserved block of walk-in appointments"),
            ("Open a quiet waiting area", "a partitioned area at the main office")
        ];
        var ballots = new List<string[]>();
        var decisions = new List<PdfBlock>();
        var total = 0;
        for (var i = 0; i < 3 + e.Profile % 4; i++)
        {
            var (proposal, trial) = topics[(i + e.Region) % topics.Length];
            var adopt = 5 + (e.Number * 2 + i * 7) % 27;
            var pilot = 5 + (e.Number * 3 + i * 11) % 27;
            var retain = 5 + (e.Number + i * 5) % 27;
            var turnout = adopt + pilot + retain;
            total += turnout;
            ballots.Add([proposal, Number(adopt), Number(pilot), Number(retain), Number(turnout)]);
            var action = adopt > Math.Max(pilot, retain) ? "Adopt the proposal across all service desks."
                : retain >= Math.Max(adopt, pilot) ? "Retain the existing arrangement for this review period."
                : $"Pilot {trial} before the next review.";
            decisions.Add(Heading($"proposal-{i}", proposal, 3));
            decisions.Add(Text($"decision-{i}", $"{action} Ballots cast on this item: {turnout}."));
        }
        return Document("Public counter consultation", BookFlow(Size(490 + 10 * e.Region, 482),
            "Public Administration / Consultation Office", [
                Heading("consultation", "Public counter consultation"),
                Text("remit", $"Decision paper CC-{e.Key} / {e.RegionName} / Responses on proposed changes to the public counter service."),
                Text("ballot-rule", "Each respondent could vote once on each proposal. The option with most votes wins. Ties favour the least change: retain first, then pilot, then adopt."),
                Rows("ballots", ["Proposal", "Adopt", "Pilot", "Retain", "Votes"], ballots,
                    PdfColumn.Weight(2.9), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight()),
                Text("turnout", $"Votes across all proposals: {total}. Respondents could skip individual proposals."),
                new PdfLink("see-disposition", "Read the ministry's decisions", "disposition"),
                new PdfPageBreak("disposition-leaf"),
                Heading("disposition", "Disposition of proposals", 2),
                .. decisions,
                new PdfLink("return-to-ballots", "Return to the consultation results", "ballots")
            ], 32));
    }

    private static PdfDocument MinistryPermit(OrganisationEdition e)
    {
        const decimal minimumWidth = 1.80m;
        var width = minimumWidth + ((e.Number + e.Profile) % 5 - 2) * .10m;
        var limit = 3 + e.Region;
        var days = limit + (e.Number % 3 - 1);
        var pathOK = width >= minimumWidth;
        var termOK = days <= limit;
        var granted = pathOK && termOK;
        var widthText = width.ToString("0.00", CultureInfo.InvariantCulture);
        var result = granted ? "Permit granted" : "Permit deferred";
        var code = $"CP-{e.Key}";
        var start = new DateOnly(2031, e.Profile + 1, 4 + e.Region);
        var firstDay = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var lastDay = start.AddDays(days - 1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var letter = BookFlow(A5, "Agency for Public Space / Permits", [
            Heading("permit-result", result),
            Text("applicant", $"Decision {code} / {e.RegionName} district\nApplication: reserve a public square for a travelling exhibition."),
            Text("permit-period", $"Requested dates {firstDay} through {lastDay}, inclusive."),
            Rows("assess", ["Criterion", "Required", "Proposed", "Finding"], [
                ["Clear footpath", "At least 1.80 m", widthText + " m", pathOK ? "Met" : "Too narrow"],
                ["Occupation", $"At most {limit} days", $"{days} days", termOK ? "Met" : "Too long"]
            ], PdfColumn.Weight(1.35), PdfColumn.Weight(1.7), PdfColumn.Weight(), PdfColumn.Weight()),
            Text("basis", granted ? "Both requirements are met. The permit holder must display the instrument at the site."
                : "The agency has deferred the application. Submit the corrections listed on the review slip."),
            new PdfLink("permit-slip", granted ? "Open the site instrument" : "Open the review slip", "permit-instrument")
        ], 29) with { Label = "Decision" };
        var actions = new List<PdfListItem>();
        if (granted)
        {
            actions.Add(new("1", $"Keep a clear footpath of at least {widthText} m."));
            actions.Add(new("2", $"Clear the site by the end of {lastDay}."));
        }
        else
        {
            if (!pathOK)
                actions.Add(new("1", $"Revise the drawing to show a 1.80 m clear path.\nThe submitted width is {widthText} m."));
            if (!termOK)
                actions.Add(new(Number(actions.Count + 1), $"Shorten the {days}-day request.\nThe limit is {limit} days."));
        }
        var slip = BookFlow(Size(354 + e.Region * 7, 354), "Public space / Field copy", [
            Heading("permit-instrument", granted ? "Site instrument" : "Review slip"),
            Text("field-id", $"{code} / {result} / Plot {101 + e.Number}"),
            new PdfList("permit-actions", [.. actions], PdfListNumbering.Decimal),
            new PdfLink("permit-return", "Return to the decision and measurements", "permit-result")
        ], 27) with { Label = granted ? "Instrument" : "Review slip" };
        return Document("Exhibition occupation decision", letter, slip);
    }

    private static PdfDocument MinistryProcurement(OrganisationEdition e)
    {
        string[] suppliers = ["Copper Beam", "Elm Ledger", "Moss Cabinet", "Pine Cabinetry", "Reed & Rail", "Slate Studio"];
        var bids = Enumerable.Range(0, 3 + e.Profile % 4).Select(i =>
        {
            var price = 4600 + e.Number * 37 + (i * 631 + e.Profile * i * 307) % 2200;
            var quality = 37 + (e.Number + i * 9) % 24;
            if (e.Profile == 0 && i < 2)
            {
                price = 4000 + e.Number * 37;
                quality = 60;
            }
            return (Name: suppliers[(i + e.Region) % suppliers.Length], Price: price, Quality: quality);
        }).ToArray();
        var low = bids.Min(b => b.Price);
        var ranked = bids.Select(b =>
        {
            var priceScore = decimal.Round(40m * low / b.Price, 2, MidpointRounding.AwayFromZero);
            return (b.Name, b.Price, b.Quality, PriceScore: priceScore, Score: b.Quality + priceScore);
        }).OrderByDescending(b => b.Score).ThenBy(b => b.Price).ThenBy(b => b.Name, StringComparer.Ordinal).ToArray();
        var placed = ranked.Select((b, i) => new[] {
            Number(i + 1), b.Name, Number(b.Price), Number(b.Quality), Money(b.PriceScore), Money(b.Score)
        });
        var winner = ranked[0];
        var width = 645 + 12 * e.Region;
        var page = Sheet(Size(width, 413),
            Band("tender-band", 0, 0, width, 12, Blue),
            TicketTitle("award", "Furniture framework award", 32, 28, width - 64, 23),
            At(Text("tender", $"Central Purchasing Office / {e.RegionName} / Competition PF-{e.Key}"), 32, 70, width - 64, 27),
            At(Text("formula", "Quality contributes up to 60 points. For price, divide the lowest bid by the offered bid, multiply by 40 and round to two decimal places. Tied totals favour the lower price, then supplier name in alphabetical order."),
                32, 112, width - 64, 52),
            At(Rows("bids", ["Rank", "Supplier", "Bid (crowns)", "Quality", "Price points", "Total"], placed,
                PdfColumn.Fixed(41), PdfColumn.Weight(1.75), PdfColumn.Weight(1.25), PdfColumn.Weight(), PdfColumn.Weight(1.25), PdfColumn.Weight()),
                32, 176, width - 64, 142),
            Divider("award-rule", 32, 326, width - 64),
            At(Text("award-record", $"Awarded to {winner.Name} for {Number(winner.Price)} crowns. Final score: {Money(winner.Score)} of 100."),
                32, 346, width - 64, 44)) with { Label = "Award record" };
        return Document("Furniture framework award", page);
    }

    private static PdfDocument MinistryInfrastructure(OrganisationEdition e)
    {
        var opening = 4 + e.Number;
        var outstanding = opening;
        var works = new List<(string Week, int Planned, int Completed, int Outstanding)>();
        for (var i = 1; i <= 4 + e.Profile % 5; i++)
        {
            var planned = 10 + (e.Number * 2 + i * 3) % 19;
            var completed = Math.Min(outstanding + planned, planned + ((e.Number + i * 4) % 11 - 5));
            outstanding += planned - completed;
            works.Add(("W" + Label(i), planned, completed, outstanding));
        }
        var chart = new PdfChart("work-series", PdfChartKind.Bar, "Resurfacing jobs by week",
            $"Weekly new and completed resurfacing jobs. Outstanding work moved from {opening} to {outstanding} jobs.",
            [.. works.Select(w => w.Week)], [new("New jobs", [.. works.Select(w => (double)w.Planned)]),
                new("Completed", [.. works.Select(w => (double)w.Completed)])], "jobs", AxisMinimum: 0, FlowHeight: 169);
        return Document("Resurfacing performance return", BookFlow(Size(553 + e.Region * 10, 594),
            "Public Works / Network Maintenance", [
                Heading("performance", "Resurfacing performance return"),
                Text("district", $"District {e.RegionName} / Works return IW-{e.Key}. Opening worklist: {opening} jobs."),
                chart,
                Heading("worklist", "Outstanding at weekly close", 2),
                Rows("work-balances", ["Week", "Change in jobs", "Outstanding jobs"], works.Select(w => new[] {
                    w.Week, Label(w.Planned - w.Completed, "+0;-0;0"), Number(w.Outstanding)
                })),
                Text("work-close", $"Closing worklist: {outstanding} jobs. Over the reporting period, {works.Sum(w => w.Planned)} jobs entered the plan and {works.Sum(w => w.Completed)} were completed.")
            ], 32));
    }

    private static PdfDocument MinistryGrants(OrganisationEdition e)
    {
        string[] projects = ["Reading room", "Hall lighting", "Garden shelter", "Cycle stands", "Way markers", "Quiet room"];
        var count = 8 + e.Profile * 6 + e.Region * 2;
        var requests = Enumerable.Range(1, count).Select(i => 500 + ((e.Number + i * 7) % 18) * 125).ToArray();
        var fund = requests.Take(count / 2).Sum() + (e.Profile % 2 == 0 ? 0 : requests[count / 2] / 2);
        var balance = fund;
        var rows = new List<string[]>();
        for (var i = 0; i < requests.Length; i++)
        {
            var granted = Math.Min(requests[i], balance);
            balance -= granted;
            var status = granted == requests[i] ? "Full" : granted == 0 ? "Waitlist" : "Partial";
            rows.Add([Label(i + 1), $"G-{e.Key}-{Label(i + 1)}", projects[(e.Region + i) % projects.Length],
                Number(requests[i]), Number(granted), Number(balance), status]);
        }
        return Document("Community premises grant register", BookFlow(Size(620 + 10 * e.Region, 380 + 10 * e.Region),
            "Civic Facilities / Grants Secretariat", [
                Heading("grant-register", "Community premises grant register"),
                Text("grant-policy", $"Round G-{e.Key} / {e.RegionName}. Pay applications in priority order. Offer the last available balance as a partial award. Unfunded applicants enter the waitlist."),
                Text("grant-fund", $"Fund available: {fund} crowns. Eligible applications: {count}."),
                Rows("grant-entries", ["Priority", "File", "Project", "Asked", "Award", "Balance", "Status"], rows,
                    PdfColumn.Fixed(49), PdfColumn.Fixed(78), PdfColumn.Weight(1.6), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight()),
                Heading("grant-close", "End of award register", 2),
                Text("grant-result", $"Awarded: {fund - balance} crowns. Remaining fund: {balance} crowns. Unfunded demand: {requests.Sum() - (fund - balance)} crowns.")
            ], 28));
    }

    private static PdfDocument MinistryServiceNotice(OrganisationEdition e)
    {
        var code = $"RS-{e.Key}";
        var hall = 2 + e.Region;
        var gate = 1 + e.Profile;
        var start = new DateOnly(2030, 1 + e.Profile, 9 + e.Region);
        var date = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var width = 527 + 13 * e.Region;
        var column = (width - 88) / 2;
        var notice = Sheet(Size(width, 345),
            Band("service-band", 0, 0, width, 13, Teal),
            TicketTitle("relocation", "Temporary records counter", 28, 30, width - 56, 23),
            At(Text("issuer", $"{e.RegionName} / Records Agency / {code} / {date}"), 28, 73, width - 56, 30),
            At(Heading("en-title", "English", 2), 28, 120, column, 28),
            At(Text("en-body", $"On {date}, the records counter moves to Hall {hall}. Take the shuttle from Gate {gate}. Keep your appointment number. The driver can deploy the boarding ramp."),
                28, 159, column, 117),
            At(Heading("da-title", "Dansk", 2), 60 + column, 120, column, 28),
            At(new PdfParagraph("da-body", [new($"Den {date} flytter arkivets skranke til hal {hall}. Tag bussen fra port {gate}. Behold dit aftalenummer. Føreren kan lægge rampen ud.", "da-DK")]),
                60 + column, 159, column, 117),
            At(new PdfLink("timetable-link", "Shuttle departures / Bussens afgange", "departures"), 28, 294, width - 56, 24))
            with { Label = "Notice" };
        var timetable = Enumerable.Range(0, 4 + e.Profile).Select(i =>
        {
            var minute = 8 * 60 + (e.Number % 8) * 5 + i * (33 + e.Region * 2);
            return new[] { Number(i + 1), OperationClock(minute), OperationClock(minute + 7 + e.Region) };
        });
        var schedule = BookFlow(Size(362 + 9 * e.Region, 475), $"{code} / {date}", [
            Heading("departures", $"{code} / G{gate} – H{hall}"),
            new PdfParagraph("route", [new($"Trip times from Gate {gate} (G{gate}) to Hall {hall} (H{hall}).\n"),
                new($"Tider for hver tur fra port {gate} (G{gate}) til hal {hall} (H{hall}).", "da-DK")]),
            Rows("shuttles", ["#", $"G{gate}", $"H{hall}"], timetable),
            new PdfParagraph("fare", [new("Travel is free. "), new("Turen er gratis.", "da-DK")]),
            new PdfLink("notice-link", "Service notice / Meddelelse", "relocation")
        ], 26) with { Label = "Shuttle" };
        return Document("Temporary records counter", notice, schedule);
    }
}
