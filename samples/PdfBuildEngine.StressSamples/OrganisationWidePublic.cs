using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static readonly (string Place, string Language)[] WidePublicLocalities =
    [
        ("Ærøskøbing", "da-DK"), ("Saint-Malo", "fr-FR"), ("Córdoba", "es-ES"),
        ("Düsseldorf", "de-DE"), ("Évora", "pt-PT"), ("Galway", "en-IE"),
        ("Neuchâtel", "fr-CH"), ("København", "da-DK")
    ];

    private static readonly string[] WidePublicGivenNames =
    [
        "Åse", "Émile", "Inés", "Jürgen", "João", "Zoë", "Rene\u0301e", "André",
        "Anna", "Lars", "Marie", "Henrik", "Sofia", "Nils", "Clara", "Johan",
        "Lucía", "Oskar", "Isabel", "Pierre", "Marta", "Thomas", "Hélène", "Frederik",
        "Elise", "David", "Léa", "Martin", "Sara", "Antoine", "Eva", "Mikkel"
    ];

    private static readonly string[] WidePublicFamilyNames =
    [
        "Møller", "Noël", "Muñoz", "Weiß", "Araújo", "O'Brien", "Müller", "Sørensen",
        "Nielsen", "Larsen", "Jensen", "Laurent", "Bernard", "Moreau", "Roux", "Petit",
        "García", "Romero", "Vega", "Ortega", "Silva", "Costa", "Santos", "Lima",
        "Schmidt", "Fischer", "Weber", "Keller", "Berg", "Dahl", "Lind", "Holm",
        "Andersen", "Hansen", "Christensen", "Poulsen", "Dupont", "Lefèvre", "Mercier", "Faure",
        "Navarro", "Serrano", "Castro", "Molina", "Pereira", "Oliveira", "Sousa", "Ribeiro",
        "Wagner", "Becker", "Hoffmann", "Schulz", "Krüger", "Braun", "Vogel", "Koch",
        "Moore", "Walsh", "Ryan", "Kelly", "Byrne", "Murray", "Olsen", "Hauge"
    ];

    private static (string Name, string Place, string Language) WidePublicPerson(int i, int edition, int family)
    {
        var locale = WidePublicLocalities[(i + edition) % WidePublicLocalities.Length];
        var serial = ((i - 1) * 137 + edition * 61 + family * 503) % (WidePublicGivenNames.Length * WidePublicFamilyNames.Length);
        var given = WidePublicGivenNames[serial % WidePublicGivenNames.Length];
        var surname = WidePublicFamilyNames[serial / WidePublicGivenNames.Length];
        return ($"{given} {surname}", locale.Place, locale.Language);
    }

    private static IEnumerable<StressCase> CreateWidePublicCases(OrganisationEdition e)
    {
        if (e.Number is not (1 or 18 or 33 or 48))
            yield break;

        yield return OrganisationCase("wide-permit-renewals", "Landscape permit renewal register with multilingual fictional applicants, expiry dates, fee waivers and outcome counts.", e, WidePermitRenewals(e), minimumPages: 50);
        yield return OrganisationCase("wide-grant-allocation", "Landscape public grant allocation schedule with requested and awarded amounts, conditions and reconciled awards.", e, WideGrantAllocation(e), minimumPages: 50);
        yield return OrganisationCase("wide-consultation-register", "Landscape public consultation response register with language, channel, topic, disposition and follow-up tracking.", e, WideConsultation(e), minimumPages: 50);
        yield return OrganisationCase("wide-support-referrals", "Landscape nonprofit referral register with synthetic participants, consent, support sessions and closed or open cases.", e, WideSupportReferrals(e), minimumPages: 50);
    }

    private static CultureInfo WidePublicCulture(OrganisationEdition e) => CultureInfo.GetCultureInfo(e.Number switch
    {
        1 => "en-GB", 18 => "fr-FR", 33 => "da-DK", _ => "de-DE"
    });

    private static string WideDate(DateOnly date, CultureInfo culture) => date.ToString("d", culture);
    private static string WideAmount(decimal value, CultureInfo culture) => value.ToString("N2", culture);
    private static string WideCount(int value, CultureInfo culture) => value.ToString("N0", culture);

    // Tables do not wrap cells automatically. Keep each explicit line within the narrowest column.
    private static string WidePublicCell(string value)
    {
        const int maxCharacters = 11;
        var lines = new List<string>();
        foreach (var original in value.Split('\n'))
        {
            var line = "";
            foreach (var word in original.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var remaining = word;
                while (remaining.Length > maxCharacters)
                {
                    if (line.Length != 0) { lines.Add(line); line = ""; }
                    lines.Add(remaining[..maxCharacters]);
                    remaining = remaining[maxCharacters..];
                }
                if (line.Length != 0 && line.Length + 1 + remaining.Length > maxCharacters)
                {
                    lines.Add(line);
                    line = "";
                }
                line = line.Length == 0 ? remaining : $"{line} {remaining}";
            }
            lines.Add(line);
        }
        return string.Join("\n", lines);
    }

    private static PdfDocument WidePublicDocument(OrganisationEdition e, string title, string explanation,
        string[] headers, List<string[]> rows, string closing, int width, int localeColumn,
        int[] localTextColumns, int[] dateColumns, params int[] numericColumns)
    {
        PdfColumn[] columns = [PdfColumn.Weight(1.05), PdfColumn.Weight(1.05), PdfColumn.Weight(1.25),
            PdfColumn.Weight(1.05), PdfColumn.Weight(1), PdfColumn.Weight(1), PdfColumn.Weight(1),
            PdfColumn.Weight(1), PdfColumn.Weight(1), PdfColumn.Weight(1), PdfColumn.Weight(1),
            PdfColumn.Weight(1), PdfColumn.Weight(1), PdfColumn.Weight(1.2)];
        foreach (var index in numericColumns)
            columns[index] = columns[index] with { Alignment = PdfTextAlignment.Right };
        var table = Rows("wide-public-register", headers.Select(WidePublicCell).ToArray(),
            rows.Select(row => row.Select(WidePublicCell).ToArray()), columns);
        table = WithRowLanguages(table, rows.Select(row => row[localeColumn]), localTextColumns);
        table = WithRowLanguages(table, Enumerable.Repeat(WidePublicCulture(e).Name, rows.Count), [.. dateColumns, .. numericColumns]);
        var body = new PdfBlock[]
        {
            Heading("wide-public-title", title),
            Text("wide-public-edition", $"{e.RegionName} / Synthetic administrative edition {e.Key} / {rows.Count} records"),
            Text("wide-public-method", explanation),
            new PdfParagraph("wide-public-languages", [new("Language examples: "),
                new("Sagsoplysninger gennemgås.", "da-DK"), new(" / "),
                new("Données vérifiées.", "fr-FR"), new(" / "),
                new("Revisión de datos.", "es-ES")]),
            new PdfLink("wide-public-summary-link", "Open the closing reconciliation", "wide-public-closing"),
            table,
            new PdfPageBreak("wide-public-close-break"),
            Heading("wide-public-closing", "Closing reconciliation", 2),
            Text("wide-public-totals", closing),
            new PdfLink("wide-public-return", "Return to the register opening", "wide-public-title")
        };
        return Document(title, BookFlow(Size(width, 600), title, body, margin: 25) with { Label = "Register" });
    }

    private static PdfDocument WidePermitRenewals(OrganisationEdition e)
    {
        var culture = WidePublicCulture(e);
        string[] permits = ["Market stall", "Street café", "Music venue", "Mobile vendor", "Public event", "Pier access"];
        string[] outcomes = ["Renewed", "Pending", "Withdrawn", "Renewed", "Conditions"];
        var rows = new List<string[]>();
        var counts = new int[outcomes.Length];
        decimal assessed = 0m;
        for (var i = 1; i <= 960; i++)
        {
            var person = WidePublicPerson(i, e.Number, 0);
            var status = (i + e.Number) % outcomes.Length;
            var received = new DateOnly(2026, 1, 2).AddDays((i * 7 + e.Number) % 350);
            var expiry = received.AddDays(30 + (i % 4) * 15);
            var fee = status == 2 || i % 13 == 0 ? 0m : 45m + (i % 9) * 12.50m;
            counts[status]++;
            assessed += fee;
            rows.Add([$"PR-{e.Key}-{i:0000}", person.Name, $"{person.Place}\nSector {1 + i % 12}", permits[i % permits.Length],
                person.Language, WideDate(received, culture), WideDate(expiry, culture), $"Zone {1 + i % 8}",
                i % 2 == 0 ? "Desk" : "Online", status == 2 ? "Withdrawn" : i % 13 == 0 ? "Waived" : "Standard",
                WideAmount(fee, culture), outcomes[status], i % 3 == 0 ? "Inspection" : "File review",
                status == 4 ? "Access plan due" : status == 1 ? "Awaiting review" : "Recorded"]);
        }
        return WidePublicDocument(e, "Permit renewal register", "Fees are assessed at intake; withdrawn applications and fee waivers carry zero. Outcomes and the total fee below cover every listed application.",
            ["Reference", "Applicant", "Locality", "Permit", "Language", "Received", "Expiry", "District", "Channel", "Fee basis", "Fee EUR", "Outcome", "Check", "Next action"], rows,
            $"Applications: {WideCount(rows.Count, culture)}. Renewed: {WideCount(counts[0] + counts[3], culture)}; pending: {WideCount(counts[1], culture)}; withdrawn: {WideCount(counts[2], culture)}; conditions: {WideCount(counts[4], culture)}. Assessed fees EUR {WideAmount(assessed, culture)}.", 1030, 4, [1], [5, 6], 10);
    }

    private static PdfDocument WideGrantAllocation(OrganisationEdition e)
    {
        var culture = WidePublicCulture(e);
        string[] projects = ["Library hours", "Repair café", "Seed exchange", "Youth music", "River access", "Food pantry"];
        string[] districts = ["North quay", "West fields", "Old harbour", "East ward", "South bank", "Hill ward"];
        var rows = new List<string[]>();
        decimal requestedTotal = 0, awardedTotal = 0;
        var held = 0; var declined = 0;
        for (var i = 1; i <= 960; i++)
        {
            var person = WidePublicPerson(i, e.Number, 1);
            var requested = 800m + (i % 31) * 125.50m;
            var decision = (i + e.Number) % 5;
            var awarded = decision == 0 ? 0m : decision == 1 ? requested - 250m : requested;
            requestedTotal += requested; awardedTotal += awarded;
            if (decision == 2) held++;
            if (decision == 0) declined++;
            rows.Add([$"GA-{e.Key}-{i:0000}", $"Group {i:0000}\nLocal association", projects[i % projects.Length], districts[i % districts.Length],
                person.Name, person.Language, WideDate(new DateOnly(2026, 2, 1).AddDays(i % 180), culture),
                $"Round {1 + i % 4}", WideAmount(requested, culture), WideAmount(awarded, culture),
                decision == 0 ? "Declined" : decision == 1 ? "Reduced" : "Approved",
                decision == 2 ? "Held" : awarded == 0 ? "None" : "Released",
                decision == 2 ? "Plan due" : "Complete", $"Panel {1 + i % 6}"]);
        }
        return WidePublicDocument(e, "Community grant allocation schedule", "Awarded amounts include held grants; declined applications have zero award. A reduced award is EUR 250.00 below the request.",
            ["Reference", "Applicant", "Project", "District", "Contact", "Language", "Submitted", "Round", "Asked EUR", "Award EUR", "Decision", "Payment", "Condition", "Panel"], rows,
            $"Applications: {WideCount(rows.Count, culture)}; declined: {WideCount(declined, culture)}; held awards: {WideCount(held, culture)}. Requested EUR {WideAmount(requestedTotal, culture)}; awarded EUR {WideAmount(awardedTotal, culture)}.", 1090, 5, [4], [6], 8, 9);
    }

    private static PdfDocument WideConsultation(OrganisationEdition e)
    {
        var culture = WidePublicCulture(e);
        string[] topics = ["Cycle routes", "Bus stops", "Tree cover", "Flood access", "Market hours", "Street lighting"];
        string[] views = ["Support", "Object", "Mixed", "Question"];
        string[] actions = ["Evidence logged", "Design review", "Reply sent", "Out of scope"];
        var rows = new List<string[]>();
        var actionCounts = new int[actions.Length];
        for (var i = 1; i <= 960; i++)
        {
            var person = WidePublicPerson(i, e.Number, 2);
            var action = (i / 3 + e.Number) % actions.Length;
            actionCounts[action]++;
            rows.Add([$"CR-{e.Key}-{i:0000}", person.Name, $"{person.Place}\nSector {1 + i % 12}", person.Language, topics[i % topics.Length],
                views[(i / 2) % views.Length], i % 3 == 0 ? "Workshop" : i % 3 == 1 ? "Online" : "Paper",
                WideDate(new DateOnly(2026, 3, 1).AddDays(i % 90), culture), $"Ward {1 + i % 8}",
                i % 4 == 0 ? "Group" : "Individual", action != 2 && i % 5 == 0 ? "No" : "Yes", actions[action],
                action == 1 ? "Planner" : action == 2 ? "Engagement" : "Records", action == 1 ? "Open" : "Closed"]);
        }
        return WidePublicDocument(e, "Public consultation response register", "Each record is a fictional response. The disposition records how the response was handled, not whether its view was accepted.",
            ["Reference", "Respondent", "Locality", "Language", "Topic", "Position", "Channel", "Received", "Ward", "Respondent type", "Reply wanted", "Disposition", "Team", "Follow-up"], rows,
            $"Responses: {WideCount(rows.Count, culture)}. Evidence logged: {WideCount(actionCounts[0], culture)}; design review: {WideCount(actionCounts[1], culture)}; reply sent: {WideCount(actionCounts[2], culture)}; out of scope: {WideCount(actionCounts[3], culture)}. Open follow-ups: {WideCount(actionCounts[1], culture)}.", 1150, 3, [1], [7]);
    }

    private static PdfDocument WideSupportReferrals(OrganisationEdition e)
    {
        var culture = WidePublicCulture(e);
        string[] programmes = ["Food access", "Travel help", "Digital skills", "Home energy", "Job coaching", "Language club"];
        string[] sources = ["Library", "Community desk", "Self referral", "Partner group"];
        var rows = new List<string[]>();
        var open = 0; var sessionsTotal = 0; var consented = 0;
        for (var i = 1; i <= 960; i++)
        {
            var person = WidePublicPerson(i, e.Number, 3);
            var consent = i % 7 != 0;
            var sessions = consent ? i % 6 : 0;
            var isOpen = consent && i % 3 == 0;
            if (isOpen) open++;
            if (consent) consented++;
            sessionsTotal += sessions;
            rows.Add([$"SR-{e.Key}-{i:0000}", person.Name, $"{person.Place}\nSector {1 + i % 12}", person.Language, programmes[i % programmes.Length],
                sources[(i / 2) % sources.Length], WideDate(new DateOnly(2026, 1, 5).AddDays(i % 330), culture),
                consent ? "Yes" : "No", sessions.ToString(culture), isOpen ? "Open" : consent ? "Closed" : "Not started",
                consent ? $"Team {1 + i % 5}" : "Unassigned", !consent ? "Consent due" : isOpen ? "Review due" : "None",
                i % 2 == 0 ? "Phone" : "In person", consent ? "Agreed" : "Await consent"]);
        }
        return WidePublicDocument(e, "Community support referral register", "All participants and referrals are synthetic. Cases without recorded consent have no sessions and are not assigned to a team.",
            ["Reference", "Participant", "Locality", "Language", "Programme", "Referred by", "Received", "Consent", "Sessions", "Case state", "Team", "Next step", "Contact", "Support plan"], rows,
            $"Referrals: {WideCount(rows.Count, culture)}; consent recorded: {WideCount(consented, culture)}; open cases: {WideCount(open, culture)}; sessions: {WideCount(sessionsTotal, culture)}.", 1210, 3, [1], [6], 8);
    }
}


