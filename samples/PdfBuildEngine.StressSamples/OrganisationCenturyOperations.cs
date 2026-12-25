using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static StressCase CreateCenturyOperationsCase(OrganisationEdition e)
    {
        const int recordCount = 3_000;
        string[] locales = ["da-DK", "fr-FR", "es-ES", "de-DE", "sv-SE", "pt-PT", "fr-CA", "en-GB"];
        string[] dateFormats = ["dd/MM/yyyy", "dd/MM/yyyy", "dd/MM/yyyy", "dd.MM.yyyy", "yyyy-MM-dd", "dd/MM/yyyy", "yyyy-MM-dd", "dd/MM/yyyy"];
        string[][] customers =
        [
            ["Søren Møller", "Freja Sørensen", "Maja Åkerman", "Lærke Jensen"],
            ["Anaïs Fabre", "Zoë Martin", "Émile Laurent", "Léa Fournier"],
            ["Inés Álvarez", "Marta Núñez", "Luz Vázquez", "Andrés García"],
            ["Jürgen König", "Leonie Weiß", "Émile Müller", "Renée Vogel"],
            ["Alma Sjöberg", "Oskar Møller", "Léa Åkerman", "Maja Lindström"],
            ["João Duarte", "André Faria", "Marta Gouveia", "Inés Ribeiro"],
            ["Renée Tremblay", "Chloë Bernard", "Anaïs Gagné", "Émile Roy"],
            ["Zoë Martin", "Émile Green", "Léa Foster", "Marta Hughes"]
        ];
        string[][] intakeStates =
        [
            ["Modtaget - kø", "Foto mangler", "Bænk klar", "Svar afventer"],
            ["Reçu - contrôle", "Photo requise", "Atelier prêt", "Réponse attendue"],
            ["Recibido - revisión", "Foto pendiente", "Listo para banco", "Espera respuesta"],
            ["Eingang - Prüfung", "Foto fehlt", "Prüfplatz bereit", "Antwort offen"],
            ["Mottaget - kö", "Foto saknas", "Bänken klar", "Svar väntar"],
            ["Recebido - triagem", "Foto pendente", "Bancada pronta", "Aguarda resposta"],
            ["Reçu - contrôle", "Photo requise", "Atelier prêt", "Réponse attendue"],
            ["Received - triage", "Photo required", "Bench ready", "Awaiting reply"]
        ];
        string[][] findings =
        [
            ["Batteri afkoblet\ncelle prøvet", "Pakning slidt\ntør prøve bestået", "Stik løs\ntest gentaget"],
            ["Cellule gonflée\nisoler le lot", "Écran fissuré\nphoto au dossier", "Connecteur usé\nessai en attente"],
            ["Conector flojo\nprueba repetida", "Pantalla rota\nfoto registrada", "Batería caliente\nnueva prueba"],
            ["Dichtung spröde\ntrocken geprüft", "Zelle aufgebläht\nLos gesperrt", "Stecker lose\nTest wiederholt"],
            ["Batteri svagt\nbyt före retur", "Tätning sliten\ntorrt test klart", "Kontakt lös\nprova igen"],
            ["Bateria aquece\nnovo teste", "Ecrã fissurado\nfoto guardada", "Conector solto\nensaio repetido"],
            ["Cellule gonflée\nisoler le lot", "Écran fissuré\nphoto au dossier", "Connecteur usé\nessai en attente"],
            ["Seal intact\nserial verified", "Display cracked\nphoto filed", "Connector loose\nretest passed"]
        ];
        string[] notes =
        [
            "Send venligst den forseglede enhed efter kl. 14.",
            "La batterie fuit; retour par le quai nord, s'il vous plaît.",
            "La pantalla parpadea; recoger después de las 14.",
            "Bitte ohne Akku zurücksenden; Abholung am Nordtor.",
            "Skärmen flimrar; lämna paketet vid västra porten.",
            "A tampa não fecha; aguardar recolha no cais dois.",
            "Le connecteur chauffe; utiliser le quai A, merci.",
            "Please collect the sealed unit after 14:00."
        ];
        string[] origins =
        ["Aarhus C", "Bordeaux Quai 2", "Cádiz Norte", "Köln Süd", "Göteborg Öst", "Lisboa Norte",
         "Montréal Est", "Zürich Nord", "Málaga Centro", "Portsmouth Pier", "Ålesund Depot", "Porto Ribeira"];
        string[] depots =
        ["Aarhus værksted", "Atelier du Port", "Taller Río Claro", "Werkstatt Hafenring", "Service Göteborg",
         "Oficina Lisboa", "Dépôt Montréal", "Zürich Reparatur"];
        string[] products =
        ["Harbour radio XR-4", "Cold-room probe T8", "Étiquette printer M22", "Pompe de cale P6",
         "Survey tablet S3", "Lecteur de quai D11", "Écran de pesée W9", "Sensor de nivel N2"];
        string[] originLanguages = ["da-DK", "fr-FR", "es-ES", "de-DE", "sv-SE", "pt-PT", "fr-CA", "de-CH", "es-ES", "en-GB", "nb-NO", "pt-PT"];
        string[] depotLanguages = ["da-DK", "fr-FR", "es-ES", "de-DE", "sv-SE", "pt-PT", "fr-CA", "de-CH"];
        string?[] productLanguages = [null, null, null, "fr-FR", null, "fr-FR", "fr-FR", "es-ES"];
        string[][] dispositions =
        [
            ["Reparer og returner", "Afventer inspektion", "Genbrug med samtykke", "Kundetilbud", "Bytte godkendt"],
            ["Réparer et retourner", "Inspection en attente", "Recycler avec accord", "Devis client requis", "Échange autorisé"],
            ["Reparar y devolver", "Inspección pendiente", "Reciclar con permiso", "Presupuesto al cliente", "Cambio aprobado"],
            ["Reparatur und Rückgabe", "Prüfung ausstehend", "Mit Zustimmung recyceln", "Kundenangebot nötig", "Austausch genehmigt"],
            ["Reparera och returnera", "Väntar på kontroll", "Återvinn med samtycke", "Kundoffert krävs", "Byte godkänt"],
            ["Reparar e devolver", "Inspeção pendente", "Reciclar com acordo", "Orçamento ao cliente", "Troca aprovada"],
            ["Réparer et retourner", "Inspection en attente", "Recycler avec accord", "Devis client requis", "Échange autorisé"],
            ["Repair and return", "Inspection pending", "Recycle with consent", "Customer quote required", "Exchange approved"]
        ];
        string[] headers =
        [
            "RMA\nreference", "Received date", "Customer account", "Customer name", "Locale", "SKU",
            "Product / model", "Serial no.", "Return-from site", "Repair depot", "Warranty start",
            "Units\nreturned", "Units\ninspected", "Units\nrepairable", "Coverage %", "Unit EUR", "Credit EUR",
            "Intake status", "Bench finding", "Disposition /\ncustomer note"
        ];
        PdfColumn[] columns =
        [
            PdfColumn.Fixed(65), PdfColumn.Fixed(68), PdfColumn.Fixed(68), PdfColumn.Fixed(120), PdfColumn.Fixed(50),
            PdfColumn.Fixed(65), PdfColumn.Fixed(100), PdfColumn.Fixed(72), PdfColumn.Fixed(80), PdfColumn.Fixed(86),
            PdfColumn.Fixed(65), PdfColumn.Fixed(52), PdfColumn.Fixed(52), PdfColumn.Fixed(52), PdfColumn.Fixed(55),
            PdfColumn.Fixed(64), PdfColumn.Fixed(82), PdfColumn.Fixed(92), PdfColumn.Fixed(92), PdfColumn.Fixed(268)
        ];
        var cultures = locales.Select(CultureInfo.GetCultureInfo).ToArray();
        var rows = new List<string[]>(recordCount);
        var locationLanguages = new List<PdfTableCellLanguage>(recordCount * 3);
        var returnedUnits = 0;
        var inspectedUnits = 0;
        var repairableUnits = 0;
        var inspectionPending = 0;
        var coverageReview = 0;
        var creditedCases = 0;
        var authorizedCredit = 0m;
        for (var index = 1; index <= recordCount; index++)
        {
            var language = (index + e.Region + e.Profile) % locales.Length;
            var locale = locales[language];
            var culture = cultures[language];
            var received = new DateOnly(2030 + e.Profile, 1 + (index / 27) % 12, 1 + (index * 7) % 27);
            var coverage = index % 19 == 0 ? 0 : index % 5 == 0 ? 50 : index % 7 == 0 ? 80 : 100;
            var returned = 1 + (index * 7 + e.Number) % 6;
            var inspected = returned - (index % 17 == 0 ? 1 : 0);
            var repairable = Math.Max(0, inspected - (inspected > 0 && index % 7 == 0 ? 1 : 0));
            var unitPrice = decimal.Round(18.25m + (index * 37 + e.Number) % 18_000 / 100m, 2);
            var credit = inspected == returned && coverage > 0
                ? decimal.Round(unitPrice * repairable * coverage / 100m, 2)
                : 0m;
            var state = inspected < returned ? 1 : coverage == 0 ? 3 : index % 4 == 0 ? 2 : 0;
            var disposition = inspected < returned ? dispositions[language][1]
                : repairable == 0 ? dispositions[language][2]
                : coverage == 0 ? dispositions[language][3]
                : index % 13 == 0 ? dispositions[language][4]
                : dispositions[language][0];
            var originIndex = (index * 5 + e.Region) % origins.Length;
            var depotIndex = (index * 3 + e.Profile + 1) % depots.Length;
            var productIndex = (index * 3 + e.Profile) % products.Length;
            var serial = $"SN-{2030 + e.Profile}-{Label((index * 7919 + e.Number) % 1_000_000, "000000")}";
            var customerNote = notes[language];
            var noteBreak = customerNote.IndexOf(' ', customerNote.Length / 2);
            var wrappedNote = $"{customerNote[..noteBreak]}\n{customerNote[(noteBreak + 1)..]}";

            returnedUnits += returned;
            inspectedUnits += inspected;
            repairableUnits += repairable;
            inspectionPending += inspected < returned ? 1 : 0;
            coverageReview += coverage == 0 ? 1 : 0;
            creditedCases += credit > 0 ? 1 : 0;
            authorizedCredit += credit;

            rows.Add(
            [
                $"RL-{e.Key}-{Label(index, "0000")}", received.ToString(dateFormats[language], CultureInfo.InvariantCulture),
                $"CU-{e.Key}-{Label(1 + (index * 13 + e.Region) % 997, "000")}",
                customers[language][(index * 11 + e.Region) % customers[language].Length], locale,
                $"SKU-{Label(1_000 + (index * 29 + e.Number) % 8_999, "0000")}",
                products[productIndex], serial, origins[originIndex], depots[depotIndex],
                received.AddMonths(-6 - index % 31).ToString(dateFormats[language], CultureInfo.InvariantCulture),
                Label(returned, "0"), Label(inspected, "0"), Label(repairable, "0"), Label(coverage, "0"),
                unitPrice.ToString("F2", culture), credit.ToString("F2", culture), intakeStates[language][state],
                findings[language][(index + e.Profile) % findings[language].Length],
                $"{disposition}\n{wrappedNote}"
            ]);
            locationLanguages.Add(new(index, 8, originLanguages[originIndex]));
            locationLanguages.Add(new(index, 9, depotLanguages[depotIndex]));
            if (productLanguages[productIndex] is { } productLanguage)
                locationLanguages.Add(new(index, 6, productLanguage));
        }

        var ledger = WithRowLanguages(Rows("century-operations-ledger", headers, rows, columns),
            rows.Select(row => row[4]), 1, 3, 10, 15, 16, 17, 18, 19) with
        {
            Style = new PdfStyle
            {
                Font = "body", FontSize = 7.2, LineSpacing = 1.06,
                Padding = new PdfInsets(1.1, 1.25, 1.1, 1.25),
                TableHeaderFill = new PdfColor(225, 239, 236),
                BorderColor = new PdfColor(163, 187, 183), BorderWidth = 0.12
            }
        };
        ledger = ledger with
        {
            CellLanguages = [.. ledger.CellLanguages.Where(cell => cell.Language != "en-GB" || cell.Column is not (17 or 18 or 19)),
                .. locationLanguages]
        };
        var noteExamples = new List<PdfRun> { new("Original notes in source languages: ") };
        for (var index = 0; index < notes.Length; index++)
        {
            if (index > 0)
                noteExamples.Add(new PdfRun(" / "));
            noteExamples.Add(new PdfRun(notes[index], locales[index]));
        }

        var title = "International reverse-logistics and repair ledger";
        var page = BookFlow(Size(1680, 310), $"{e.Firm("Century Operations")} / {e.Key}",
        [
            Heading("century-operations-opening", title),
            Text("century-operations-scope",
                $"Deterministic fictional RMA register with {Label(recordCount, "N0")} international return cases. Dates and EUR decimals follow each row's locale. " +
                "Credit is authorized only after full inspection and equals repairable units times unit EUR and coverage."),
            new PdfParagraph("century-operations-source-language-notes", [.. noteExamples])
            {
                Style = new PdfStyle { Font = "body", FontSize = 6.3, LineSpacing = 1.1, ParagraphSpacing = 3 }
            },
            new PdfLink("century-operations-open-closing", "Open the closing reconciliation", "century-operations-closing"),
            ledger,
            new PdfPageBreak("century-operations-closing-break"),
            Heading("century-operations-closing", "Closing reconciliation", 2),
            Text("century-operations-total",
                $"RMA records {Label(recordCount, "N0")}; returned units {Label(returnedUnits, "N0")}; inspected units {Label(inspectedUnits, "N0")}; " +
                $"repairable units {Label(repairableUnits, "N0")}; inspection pending {Label(inspectionPending, "N0")}; no-coverage reviews {Label(coverageReview, "N0")}."),
            Text("century-operations-credit-total",
                $"Cases with authorized credit {Label(creditedCases, "N0")}; total authorized customer credit EUR {Money(authorizedCredit)}."),
            new PdfLink("century-operations-return", "Return to the opening folio", "century-operations-opening")
        ], margin: 16);
        var document = Document(title, page);
        return new StressCase($"org-century-operations-{e.Key}",
            "One continuous 20-column native RMA table with 3,000 reconciled fictional customer returns, locale-formatted dates and EUR values, source-language tagged note examples, and repeated headers across a compact panoramic flow.",
            document, MinimumPages: 250,
            Limits: new PdfLimits { MaxOperations = 1_000_000, MaxPages = 1_024, MaxPdfBytes = 64 * 1024 * 1024 });
    }
}
