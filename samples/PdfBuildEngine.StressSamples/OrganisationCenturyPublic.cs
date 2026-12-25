using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static StressCase CreateCenturyPublicCase(OrganisationEdition e)
    {
        const int recordCount = 3200;
        string[] services = ["Access", "Travel", "Energy", "Housing", "Meals", "Digital"];
        string[] requests = [
            "Ramp at\nnorth bus\nstop needs\nreview",
            "Travel aid\nfor weekly\nclinic\nvisits",
            "Home heat\nmeter check\nand advice\nrequested",
            "Door access\nfor shared\nhousing\nentrance",
            "Meal pickup\npoint near\nlocal\nlibrary",
            "Device help\nfor online\nservice\nforms"
        ];
        var counts = new int[5];
        decimal feeTotal = 0;
        var rows = new List<string[]>(recordCount);
        for (var i = 1; i <= recordCount; i++)
        {
            var person = WidePublicPerson(i, e.Number, 8);
            var culture = CultureInfo.GetCultureInfo(person.Language);
            string Date(DateOnly date) => date.ToString("d", culture);
            var filed = new DateOnly(2026, 1, 2).AddDays((i * 7) % 200);
            var state = (i - 1) % counts.Length;
            var decision = filed.AddDays(14);
            var appealDeadline = decision.AddDays(30);
            var appealFiled = decision.AddDays(10);
            var reviewDue = appealFiled.AddDays(60);
            var fee = i % 7 == 0 ? 0m : 12.50m + (i % 4) * 2.50m;
            counts[state]++;
            feeTotal += fee;
            rows.Add([
                $"PS-{e.Key}\n{i:00000}", person.Name, person.Place, person.Language,
                services[i % services.Length], requests[i % requests.Length],
                i % 2 == 0 ? "Online" : "Desk", Date(filed), $"Ward {1 + i % 8}",
                i % 3 == 0 ? "Letter" : "Form", state == 0 ? "In review" : "Complete",
                state == 0 ? "Pending" : state == 1 ? "Granted" : "Denied",
                state == 0 ? "-" : Date(decision), state < 2 ? "-" : Date(appealDeadline),
                state < 3 ? "None" : Date(appealFiled),
                state < 3 ? "-" : state == 3 ? "Pending" : "Complete",
                state == 4 ? "Denial\nupheld" : "-", state == 0 ? Date(filed.AddDays(45)) : state == 3 ? Date(reviewDue) : "-",
                $"Team {1 + i % 5}", fee.ToString("N2", culture)
            ]);
        }

        var columns = Enumerable.Range(0, 20).Select(_ => PdfColumn.Weight()).ToArray();
        columns[1] = PdfColumn.Weight(1.3);
        columns[2] = PdfColumn.Weight(1.15);
        columns[5] = PdfColumn.Weight(1.15);
        columns[19] = columns[19] with { Alignment = PdfTextAlignment.Right };
        string[] headers = ["Case ref", "Applicant", "Locality", "Language", "Service", "Request", "Channel", "Filed", "Ward", "Evidence",
            "Triage", "Decision", "Notified", "Appeal due", "Appeal filed", "Review", "Result", "Next due", "Owner", "Fee EUR"];
        var table = WithRowLanguages(Rows("century-public-register", headers.Select(CenturyPublicCell).ToArray(),
            rows.Select(row => row.Select(CenturyPublicCell).ToArray()), columns),
            rows.Select(row => row[3]), 1, 2, 7, 19) with
        {
            Style = new PdfStyle { FontSize = 8, LineSpacing = 1.2, Padding = new PdfInsets(2),
                TableHeaderFill = Pale, BorderColor = new PdfColor(170, 188, 194), BorderWidth = 0.35 }
        };
        table = table with
        {
            CellLanguages = [.. table.CellLanguages, .. rows.SelectMany((row, index) =>
                new[] { 12, 13, 14, 17 }.Where(column => row[column] is not ("-" or "None"))
                    .Select(column => new PdfTableCellLanguage(index + 1, column, row[3])))]
        };
        const string title = "Public service request and appeal docket";
        var document = Document(title, BookFlow(Size(1050, 500), title, [
            Heading("century-public-title", title),
            Text("century-public-scope", $"{e.RegionName} / Edition {e.Key} / {recordCount:N0} fictional requests / Snapshot 31 January 2027."),
            Text("century-public-policy", "Fees are assessed at intake; every seventh request is waived. Pending decisions have no notification or appeal deadline and are due for follow-up 45 days after filing. Denied decisions may be appealed within 30 days. Pending reviews are due 60 days after an appeal is filed; past due dates remain visible at the snapshot."),
            new PdfParagraph("century-public-languages", [new("Service notes: "), new("Sagen er under behandling.", "da-DK"),
                new(" / "), new("Dossier en cours.", "fr-FR"), new(" / "), new("Solicitud en revisión.", "es-ES"),
                new(" / "), new("Antrag wird geprüft.", "de-DE")]),
            new PdfLink("century-public-jump", "Open the closing reconciliation", "century-public-closing"),
            table,
            new PdfPageBreak("century-public-close-break"),
            Heading("century-public-closing", "Closing reconciliation", 2),
            Text("century-public-totals", $"Requests: {recordCount:N0}. Pending decisions: {counts[0]:N0}; granted: {counts[1]:N0}; denied without appeal: {counts[2]:N0}; appeals pending: {counts[3]:N0}; denials upheld on appeal: {counts[4]:N0}. Assessed fees: EUR {feeTotal.ToString("N2", CultureInfo.InvariantCulture)}."),
            Text("century-public-proof", $"Decision total: {counts[0] + counts[1] + counts[2] + counts[3] + counts[4]:N0}; denied decisions: {counts[2] + counts[3] + counts[4]:N0}; appeals filed: {counts[3] + counts[4]:N0}. In completed reviews, the original denial was affirmed."),
            new PdfLink("century-public-return", "Return to the docket opening", "century-public-title")
        ], margin: 22));
        return OrganisationCase("century-public", "A twenty-column multilingual service-request docket with linked appeal states and reconciled fees.", e, document, minimumPages: 250);
    }

    // Cells are not wrapped by the engine; explicit lines keep values within the narrow columns.
    private static string CenturyPublicCell(string value)
    {
        const int limit = 9;
        var result = new List<string>();
        foreach (var original in value.Split('\n'))
        {
            var line = "";
            foreach (var word in original.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > 0 && line.Length + 1 + word.Length > limit)
                {
                    result.Add(line);
                    line = "";
                }
                line = line.Length == 0 ? word : $"{line} {word}";
            }
            result.Add(line);
        }
        return string.Join("\n", result);
    }
}
