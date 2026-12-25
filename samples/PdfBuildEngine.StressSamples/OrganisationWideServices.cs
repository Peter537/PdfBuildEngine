using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private sealed record ServiceCustomer(string Name, string Site, string Locale, string Reply);

    private static readonly ServiceCustomer[] ServiceCustomers =
    [
        new("Atelier des\nÉcluses", "Dépôt du Canal", "fr-FR", "Accès confirmé"),
        new("Værkstedet\nØstergård", "Søndre Port", "da-DK", "Kvittering ønskes"),
        new("Cooperativa\nRío Claro", "Pabellón Norte", "es-ES", "Aviso recibido"),
        new("Lagerhaus\nBärenbrück", "Südtor", "de-DE", "Rückruf erbeten"),
        new("Estaleiro\nMaré Alta", "Armazém Sul", "pt-PT", "Visita confirmada"),
        new("Ängslyckans\nVerkstad", "Östra Gården", "sv-SE", "Tid bekräftad"),
        new("Þjónusta\nNorðurbakka", "Austurhlið", "is-IS", "Beiðni móttekin"),
        new("Comptoir\nde l’Étang", "Annexe Bât. 8", "fr-FR", "Demande reçue"),
        new("Smedjen\nved Åløbet", "Lagerfløjen", "da-DK", "Frist bekræftet"),
        new("Taller Bahía\ndel Ámbar", "Módulo Logístico", "es-ES", "Revisión pendiente"),
        new("Werkhof\nGroße Mühle", "Hofgebäude", "de-DE", "Termin bestätigt"),
        new("Cooperação\nVárzea", "Portão da Várzea", "pt-PT", "Aguardam resposta"),
        new("Sjölunds\nÅterbruk", "Västra Hallen", "sv-SE", "Svar mottaget"),
        new("Mælingar\nvið Ásbrú", "Suðurálma", "is-IS", "Tími staðfestur")
    ];

    private static IEnumerable<StressCase> CreateWideServiceCases(OrganisationEdition e)
    {
        yield return OrganisationCase("wide-service-disputes",
            "A 17-column billing dispute docket with localized claim amounts, evidence chains and a closing credit reconciliation.",
            e, WideServiceDisputes(e), minimumPages: 50);
        yield return OrganisationCase("wide-meter-register",
            "A 17-column utility meter register with rollover and replacement readings, locale-specific quantities and totals by unit.",
            e, WideMeterRegister(e), minimumPages: 50);
        yield return OrganisationCase("wide-coverage-renewals",
            "An 18-column coverage schedule with paired annual terms, signed premium changes and a disposition summary by tier.",
            e, WideCoverageRenewals(e), minimumPages: 50);
        yield return OrganisationCase("wide-access-appointments",
            "A 16-column access manifest with arrival windows, gate and escort coordination, multilingual replies and a group headcount.",
            e, WideAccessAppointments(e), minimumPages: 50);
    }

    private static PdfDocument WideServiceDisputes(OrganisationEdition e)
    {
        string[] states = ["Applied", "Declined", "Awaiting file", "Under review"];
        string[] reasons = ["Duplicate charge", "Missing visit", "Wrong tariff", "Incorrect hours", "Expired discount"];
        string[] queues = ["Billing", "Field desk", "Tariffs", "Timesheet", "Contracts"];
        string[] actions = ["Send credit advice", "Send evidence index", "Request dated voucher", "Verify delivery"];
        var groups = new (int Count, decimal Claimed, decimal Credit)[states.Length];
        var recordCount = ServiceRowCount(e);
        var rows = new List<string[]>(recordCount);
        var opening = new DateOnly(2028, 1, 8);
        var snapshot = opening.AddDays((recordCount - 1) / 4 + 2);
        for (var index = 1; index <= recordCount; index++)
        {
            var (customer, account) = ServiceAccount(e, index);
            var received = opening.AddDays((index - 1) / 4);
            var deadline = received.AddDays(8 + (index % 3) * 7);
            var state = (index + index / 9 + e.Region) % states.Length;
            var reason = (index + index / 7) % reasons.Length;
            var claimed = 42.35m + (index * 1973 % 950_000) / 100m;
            var credit = state == 0 ? -(claimed - index % 4 * 5m) : 0m;
            var (count, oldClaimed, oldCredit) = groups[state];
            groups[state] = (count + 1, oldClaimed + claimed, oldCredit + credit);
            var evidence = index % 6 == 0
                ? $"Invoice {Label(index + 5300, "00000")}\r\nSigned visit sheet\nCredit review memo"
                : $"Invoice {Label(index + 5300, "00000")}\n{(state == 2 ? "Voucher missing" : "Voucher attached")}";

            rows.Add([
                ServiceReference("D", e, index), account, customer.Name, customer.Locale,
                ServiceDate(received), ServiceDate(deadline), queues[reason], reasons[reason], $"F-{Label(index + 8100, "00000")}",
                ServiceNumber(claimed, customer.Locale), ServiceNumber(credit, customer.Locale), "EUR", states[state],
                state >= 2 ? Number(deadline.DayNumber - snapshot.DayNumber) : "",
                $"Team {Label((index + e.Profile) % 12 + 1)}", evidence, $"{actions[state]}\n{customer.Reply}"
            ]);
        }

        var ledger = WithRowLanguages(Rows("dispute-entries",
            ["Case", "Account", "Customer", "Locale", "Received", "Deadline", "Queue", "Reason", "File ref",
             "Claim EUR", "Credit EUR", "Currency", "State", "Days left", "Owner", "Evidence", "Next action"], rows,
            PdfColumn.Fixed(56), PdfColumn.Fixed(53), PdfColumn.Weight(), PdfColumn.Fixed(39), PdfColumn.Fixed(55),
            PdfColumn.Fixed(55), PdfColumn.Fixed(58), PdfColumn.Fixed(75), PdfColumn.Fixed(52),
            ServiceNumericColumn(62), ServiceNumericColumn(62), PdfColumn.Fixed(43), PdfColumn.Fixed(62),
            ServiceNumericColumn(50), PdfColumn.Fixed(62), PdfColumn.Weight(), PdfColumn.Weight(1.25)),
            Enumerable.Range(1, recordCount).Select(index => ServiceAccount(e, index).Customer.Locale),
            2, 9, 10) with
        {
            Style = TableInk with { FontSize = 8.5, TableHeaderFill = Warm }
        };
        var reconciliation = Rows("dispute-reconciliation", ["Disposition", "Cases", "Claimed EUR", "Applied credits EUR"],
            states.Select((state, i) => new[] { state, Number(groups[i].Count), Money(groups[i].Claimed), Money(groups[i].Credit) })
                .Append(["Control total", Number(recordCount), Money(groups.Sum(group => group.Claimed)), Money(groups.Sum(group => group.Credit))]),
            PdfColumn.Weight(), ServiceNumericColumn(90), ServiceNumericColumn(124), ServiceNumericColumn(124));
        return WideServiceDocument(e, "Customer billing dispute docket", Size(1130, 554), "Dispute control",
            $"Register of {Number(recordCount)} fictional disputes at {ServiceDate(snapshot)}. The deadline indicator is in calendar days and is blank after disposition. " +
            "Credits reduce the customer balance. Claim and credit cells use each customer’s decimal notation.",
            ledger, "Closing credit reconciliation", reconciliation, ServiceReference("D", e, recordCount));
    }

    private static PdfDocument WideMeterRegister(OrganisationEdition e)
    {
        string[] channels = ["Cold water", "District heat", "Power"];
        string[] units = ["m³", "MWh", "kWh"];
        string[] reads = ["Remote", "Field scan", "Estimate"];
        var groups = new (int Count, int Resets, decimal Consumption)[channels.Length];
        var recordCount = ServiceRowCount(e) + 70;
        var rows = new List<string[]>(recordCount);
        var january = new DateOnly(2028, 1, 1);
        for (var index = 1; index <= recordCount; index++)
        {
            var (customer, account) = ServiceAccount(e, index + 5);
            var channel = (index + index / 17 + e.Profile) % channels.Length;
            var month = january.AddMonths((index - 1) / 58);
            var usage = (index * 7919 % 58_500 + 177) / 100m;
            var reading = 231.11m + index * 3.17m;
            var rollover = index % 29 == 0;
            var replacement = !rollover && index % 41 == 0;
            var first = rollover ? 10_000m - usage / 2m : reading;
            var last = rollover ? usage / 2m : replacement ? usage + 100m : reading + usage;
            var (count, resets, total) = groups[channel];
            groups[channel] = (count + 1, resets + (rollover || replacement ? 1 : 0), total + usage);
            var note = rollover ? "10,000 dial limit" : replacement ? "New dial at 100.000" : "Normal interval";
            var readType = index % 11 == 0 && !rollover && !replacement ? reads[2] : reads[index % 2];
            var quality = readType == reads[2] ? "Provisional" : "Verified";
            rows.Add([
                ServiceReference("M", e, index), account, customer.Name, customer.Locale, customer.Site,
                $"MT-{Label(index, "00000")}", channels[channel], ServiceDate(month), ServiceDate(month.AddMonths(1)),
                ServiceNumber(first, customer.Locale, "N3"), ServiceNumber(last, customer.Locale, "N3"),
                ServiceNumber(usage, customer.Locale, "N3"), units[channel], readType, quality,
                $"Crew {Label((index + e.Region) % 24 + 1)}",
                $"{note}\n{customer.Reply}{(replacement ? "\nOpening dial frozen" : "")}"
            ]);
        }

        var ledger = WithRowLanguages(Rows("meter-entries",
            ["Read ref", "Account", "Customer", "Locale", "Service point", "Meter", "Channel", "From", "To",
             "Open dial", "Close dial", "Consumption", "Unit", "Reading", "Quality", "Reviewed by", "Exception and reply"], rows,
            PdfColumn.Fixed(56), PdfColumn.Fixed(53), PdfColumn.Weight(), PdfColumn.Fixed(39), PdfColumn.Weight(),
            PdfColumn.Fixed(61), PdfColumn.Fixed(61), PdfColumn.Fixed(56), PdfColumn.Fixed(56), ServiceNumericColumn(64),
            ServiceNumericColumn(64), ServiceNumericColumn(66), PdfColumn.Fixed(39), PdfColumn.Fixed(60), PdfColumn.Fixed(62),
            PdfColumn.Fixed(62), PdfColumn.Weight(1.15)),
            Enumerable.Range(1, recordCount).Select(index => ServiceAccount(e, index + 5).Customer.Locale),
            2, 4, 9, 10, 11) with
        {
            Style = TableInk with { FontSize = 8.5, TableHeaderFill = Pale }
        };
        var totals = Rows("meter-totals", ["Channel", "Unit", "Intervals", "Dial events", "Total consumption"],
            channels.Select((channel, i) => new[]
            {
                channel, units[i], Number(groups[i].Count), Number(groups[i].Resets),
                ServiceNumber(groups[i].Consumption, "en-GB", "N3")
            }), PdfColumn.Weight(), PdfColumn.Fixed(68), ServiceNumericColumn(92), ServiceNumericColumn(92), ServiceNumericColumn(145));
        return WideServiceDocument(e, "Utility meter interval register", Size(1100, 570), "Meter operations",
            $"Register of {Number(recordCount)} fictional monthly readings. Close minus open gives ordinary consumption. Rollovers use a 10,000-unit dial. " +
            "A replacement freezes the old dial at its opening and starts the new dial at 100.000. Provisional intervals are included in the channel totals.",
            ledger, "Reported consumption by channel", totals, ServiceReference("M", e, recordCount));
    }

    private static PdfDocument WideCoverageRenewals(OrganisationEdition e)
    {
        string[] tiers = ["Essential", "Field Plus", "Continuity", "Shared Sites"];
        string[] decisions = ["Accepted", "Review due", "Declined", "Waiver"];
        string[] next = ["Issue schedule", "Confirm site list", "Close offer", "Attach waiver"];
        var groups = new (int Count, int Accepted, decimal Current, decimal Proposed)[tiers.Length];
        var recordCount = ServiceRowCount(e) + 110;
        var rows = new List<string[]>(recordCount);
        var firstDay = new DateOnly(2028, 4, 1);
        for (var index = 1; index <= recordCount; index++)
        {
            var (customer, account) = ServiceAccount(e, index + 9);
            var tier = (index + index / 19 + e.Region) % tiers.Length;
            var decision = (index + index / 13 + e.Profile) % decisions.Length;
            var start = firstDay.AddDays((index - 1) / 6);
            var current = 125.60m + (index * 3209 % 1_080_000) / 100m;
            var adjustment = (index * 223 % 73_000 - 28_000) / 100m;
            var proposed = decision == 3 ? 0m : Math.Max(25m, current + adjustment);
            var (count, accepted, oldCurrent, oldProposed) = groups[tier];
            groups[tier] = (count + 1, accepted + (decision == 0 ? 1 : 0), oldCurrent + current, oldProposed + proposed);

            rows.Add([
                ServiceReference("R", e, index), account, customer.Name, customer.Locale, customer.Site, tiers[tier],
                ServiceDate(start.AddYears(-1)), ServiceDate(start), ServiceDate(start.AddYears(1).AddDays(-1)),
                ServiceDate(start.AddDays(-14)), Number(index % 11 + 1), ServiceNumber(current, customer.Locale),
                ServiceNumber(proposed, customer.Locale), ServiceNumber(proposed - current, customer.Locale),
                decisions[decision], $"Offer {Label(index + 3500, "00000")}", $"Desk {Label(tier + 1)}",
                $"{next[decision]}\n{customer.Reply}{(index % 10 == 0 ? "\nTranslate addendum" : "")}"
            ]);
        }

        var ledger = WithRowLanguages(Rows("renewal-schedules",
            ["Offer ref", "Account", "Customer", "Locale", "Site", "Tier", "Prior start", "New start",
             "New end", "Respond by", "Sites", "Current EUR", "Offer EUR", "Change EUR", "Decision",
             "Quote file", "Desk", "Next action and reply"], rows,
            PdfColumn.Fixed(56), PdfColumn.Fixed(53), PdfColumn.Weight(), PdfColumn.Fixed(39), PdfColumn.Weight(),
            PdfColumn.Fixed(64), PdfColumn.Fixed(57), PdfColumn.Fixed(57), PdfColumn.Fixed(57), PdfColumn.Fixed(57),
            ServiceNumericColumn(37), ServiceNumericColumn(67), ServiceNumericColumn(67), ServiceNumericColumn(67),
            PdfColumn.Fixed(65), PdfColumn.Fixed(63), PdfColumn.Fixed(44), PdfColumn.Weight(1.2)),
            Enumerable.Range(1, recordCount).Select(index => ServiceAccount(e, index + 9).Customer.Locale),
            2, 4, 11, 12, 13) with
        {
            Style = TableInk with { FontSize = 8.5, TableHeaderFill = Dust }
        };
        var summary = Rows("renewal-totals", ["Coverage tier", "Offers", "Accepted", "Current EUR", "Proposed EUR", "Change EUR"],
            tiers.Select((tier, i) => new[]
            {
                tier, Number(groups[i].Count), Number(groups[i].Accepted), Money(groups[i].Current),
                Money(groups[i].Proposed), Money(groups[i].Proposed - groups[i].Current)
            }), PdfColumn.Weight(), ServiceNumericColumn(80), ServiceNumericColumn(80),
            ServiceNumericColumn(109), ServiceNumericColumn(109), ServiceNumericColumn(109));
        return WideServiceDocument(e, "Service coverage renewal schedule", Size(1190, 566), "Coverage desk",
            $"A review of {Number(recordCount)} fictional annual EUR offers. The new term begins immediately after the prior annual term. " +
            "Waivers show zero proposed premium. The minimum non-waiver premium is EUR 25. The proposed total includes every disposition.",
            ledger, "Offers by coverage tier", summary, ServiceReference("R", e, recordCount));
    }

    private static PdfDocument WideAccessAppointments(OrganisationEdition e)
    {
        string[] actions = ["Induction", "Meter visit", "Equipment test", "Handover", "Inventory"];
        string[] statuses = ["Cleared", "Provisional", "Reschedule", "Cancelled"];
        string[] accessRules = ["Report at gate", "Escort confirmation", "Replace time slot", "Release gate slot"];
        var groups = new (int Count, int People)[statuses.Length];
        var recordCount = ServiceRowCount(e) + 40;
        var rows = new List<string[]>(recordCount);
        var firstDay = new DateOnly(2028, 3, 6);
        for (var index = 1; index <= recordCount; index++)
        {
            var (customer, account) = ServiceAccount(e, index + 12);
            var slot = (index - 1) % 10;
            var arrival = new TimeOnly(7, 40).AddMinutes(slot * 50);
            var status = (index + index / 31 + e.Region) % statuses.Length;
            var visitorCount = index % 8 + 1;
            var (count, people) = groups[status];
            groups[status] = (count + 1, people + visitorCount);
            var rule = status == 0 && visitorCount >= 6 ? "Use group entrance" : accessRules[status];
            rows.Add([
                ServiceReference("A", e, index), account, customer.Name, customer.Locale, customer.Site,
                ServiceDate(firstDay.AddDays((index - 1) / 10)), ServiceTime(arrival), ServiceTime(arrival.AddMinutes(25)),
                $"Gate {Label((index + e.Region) % 12 + 1)}", actions[(index + index / 19) % actions.Length],
                Number(visitorCount), status <= 1 ? $"Escort {Label(index % 22 + 1)}" : "",
                index % 9 == 0 ? "Step-free path" : "Standard path", statuses[status],
                $"Roster {Label(index + 6200, "00000")}",
                $"{rule}\n{customer.Reply}{(index % 9 == 0 ? "\nCheck access ramp" : "")}"
            ]);
        }

        var ledger = WithRowLanguages(Rows("access-slots",
            ["Slot ref", "Account", "Customer", "Locale", "Facility", "Visit day", "From", "Until", "Gate",
             "Purpose", "Guests", "Escort", "Path", "State", "Roster ref", "Route instruction and reply"], rows,
            PdfColumn.Fixed(56), PdfColumn.Fixed(53), PdfColumn.Weight(), PdfColumn.Fixed(39), PdfColumn.Weight(),
            PdfColumn.Fixed(57), PdfColumn.Fixed(45), PdfColumn.Fixed(45), PdfColumn.Fixed(43), PdfColumn.Fixed(76),
            ServiceNumericColumn(43), PdfColumn.Fixed(60), PdfColumn.Fixed(65), PdfColumn.Fixed(65), PdfColumn.Fixed(69),
            PdfColumn.Weight(1.25)),
            Enumerable.Range(1, recordCount).Select(index => ServiceAccount(e, index + 12).Customer.Locale),
            2, 4) with
        {
            Style = TableInk with { FontSize = 8.5, TableHeaderFill = new PdfColor(238, 229, 241) }
        };
        var headcount = Rows("access-headcount", ["Slot state", "Appointments", "Requested guests", "Cleared guests"],
            statuses.Select((status, i) => new[]
            {
                status, Number(groups[i].Count), Number(groups[i].People), Number(i == 0 ? groups[i].People : 0)
            }).Append(["Control total", Number(recordCount), Number(groups.Sum(group => group.People)), Number(groups[0].People)]),
            PdfColumn.Weight(), ServiceNumericColumn(110), ServiceNumericColumn(120), ServiceNumericColumn(120));
        return WideServiceDocument(e, "Customer facility access manifest", Size(1060, 548), "Visitor operations",
            $"Manifest of {Number(recordCount)} fictional access bookings. Times are local to the service desk, and every listed arrival window lasts 25 minutes. " +
            "Requested guests include every record. Only cleared appointments contribute to the operating headcount.",
            ledger, "Gate headcount by appointment state", headcount, ServiceReference("A", e, recordCount));
    }

    private static PdfDocument WideServiceDocument(OrganisationEdition e, string title, PdfPageSize size, string desk,
        string intro, PdfTable ledger, string summaryHeading, PdfTable summary, string lastRecord) =>
        Document(title, BookFlow(size, $"{e.Firm(desk)} / {e.Key}", [
            Heading("service-opening", title),
            Text("service-scope", intro),
            new PdfParagraph("service-desk-languages", [
                new("Recorded customer replies may predate the current state, for example "),
                new("«Reçu par l’e\u0301quipe»", "fr-FR"),
                new(", "),
                new("“Kvittering ønskes”", "da-DK"),
                new(", "),
                new("«Revisión pendiente»", "es-ES"),
                new(" and "),
                new("“Termin bestätigt”", "de-DE"),
                new(".")
            ]),
            new PdfLink("service-jump", "Open the closing summary", "service-closing"),
            ledger,
            new PdfPageBreak("service-closing-break"),
            Heading("service-closing", summaryHeading, 2),
            Text("service-last-record", $"Last entry in this edition: {lastRecord}."),
            summary,
            new PdfLink("service-return", "Return to the opening", "service-opening")
        ], margin: 27));

    private static (ServiceCustomer Customer, string Account) ServiceAccount(OrganisationEdition e, int index)
    {
        var customer = (index * 5 + index / 19 + e.Number) % ServiceCustomers.Length;
        return (ServiceCustomers[customer], $"CU-{e.Key}-{Label(customer + 1)}");
    }

    private static int ServiceRowCount(OrganisationEdition e) => 1_180 + e.Region * 28 + e.Profile * 18;
    private static string ServiceReference(string prefix, OrganisationEdition e, int index) => $"{prefix}-{e.Key}-{Label(index, "0000")}";
    private static string ServiceDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string ServiceTime(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
    private static string ServiceNumber(decimal value, string locale, string format = "N2") =>
        value.ToString(format, CultureInfo.GetCultureInfo(locale)).Replace('-', '−');
    private static PdfColumn ServiceNumericColumn(double width) => PdfColumn.Fixed(width) with { Alignment = PdfTextAlignment.Right };
}
