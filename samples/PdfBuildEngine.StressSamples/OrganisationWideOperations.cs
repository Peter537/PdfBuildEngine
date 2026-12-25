using System.Collections.Immutable;
using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static readonly string[] WideOperationNames =
    [
        "Zoë Martín", "Anaïs Müller", "Søren Álvarez", "Émile Sørensen", "Léa García",
        "Marta Núñez", "Jonas Møller", "Chloë Vázquez", "Renée Duarte", "Inés Åkerman",
        "Verein für Küstenlogistik", "Cooperativa Río Claro", "Atelier du Port SARL", "Montaña Técnica SL"
    ];

    private static readonly string[] WideOperationNameLanguages =
        ["es-ES", "fr-FR", "da-DK", "fr-FR", "fr-FR", "es-ES", "da-DK", "fr-FR", "fr-FR", "es-ES",
            "de-DE", "es-ES", "fr-FR", "es-ES"];

    private static readonly string[] WideOperationPeople =
        ["Zoë Martín", "Anaïs Müller", "Søren Álvarez", "Émile Sørensen", "Léa García", "Marta Núñez",
            "Jonas Møller", "Chloë Vázquez", "Renée Duarte", "Inés Åkerman"];

    private static readonly string[] WideOperationPeopleLanguages =
        ["es-ES", "fr-FR", "da-DK", "fr-FR", "fr-FR", "es-ES", "da-DK", "fr-FR", "fr-FR", "es-ES"];

    private static readonly string[] WideOperationLocales =
        ["da-DK", "fr-FR", "es-ES", "de-DE", "sv-SE", "pt-PT", "fr-CA", "en-GB"];

    private static readonly string[] WideOperationReportLanguages = ["es-ES", "fr-FR", "de-DE", "de-DE", "es-ES", "fr-FR"];
    private static readonly string[] WideOperationDeliveryLanguages = ["da-DK", "fr-FR", "es-ES", "de-DE", "sv-SE", "pt-PT", "en-GB"];

    private static readonly string[] WideOperationPorts =
        ["Aarhus", "Bordeaux", "Cádiz", "Köln", "Ålesund", "Montréal", "Málaga", "Zürich"];

    private static readonly string[] WideOperationPortLanguages =
        ["da-DK", "fr-FR", "es-ES", "de-DE", "nb-NO", "fr-CA", "es-ES", "de-CH"];

    private static readonly PdfPageSize WideOperationsPage = Size(1120, 760);
    private const int WideOperationsRowsPerPage = 18;

    private static IEnumerable<StressCase> CreateWideOperationsCases(OrganisationEdition e)
    {
        yield return OrganisationCase("wide-freight-manifest",
            "Folio-by-folio ocean freight manifest with multilingual consignees, customs status and mass reconciliation.",
            e, WideFreightManifest(e), 50);
        yield return OrganisationCase("wide-warranty-repair",
            "Warranty repair authorization register with synthetic multilingual customers, diagnostics, coverage and disposition.",
            e, WideWarrantyRepair(e), 50);
        yield return OrganisationCase("wide-stock-transfer",
            "Warehouse transfer reconciliation with received quantities, damaged stock, unit cost and accountable local contacts.",
            e, WideStockTransfer(e), 50);
        yield return OrganisationCase("wide-training-completion",
            "Training completion register with multilingual fictional participants, assessment thresholds and certificate renewals.",
            e, WideTrainingCompletion(e), 50);
    }

    private static PdfDocument WideFreightManifest(OrganisationEdition e)
    {
        var pageCount = WideOperationsPageCount(e);
        var recordCount = pageCount * WideOperationsRowsPerPage;
        var headers = new[]
        {
            "Load ref", "Booked local", "Origin terminal", "Depart UTC", "Destination terminal", "ETA local",
            "Carrier / voyage", "Container", "Seal received", "Consignee", "Locale", "Packages", "Gross kg", "Border status"
        };
        var columns = new[]
        {
            PdfColumn.Weight(1.05), PdfColumn.Weight(1.25), PdfColumn.Weight(1.4), PdfColumn.Weight(1.25),
            PdfColumn.Weight(1.45), PdfColumn.Weight(1.25), PdfColumn.Weight(1.35), PdfColumn.Weight(1.2),
            PdfColumn.Weight(1.05), PdfColumn.Weight(2.05), PdfColumn.Weight(.85), PdfColumn.Weight(.9),
            PdfColumn.Weight(.95), PdfColumn.Weight(1.2)
        };
        var ports = WideOperationPorts;
        var rows = Enumerable.Range(1, recordCount).Select(i =>
        {
            var booked = new DateOnly(2030 + e.Profile, 1 + (i / 23) % 12, 1 + (i * 5) % 26);
            var originIndex = (i + e.Region) % ports.Length;
            var destinationIndex = (i * 3 + e.Profile + 1) % ports.Length;
            if (destinationIndex == originIndex)
                destinationIndex = (destinationIndex + 1) % ports.Length;
            var packages = 16 + (i * 17 + e.Number) % 245;
            var mass = 740 + (i * 193 + e.Number * 71) % 18_400;
            var status = i % 17 == 0 ? "Inspection hold" : i % 9 == 0 ? "Docs review" : "Cleared";
            return new[]
            {
                $"FM-{e.Key}-{Label(i, "0000")}", booked.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ports[originIndex], $"{booked:yyyy-MM-dd} {Label(5 + i % 17)}:{Label(i * 7 % 60)}Z",
                ports[destinationIndex], booked.AddDays(4 + i % 12).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                $"MV {new[] { "Fjord", "Étoile", "North", "Río" }[(i + e.Region) % 4]}\nV{Label(1 + i % 28)}",
                $"NBRU {Label(100_000 + i * 37, "000000")} {i % 10}", $"SE-{e.Key}-{Label(1 + i % 999, "000")}",
                WideOperationNames[(i + e.Profile) % WideOperationNames.Length],
                WideOperationLocales[(i + e.Region) % WideOperationLocales.Length], Label(packages, "0"), Label(mass, "0"), status
            };
        }).ToArray();

        return WideOperationDocument("Ocean freight manifest", e, "FREIGHT", headers, columns, rows, pageCount,
            i =>
            {
                var originIndex = (i + e.Region) % ports.Length;
                var destinationIndex = (i * 3 + e.Profile + 1) % ports.Length;
                if (destinationIndex == originIndex)
                    destinationIndex = (destinationIndex + 1) % ports.Length;
                return
                [
                    new(i, 2, WideOperationPortLanguages[originIndex]),
                    new(i, 4, WideOperationPortLanguages[destinationIndex]),
                    new(i, 9, WideOperationNameLanguages[(i + e.Profile) % WideOperationNameLanguages.Length])
                ];
            },
            page =>
            {
                var folio = rows.Skip(page * WideOperationsRowsPerPage).Take(WideOperationsRowsPerPage).ToArray();
                var held = folio.Count(row => row[13] != "Cleared");
                var mass = folio.Sum(row => int.Parse(row[12], CultureInfo.InvariantCulture));
                return $"Loads {Label(page * WideOperationsRowsPerPage + 1, "0000")}–{Label(page * WideOperationsRowsPerPage + folio.Length, "0000")} / {folio.Length} containers / {held} customs reviews / gross mass {Label(mass, "N0")} kg.";
            });
    }

    private static PdfDocument WideWarrantyRepair(OrganisationEdition e)
    {
        var pageCount = WideOperationsPageCount(e);
        var recordCount = pageCount * WideOperationsRowsPerPage;
        var headers = new[]
        {
            "Claim ref", "Received", "Customer / contact", "Locale", "Equipment", "Serial no.", "Customer report",
            "Bench finding", "Part EUR", "Labour h", "Coverage %", "Return auth", "Resolution", "Service note"
        };
        var columns = new[]
        {
            PdfColumn.Weight(1.0), PdfColumn.Weight(1.15), PdfColumn.Weight(1.9), PdfColumn.Weight(.78),
            PdfColumn.Weight(1.35), PdfColumn.Weight(1.05), PdfColumn.Weight(1.55), PdfColumn.Weight(1.55),
            PdfColumn.Weight(.9), PdfColumn.Weight(.8), PdfColumn.Weight(.9), PdfColumn.Weight(1.0),
            PdfColumn.Weight(1.2), PdfColumn.Weight(1.75)
        };
        string[] equipment = ["Harbour radio\nXR-4", "Cold-room probe\nT8", "Label printer\nM22", "Pump controller\nP6", "Survey tablet\nS3", "Dock scanner\nD11"];
        string[] reports = ["No enciende\ntras la carga", "Ne s'allume plus\naprès la charge", "Lädt nur bis\n40 Prozent", "Display flackert\nbeim Start", "El conector pierde\ncontacto", "Le boîtier chauffe\nen veille"];
        string[] findings = ["Battery cell\nbelow limit", "Moisture trace;\nclean and retest", "Connector fractured\nat pin 4", "Firmware reset;\nno part fault", "Seal worn after\nnormal use", "Customer damage;\nphoto logged"];
        string[] actions = ["Repair and return", "Replace under\ncoverage", "Warranty repair", "No fault found", "Return unrepaired", "Send exchange\nunit"];
        var rows = Enumerable.Range(1, recordCount).Select(i =>
        {
            var date = new DateOnly(2031, 1 + (i / 21) % 12, 1 + (i * 3) % 26);
            var coverage = i % 13 == 0 ? 0 : i % 4 == 0 ? 50 : 100;
            var decision = coverage == 0 ? "Quote required" : actions[(i + e.Number) % actions.Length];
            var parts = coverage == 100 ? 0m : decimal.Round(11.75m + (i * 7 % 47) * 2.45m, 2);
            var labour = decimal.Round(.4m + (i * 3 % 19) * .15m, 1);
            return new[]
            {
                $"WR-{e.Key}-{Label(i, "0000")}", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                WideOperationNames[(i * 3 + e.Region) % WideOperationNames.Length],
                WideOperationLocales[(i + e.Profile + 2) % WideOperationLocales.Length], equipment[(i + e.Region) % equipment.Length],
                $"SN-{2030 + e.Profile}-{Label((i * 7919 + e.Number) % 100_000, "00000")}", reports[(i + e.Number) % reports.Length],
                findings[(i * 5 + e.Profile) % findings.Length], Money(parts), labour.ToString("F1", CultureInfo.InvariantCulture),
                Label(coverage, "0"), coverage > 0 ? $"RA-{e.Key}-{Label(i, "0000")}" : "Not issued", decision,
                i % 6 == 0 ? "Cliente avisado por correo" : i % 5 == 0 ? "Données contrôlées\navec le client" : "Synthetic service record"
            };
        }).ToArray();

        return WideOperationDocument("Warranty repair authorization register", e, "REPAIR", headers, columns, rows, pageCount,
            i =>
            {
                var noteLanguages = new List<PdfTableCellLanguage>
                {
                    new(i, 2, WideOperationNameLanguages[(i * 3 + e.Region) % WideOperationNameLanguages.Length]),
                    new(i, 6, WideOperationReportLanguages[(i + e.Number) % WideOperationReportLanguages.Length])
                };
                if (i % 6 == 0)
                    noteLanguages.Add(new(i, 13, "es-ES"));
                else if (i % 5 == 0)
                    noteLanguages.Add(new(i, 13, "fr-FR"));
                return noteLanguages;
            },
            page =>
            {
                var folio = rows.Skip(page * WideOperationsRowsPerPage).Take(WideOperationsRowsPerPage).ToArray();
                var covered = folio.Count(row => row[10] != "0");
                var parts = folio.Sum(row => decimal.Parse(row[8], CultureInfo.InvariantCulture));
                return $"Claims {Label(page * WideOperationsRowsPerPage + 1, "0000")}–{Label(page * WideOperationsRowsPerPage + folio.Length, "0000")} / {covered} within coverage / listed parts EUR {Money(parts)}.";
            });
    }

    private static PdfDocument WideStockTransfer(OrganisationEdition e)
    {
        var pageCount = WideOperationsPageCount(e);
        var recordCount = pageCount * WideOperationsRowsPerPage;
        var headers = new[]
        {
            "Transfer", "Ship date", "Source site", "Receiving site", "SKU", "Catalog description",
            "Lot", "Qty sent", "Qty received", "Short", "Damaged", "Unit EUR", "Received by", "Locale", "Disposition"
        };
        var columns = new[]
        {
            PdfColumn.Weight(1.0), PdfColumn.Weight(1.1), PdfColumn.Weight(1.2), PdfColumn.Weight(1.25),
            PdfColumn.Weight(.9), PdfColumn.Weight(2.0), PdfColumn.Weight(1.0), PdfColumn.Weight(.78),
            PdfColumn.Weight(.9), PdfColumn.Weight(.75), PdfColumn.Weight(.82), PdfColumn.Weight(.9),
            PdfColumn.Weight(1.35), PdfColumn.Weight(.78), PdfColumn.Weight(1.35)
        };
        string[] sites = ["Aarhus West", "Bordeaux Quai 2", "Cádiz Norte", "Köln Süd", "Ålesund Depot", "Montréal Est", "Zürich Nord"];
        string[] siteLanguages = ["da-DK", "fr-FR", "es-ES", "de-DE", "nb-NO", "fr-CA", "de-CH"];
        string[] items = ["Valve seal /\njoint de vanne", "Cable loom /\nfaisceau", "Filtro de\nentrada", "Kühlmittel\npumpe", "Sensor kit /\nkit capteur", "Bomba de\nretorno", "Cartucho de\ntinta"];
        string[] itemLanguages = ["fr-FR", "fr-FR", "es-ES", "de-DE", "fr-FR", "es-ES", "es-ES"];
        string[] dispositions = ["Accepted", "Count again", "Put away", "Location checked", "Intake logged", "Ready to shelve"];
        var rows = Enumerable.Range(1, recordCount).Select(i =>
        {
            var sent = 4 + (i * 11 + e.Number) % 93;
            var damaged = i % 19 == 0 ? 1 + i % 3 : 0;
            var shortage = i % 17 == 0 ? 1 + i % 2 : 0;
            var received = sent - damaged - shortage;
            var price = decimal.Round(2.35m + (i * 13 % 207) * .82m, 2);
            var shipped = new DateOnly(2030 + e.Profile, 1 + (i / 25) % 12, 1 + (i * 7) % 26);
            var sourceIndex = (i + e.Region) % sites.Length;
            var receivingIndex = (i * 3 + e.Profile + 2) % sites.Length;
            if (receivingIndex == sourceIndex)
                receivingIndex = (receivingIndex + 1) % sites.Length;
            return new[]
            {
                $"ST-{e.Key}-{Label(i, "0000")}", shipped.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                sites[sourceIndex], sites[receivingIndex],
                $"SKU-{Label(1000 + (i * 29 + e.Number) % 8999, "0000")}", items[(i + e.Number) % items.Length],
                $"L{2030 + e.Profile}-{Label((i * 19) % 366, "000")}", Label(sent, "0"), Label(received, "0"),
                Label(shortage, "0"), Label(damaged, "0"), Money(price), WideOperationPeople[(i * 7 + e.Region) % WideOperationPeople.Length],
                WideOperationLocales[(i + e.Region + 4) % WideOperationLocales.Length],
                shortage > 0 ? "Supplier review" : damaged > 0 ? "Damage claim" : dispositions[(i + e.Profile) % dispositions.Length]
            };
        }).ToArray();

        return WideOperationDocument("Inter-site stock transfer reconciliation", e, "STOCK", headers, columns, rows, pageCount,
            i =>
            {
                var sourceIndex = (i + e.Region) % sites.Length;
                var receivingIndex = (i * 3 + e.Profile + 2) % sites.Length;
                if (receivingIndex == sourceIndex)
                    receivingIndex = (receivingIndex + 1) % sites.Length;
                var itemIndex = (i + e.Number) % items.Length;
                var tags = new List<PdfTableCellLanguage>
                {
                    new(i, 2, siteLanguages[sourceIndex]),
                    new(i, 3, siteLanguages[receivingIndex]),
                    new(i, 12, WideOperationPeopleLanguages[(i * 7 + e.Region) % WideOperationPeopleLanguages.Length])
                };
                if (itemIndex >= 2)
                    tags.Add(new(i, 5, itemLanguages[itemIndex]));
                return tags;
            },
            page =>
            {
                var folio = rows.Skip(page * WideOperationsRowsPerPage).Take(WideOperationsRowsPerPage).ToArray();
                var sent = folio.Sum(row => int.Parse(row[7], CultureInfo.InvariantCulture));
                var received = folio.Sum(row => int.Parse(row[8], CultureInfo.InvariantCulture));
                var exceptions = folio.Count(row => row[14] is "Supplier review" or "Damage claim");
                return $"Transfers {Label(page * WideOperationsRowsPerPage + 1, "0000")}–{Label(page * WideOperationsRowsPerPage + folio.Length, "0000")} / dispatched {sent} units / accepted {received} units / exception lines {exceptions}.";
            });
    }

    private static PdfDocument WideTrainingCompletion(OrganisationEdition e)
    {
        var pageCount = WideOperationsPageCount(e);
        var recordCount = pageCount * WideOperationsRowsPerPage;
        var headers = new[]
        {
            "Record", "Course", "Session date", "Participant", "Employer / team", "Locale", "Delivery language",
            "Mode", "Hours", "Score %", "Pass mark %", "Attempt", "Outcome", "Certificate", "Renew by"
        };
        var columns = new[]
        {
            PdfColumn.Weight(.9), PdfColumn.Weight(1.25), PdfColumn.Weight(1.1), PdfColumn.Weight(1.5),
            PdfColumn.Weight(1.75), PdfColumn.Weight(.75), PdfColumn.Weight(1.15), PdfColumn.Weight(1.05),
            PdfColumn.Weight(.72), PdfColumn.Weight(.75), PdfColumn.Weight(.85), PdfColumn.Weight(.72),
            PdfColumn.Weight(1.0), PdfColumn.Weight(1.1), PdfColumn.Weight(1.1)
        };
        string[] courses = ["Cold-room access", "Safe lifting", "Incident reporting", "First response", "Hazardous goods", "Customer privacy", "Forklift renewal"];
        string[] employers = ["Atelier du Port SARL", "Cooperativa Río Claro", "Verein für Küstenlogistik", "Montaña Técnica SL", "Nordhavn Reservedele ApS", "Étoile Marine SAS"];
        string[] employerLanguages = ["fr-FR", "es-ES", "de-DE", "es-ES", "da-DK", "fr-FR"];
        string[] mode = ["Classroom", "Workshop", "Remote", "Field check", "Blended"];
        var rows = Enumerable.Range(1, recordCount).Select(i =>
        {
            var day = new DateOnly(2031, 1 + (i / 24) % 12, 1 + (i * 9) % 26);
            var pass = 68 + (e.Region % 3) * 2;
            var score = (i * 17 + e.Number * 11) % 51 + 50;
            var complete = score >= pass && i % 23 != 0;
            var course = courses[(i + e.Profile) % courses.Length];
            return new[]
            {
                $"TR-{e.Key}-{Label(i, "0000")}", $"CR-{Label(210 + (i * 7 + e.Number) % 690, "000")}\n{course}",
                day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), WideOperationPeople[(i * 11 + e.Profile) % WideOperationPeople.Length],
                employers[(i + e.Region) % employers.Length], WideOperationLocales[(i * 3 + e.Region) % WideOperationLocales.Length],
                new[] { "Dansk", "Français", "Español", "Deutsch", "Svenska", "Português", "English" }[(i + e.Profile) % 7],
                mode[(i + e.Number) % mode.Length], (2.5m + (i * 3 % 21) * .5m).ToString("F1", CultureInfo.InvariantCulture),
                Label(score, "0"), Label(pass, "0"), Label(1 + i % 3, "0"), complete ? "Complete" : score < pass ? "Resit due" : "Evidence due",
                complete ? $"CERT-{e.Key}-{Label(i, "0000")}" : "Pending",
                complete ? day.AddMonths(12).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : ""
            };
        }).ToArray();

        return WideOperationDocument("Multilingual training completion register", e, "TRAINING", headers, columns, rows, pageCount,
            i =>
            [
                new(i, 3, WideOperationPeopleLanguages[(i * 11 + e.Profile) % WideOperationPeopleLanguages.Length]),
                new(i, 4, employerLanguages[(i + e.Region) % employers.Length]),
                new(i, 6, WideOperationDeliveryLanguages[(i + e.Profile) % WideOperationDeliveryLanguages.Length])
            ],
            page =>
            {
                var folio = rows.Skip(page * WideOperationsRowsPerPage).Take(WideOperationsRowsPerPage).ToArray();
                var certified = folio.Count(row => row[12] == "Complete");
                var average = folio.Average(row => int.Parse(row[9], CultureInfo.InvariantCulture));
                return $"Records {Label(page * WideOperationsRowsPerPage + 1, "0000")}–{Label(page * WideOperationsRowsPerPage + folio.Length, "0000")} / certificates issued {certified} of {folio.Length} / mean assessment {average.ToString("F1", CultureInfo.InvariantCulture)}%.";
            });
    }

    private static PdfDocument WideOperationDocument(string title, OrganisationEdition e, string family,
        string[] headers, PdfColumn[] columns, string[][] rows, int pageCount,
        Func<int, IEnumerable<PdfTableCellLanguage>> cellLanguages, Func<int, string> summary)
    {
        var pages = Enumerable.Range(0, pageCount).Select(page =>
        {
            var id = $"{family.ToLowerInvariant()}-{e.Key}-{Label(page + 1, "000")}";
            var startRow = page * WideOperationsRowsPerPage;
            var pageRows = rows.Skip(startRow).Take(WideOperationsRowsPerPage).ToArray();
            var tableLanguages = pageRows.SelectMany((_, index) => cellLanguages(startRow + index + 1))
                .Select(cell => cell with { Row = cell.Row - startRow }).ToImmutableArray();
            var records = Rows(id + "-records", headers, pageRows, columns) with { CellLanguages = tableLanguages };
            var placements = new List<PdfPlacement>
            {
                Band(id + "-top-band", 0, 0, 1120, 8, Teal),
                TicketTitle(id + "-title", $"{title} / {e.Firm("Operations")} / Folio {Label(page + 1, "000")} of {Label(pageCount, "000")}",
                    32, 22, 1056, 17),
                At(new PdfParagraph(id + "-languages", [
                    new("Synthetic customer and staff records. ", "en-GB"),
                    new("Données fictives; aucune vraie personne.", "fr-FR"),
                    new(" Datos ficticios; sin datos personales.", "es-ES"),
                    new(" Fiktive Angaben; keine echten Personen.", "de-DE"),
                    new(" Fiktive data; ingen rigtige personer.", "da-DK")
                ]) with { Style = new PdfStyle { Font = "body", FontSize = 8.5, LineSpacing = 1.15 } },
                    32, 53, 1056, 34),
                At(Text(id + "-summary", summary(page)) with
                {
                    Style = new PdfStyle { Font = "body", FontSize = 9, TextColor = Blue }
                }, 32, 95, 1056, 25),
                At(records with
                {
                    Style = TableInk with
                    {
                        Font = "body", FontSize = 8, LineSpacing = 1.1,
                        Padding = new PdfInsets(2.5, 3, 2.5, 3)
                    }
                }, 32, 133, 1056, 545),
                At(Text(id + "-control", "Control note: compare each disposition with its source record; labels retain the language and units supplied at intake."),
                    32, 578, 1056, 26),
                At(Text(id + "-folio-note", $"{family} operations / Edition {e.Key} / Records are fictional and generated deterministically for document stress review."),
                    32, 698, 1056, 22)
            };
            if (page == 0)
            {
                placements.Add(At(new PdfLink(id + "-open-last", "Open the final folio",
                    $"{family.ToLowerInvariant()}-{e.Key}-{Label(pageCount, "000")}-title"), 32, 618, 250, 24));
            }
            else
            {
                placements.Add(At(new PdfLink(id + "-previous", $"Previous folio {Label(page, "000")}",
                    $"{family.ToLowerInvariant()}-{e.Key}-{Label(page, "000")}-title"), 32, 618, 250, 24));
                if (page > 1)
                    placements.Add(At(new PdfLink(id + "-first", "Return to opening folio",
                        $"{family.ToLowerInvariant()}-{e.Key}-001-title"), 302, 618, 250, 24));
            }
            if (page < pageCount - 1)
                placements.Add(At(new PdfLink(id + "-next", $"Next folio {Label(page + 2, "000")}",
                    $"{family.ToLowerInvariant()}-{e.Key}-{Label(page + 2, "000")}-title"), 722, 618, 270, 24));
            return Sheet(WideOperationsPage, [.. placements]) with { Label = $"{family} folio {Label(page + 1, "000")}" };
        });
        return Document(title, [.. pages]);
    }

    private static int WideOperationsPageCount(OrganisationEdition e) => 50 + e.Profile * 2;
}
