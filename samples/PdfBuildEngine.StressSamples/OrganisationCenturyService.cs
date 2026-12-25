using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private sealed record ChangeoverContact(string Locale, string Customer, string Entrance,
        string LiveReply, string AccessReply, string TestReply);

    private static readonly ChangeoverContact[] ChangeoverContacts =
    [
        new("fr-FR", "Atelier du Radoub\nde l’Étang", "Porte de l’Écluse",
            "«Dépose validée»", "Local fermé", "Essai refusé"),
        new("fr-CH", "Dépôt de l’Ardoise\nà Côte-Rousse", "Accès à la cour",
            "Relevé accepté", "Clé indisponible", "Essai en échec"),
        new("de-CH", "Werkhof Bärensteg\nund Mühle", "Tor am Mühlbach",
            "Zähler plombiert", "Tor verschlossen", "Prüfung gescheitert"),
        new("da-DK", "Åløbets Værksted\nog Lager", "Søndre Læsserampe",
            "Måler godkendt", "Porten var låst", "Prøven mislykkedes"),
        new("sv-SE", "Sjöbodens Depå\noch Återbruk", "Östra lastintaget",
            "Mätaren godkänd", "Grinden var låst", "Provet underkänt"),
        new("nb-NO", "Fjordløkkas Verksted\nog Sjølager", "Adkomst fra øst",
            "Måleren godkjent", "Porten var låst", "Prøven mislyktes"),
        new("is-IS", "Þjónusta við Álvík\nog Norðurhöfn", "Austurhlið geymslu",
            "Mælir samþykktur", "Hliðið var læst", "Prófun mistókst"),
        new("pt-PT", "Oficina do Estuário\nda Maré Serena", "Portão do armazém",
            "Contador aceite", "Portão trancado", "Ensaio reprovado"),
        new("es-ES", "Taller del Estero\ny del Río Ámbar", "Acceso al almacén",
            "Contador aceptado", "Acceso cerrado", "Ensayo fallido"),
        new("ca-ES", "Dipòsit de Mollfosc\ni de la Drassana", "Porta de càrrega",
            "Comptador aprovat", "Accés tancat", "Prova fallida"),
        new("it-CH", "Officina del Molo\ne della Riva", "Ingresso del cortile",
            "Contatore approvato", "Cancello chiuso", "Prova fallita"),
        new("nl-BE", "Coöperatie Kadeveld\nen Werfhuis", "Poort aan de kade",
            "Meter goedgekeurd", "Poort op slot", "Proef mislukt")
    ];

    private static StressCase CreateCenturyServiceCase(OrganisationEdition e)
    {
        const string title = "District meter changeover ledger";
        const int branchesPerContact = 23;
        const int pointsPerBranch = 12;
        const int appointmentsPerDay = 6;
        const int live = 0;
        const int inaccessible = 1;
        const int testHold = 2;
        var branchCount = branchesPerContact * ChangeoverContacts.Length;
        var recordCount = branchCount * pointsPerBranch;
        var firstDay = new DateOnly(2029, 2, 5);
        var lastDay = VisitDay(recordCount - 1);
        string[] outcomes = ["Live", "No access", "Test hold"];
        (string Name, string Unit, decimal BaseRate, decimal FlexRate)[] circuits =
        [
            ("Heat", "MWh", 78.4200m, 72.1800m),
            ("Water", "m³", 2.4150m, 2.1625m),
            ("Power", "kWh", 0.1729m, 0.1546m)
        ];
        var counts = new int[circuits.Length, outcomes.Length];
        var rows = new List<string[]>(recordCount);
        for (var ordinal = 0; ordinal < recordCount; ordinal++)
        {
            var sequence = ordinal + 1;
            var branch = ordinal % branchCount;
            var contact = ChangeoverContacts[branch % ChangeoverContacts.Length];
            var branchNumber = branch / ChangeoverContacts.Length + 1;
            var point = ordinal / branchCount + 1;
            var circuitIndex = (branch + branch / ChangeoverContacts.Length + point) % circuits.Length;
            var circuit = circuits[circuitIndex];
            var flexTariff = (branch + point / circuits.Length) % 4 == 0;
            var slot = new TimeOnly(7, 15).AddMinutes(ordinal % appointmentsPerDay * 90);
            var outcome = ((sequence * 17 + sequence / 11 + e.Number) % 20) switch
            {
                < 15 => live,
                < 18 => inaccessible,
                _ => testHold
            };
            counts[circuitIndex, outcome]++;
            var (instruction, reply) = outcome switch
            {
                live => ("Exchange signed off", contact.LiveReply),
                inaccessible => ("Return with site key", contact.AccessReply),
                _ => ("Retain old meter", contact.TestReply)
            };
            var commissioned = outcome == live;
            var oldFinal = (80_000 + sequence * 79_193 % 7_500_000) / 1000m;
            var newStart = sequence % 9 == 0 ? (sequence % 31 + 1) / 1000m : 0m;
            var lineBreak = sequence % 11 == 0 ? "\r\n" : "\n";

            rows.Add([
                ServiceReference("MX", e, sequence), $"AC-{e.Key}-{Label(branch + 1, "000")}", contact.Customer,
                $"{contact.Entrance}\nSite {Label(branchNumber)} / P{Label(point)}", contact.Locale,
                circuit.Name, flexTariff ? "Flex" : "Base", ServiceDate(VisitDay(ordinal)), ServiceTime(slot),
                commissioned ? ServiceTime(slot.AddMinutes(25 + sequence * 11 % 27)) : "",
                $"O-{Label(sequence, "0000")}", commissioned ? ServiceNumber(oldFinal, contact.Locale, "N3") : "",
                outcome == inaccessible ? "" : $"N-{Label(sequence, "0000")}",
                commissioned ? ServiceNumber(newStart, contact.Locale, "N3") : "", circuit.Unit,
                ServiceNumber(flexTariff ? circuit.FlexRate : circuit.BaseRate, contact.Locale, "N4"),
                commissioned ? $"SL-{Label(sequence, "0000")}" : "", $"T{Label((sequence + e.Region) % 18 + 1)}",
                outcomes[outcome], $"{instruction}{lineBreak}{reply}\nVisit file V-{Label(sequence, "0000")}"
            ]);
        }

        var ledger = WithRowLanguages(Rows("changeover-visits",
            ["Work order", "Account", "Customer", "Access point", "Locale", "Circuit", "Tariff", "Visit day", "Booked",
             "Released", "Old meter", "Old final", "New meter", "New start", "Unit", "Rate EUR", "Seal", "Crew", "Outcome", "Site log"], rows,
            PdfColumn.Fixed(65), PdfColumn.Fixed(60), PdfColumn.Fixed(102), PdfColumn.Fixed(97), PdfColumn.Fixed(41),
            PdfColumn.Fixed(46), PdfColumn.Fixed(42), PdfColumn.Fixed(60), PdfColumn.Fixed(44), PdfColumn.Fixed(46),
            PdfColumn.Fixed(59), ServiceNumericColumn(63), PdfColumn.Fixed(59), ServiceNumericColumn(58), PdfColumn.Fixed(35),
            ServiceNumericColumn(57), PdfColumn.Fixed(53), PdfColumn.Fixed(42), PdfColumn.Fixed(66), PdfColumn.Weight()),
            rows.Select(row => row[4]), 2, 11, 13, 15) with
        {
            Style = TableInk with
            {
                FontSize = 8.5, LineSpacing = 1.22, Padding = new PdfInsets(2, 3, 2, 3),
                TableHeaderFill = new PdfColor(210, 235, 231)
            }
        };
        var totals = Enumerable.Range(0, outcomes.Length)
            .Select(outcome => Enumerable.Range(0, circuits.Length).Sum(circuit => counts[circuit, outcome])).ToArray();
        var summary = Rows("changeover-totals", ["Circuit", "Unit", "Visits", "Live", "No access", "Test hold"],
            circuits.Select((circuit, i) => new[]
            {
                circuit.Name, circuit.Unit, Number(counts[i, live] + counts[i, inaccessible] + counts[i, testHold]),
                Number(counts[i, live]), Number(counts[i, inaccessible]), Number(counts[i, testHold])
            }).Append(["Control total", "", Number(recordCount), Number(totals[live]), Number(totals[inaccessible]), Number(totals[testHold])]),
            PdfColumn.Weight(), PdfColumn.Fixed(80), ServiceNumericColumn(118), ServiceNumericColumn(118),
            ServiceNumericColumn(118), ServiceNumericColumn(118));

        var document = Document(title, BookFlow(Size(1256, 446), e.Firm("Meter Services") + " / " + e.Key, [
            Heading("changeover-opening", title),
            Text("changeover-scope", $"Operations closeout for {Number(recordCount)} fictional visits at {Number(branchCount)} branches, " +
                $"from {ServiceDate(firstDay)} through {ServiceDate(lastDay)}. Each branch has twelve numbered metering points. " +
                "Appointment times use the district clock. Rates are EUR per displayed unit under each metering point’s tariff. " +
                "Readings and rates use the customer contact’s numeric conventions."),
            Text("changeover-status-key", "A live exchange records the old final reading, the new opening reading and the seal at release. " +
                "A small nonzero opening reading reflects a bench test. A test hold names the replacement that failed its bench test. " +
                "The existing meter remains installed on a test hold or when the crew cannot enter."),
            new PdfParagraph("changeover-language-examples", [
                new("Dispatch note examples: "), new("«Confirmé au de\u0301pôt»", "fr-CH"), new(" · "),
                new("“Prøven mislyktes”", "nb-NO"), new(" · "), new("«Aðgangur lokaður»", "is-IS"), new(" · "),
                new("«Accés tancat»", "ca-ES"), new(" · "), new("“Tor verschlossen”", "de-CH"), new(".")
            ]),
            new PdfLink("changeover-summary-link", "Open the closing reconciliation", "changeover-closing"),
            ledger,
            new PdfPageBreak("changeover-close-break"),
            Heading("changeover-closing", "Closing reconciliation by circuit", 2),
            Text("changeover-controls", $"The register begins with {ServiceReference("MX", e, 1)} and ends with " +
                $"{ServiceReference("MX", e, recordCount)}. Each appointment appears in one outcome column. " +
                "Only live visits contribute meter releases. Consumption is measured in the next billing interval."),
            summary,
            new PdfLink("changeover-return-link", "Return to the opening", "changeover-opening")
        ], margin: 24));
        return OrganisationCase("century-service",
            "A 20-column district meter changeover ledger with localized readings, multilingual dispatch notes, and a closing reconciliation.",
            e, document, minimumPages: 250);

        DateOnly VisitDay(int ordinal)
        {
            var workingDay = ordinal / appointmentsPerDay;
            return firstDay.AddDays(workingDay / 5 * 7 + workingDay % 5);
        }
    }
}
