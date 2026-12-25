using System.Collections.Immutable;
using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private sealed record WideMergeLabels(string Language, string Title, string Header, string Policy,
        string Closing, string ToClosing, string ToStart, string Footer, string[] States, string[] Columns);

    private static readonly WideMergeLabels[] WideMergeLanguages =
    [
        new("en-GB", "Customer shipment reconciliation", "Customer shipments",
            "Synthetic orders and credits. All amounts are in EUR. Net is quantity times price less the discount. " +
            "VAT is rounded per row. The balance is gross less the amount already applied.",
            "Shipment reconciliation", "Open the reconciliation", "Return to the opening", "Page {page} of {pages}",
            ["Posted", "Pending", "Reviewed"],
            ["Reference", "Customer account", "Depot", "Locale", "Posted", "Due date", "Item", "Lot", "Channel", "Route",
                "Qty", "Price", "Discount", "Net", "VAT %", "VAT", "Gross", "Balance", "Status", "Review"]),
        new("fr-FR", "Rapprochement des expéditions clients", "Expéditions clients",
            "Commandes et avoirs fictifs. Tous les montants sont en EUR. Le net est la quantité fois le prix moins la remise. " +
            "La TVA est arrondie par ligne. Le solde est le brut moins le montant déjà affecté.",
            "Rapprochement final", "Ouvrir le rapprochement", "Revenir au début", "Page {page} sur {pages}",
            ["Comptabilisé", "En attente", "Contrôlé"],
            ["Référence", "Compte client", "Dépôt", "Langue", "Saisie", "Échéance", "Article", "Lot", "Canal", "Trajet",
                "Qté", "Prix", "Remise", "Net", "TVA %", "TVA", "Brut", "Solde", "Statut", "Contrôle"]),
        new("de-DE", "Abgleich der Kundenlieferungen", "Kundenlieferungen",
            "Fiktive Aufträge und Gutschriften. Alle Beträge sind in EUR. Netto ist Menge mal Preis abzüglich Rabatt. " +
            "Die MwSt. wird je Zeile gerundet. Der Saldo ist der Bruttobetrag abzüglich des bereits verrechneten Betrags.",
            "Abschlussabgleich", "Zum Abschlussabgleich", "Zurück zum Anfang", "Seite {page} von {pages}",
            ["Gebucht", "Offen", "Geprüft"],
            ["Referenz", "Kundenkonto", "Lager", "Sprache", "Buchung", "Fällig", "Artikel", "Los", "Kanal", "Route",
                "Menge", "Preis", "Rabatt", "Netto", "MwSt. %", "MwSt.", "Brutto", "Saldo", "Status", "Prüfung"]),
        new("da-DK", "Afstemning af kundeleverancer", "Kundeleverancer",
            "Fiktive ordrer og kreditnotaer. Alle beløb er i EUR. Netto er antal gange pris minus rabat. " +
            "Moms afrundes pr. linje. Saldoen er bruttobeløbet minus det allerede modregnede beløb.",
            "Afsluttende afstemning", "Åbn afstemningen", "Tilbage til starten", "Side {page} af {pages}",
            ["Bogført", "Afventer", "Kontrolleret"],
            ["Reference", "Kundekonto", "Lager", "Sprog", "Bogført", "Forfald", "Vare", "Parti", "Kanal", "Rute",
                "Antal", "Pris", "Rabat", "Netto", "Moms %", "Moms", "Brutto", "Saldo", "Status", "Kontrol"])
    ];

    private static readonly (string Name, string Account, string Depot, string Language)[] WideMergeCustomers =
    [
        ("Émile Laurent", "Comptoir des pièces", "Nîmes", "fr-FR"),
        ("Søren Åberg", "Øresund Kundeservice", "Århus", "da-DK"),
        ("Hélène Weiß", "Großhandel Süd", "Köln", "de-DE"),
        ("João da Conceição", "Armazém de Peças", "Évora", "pt-PT"),
        ("Ana Muñoz", "Depósito del Niño", "Málaga", "es-ES"),
        ("Guðrún Jónsdóttir", "Vörur fyrir félagið", "Ísafjörður", "is-IS"),
        ("Amélie Noël", "CAFE\u0301 du Port", "Québec", "fr-CA"),
        ("Bjørn Solberg", "Døgnlager Sør", "Tønsberg", "nb-NO")
    ];

    private static StressCase CreateWideMergeCase(OrganisationEdition e)
    {
        var labels = WideMergeLanguages[Array.IndexOf(new[] { 1, 18, 33, 48 }, e.Number)];
        var rowCount = 1_180 + e.Number * 5;
        var title = $"{labels.Title} / {e.Key}";
        var margin = new PdfInsets(24);
        var glossary = new PdfParagraph("wide-merge-glossary", [
            new PdfRun("Voir le bordereau. ", "fr-FR"), new PdfRun("Se følgesedlen. ", "da-DK"),
            new PdfRun("Ver nota de entrega. ", "pt-PT"), new PdfRun("Siehe Lieferschein.", "de-DE")
        ]);
        var start = new DateOnly(2027, 1, 1).AddDays(e.Number);
        var rows = new PdfTemplateRows([.. Enumerable.Range(1, rowCount).Select(row => WideMergeShipment(e, labels, start, row))]);
        var totals = new[] { "units", "net", "tax", "gross", "balance" }.ToImmutableDictionary(key => key,
            key => (PdfTemplateValue)new PdfTemplateNumber(rows.Value.Sum(row => ((PdfTemplateNumber)row[key]).Value)));
        var table = Rows("wide-merge-table", labels.Columns, [],
            PdfColumn.Fixed(73), PdfColumn.Weight(), PdfColumn.Fixed(60), PdfColumn.Fixed(45), PdfColumn.Fixed(60),
            PdfColumn.Fixed(60), PdfColumn.Fixed(46), PdfColumn.Fixed(45), PdfColumn.Fixed(49), PdfColumn.Fixed(49),
            WideMergeNumber(44), WideMergeNumber(58), WideMergeNumber(58), WideMergeNumber(65), WideMergeNumber(48),
            WideMergeNumber(62), WideMergeNumber(65), WideMergeNumber(65), PdfColumn.Fixed(76), PdfColumn.Fixed(56));
        var document = Document(title, new PdfPage(Size(1320, 486), [], Flow: new PdfPageFlow([
            Heading("wide-merge-title", title), Text("wide-merge-policy", labels.Policy), glossary,
            new PdfLink("wide-merge-next", labels.ToClosing, "wide-merge-closing"), table,
            new PdfPageBreak("wide-merge-close-start"), Heading("wide-merge-closing", labels.Closing, 2),
            Rows("wide-merge-totals", [labels.Columns[10], labels.Columns[13], labels.Columns[15], labels.Columns[16], labels.Columns[17]], [],
                WideMergeNumber(90), WideMergeNumber(135), WideMergeNumber(135), WideMergeNumber(135), WideMergeNumber(135)),
            Text("wide-merge-end", $"END-WMR-{e.Key} / {rowCount.ToString(CultureInfo.InvariantCulture)}"),
            new PdfLink("wide-merge-back", labels.ToStart, "wide-merge-title")
        ], margin, $"{labels.Header} / {e.Key}", labels.Footer))) with { Language = labels.Language };

        var dateFormat = labels.Language == "en-GB" ? "yyyy-MM-dd" : "dd/MM/yyyy";
        PdfTemplateColumn[] shipmentFields = [
            new("ref"), new("account") { LanguageField = "locale" }, new("depot") { LanguageField = "locale" }, new("locale"),
            LocalColumn("posted", dateFormat), LocalColumn("due", dateFormat), new("item"), new("lot"), new("channel"), new("route"),
            new("units", "0"), LocalColumn("price", "#,##0.00"), LocalColumn("discount", "#,##0.00"), LocalColumn("net", "#,##0.00"),
            new("rate", "0"), LocalColumn("tax", "#,##0.00"), LocalColumn("gross", "#,##0.00"),
            LocalColumn("balance", "#,##0.00"), LocalColumn("state"), new("review")
        ];
        PdfTemplateColumn[] totalFields = [new("units", "0"), LocalColumn("net", "#,##0.00"),
            LocalColumn("tax", "#,##0.00"), LocalColumn("gross", "#,##0.00"), LocalColumn("balance", "#,##0.00")];
        var schema = shipmentFields.ToImmutableDictionary(field => field.Field, field => field.Field switch
        {
            "posted" or "due" => PdfTemplateType.Date,
            "units" or "price" or "discount" or "net" or "rate" or "tax" or "gross" or "balance" => PdfTemplateType.Decimal,
            _ => PdfTemplateType.Text
        });
        var totalsSchema = totals.Keys.ToImmutableDictionary(key => key, _ => PdfTemplateType.Decimal);
        var binderCulture = labels.Language;
        var totalRows = new PdfTemplateRows([totals]);
        // The version 0.1 binder formats en-GB and da-DK. Format French and German rows at the sample boundary.
        if (labels.Language is "fr-FR" or "de-DE")
        {
            var culture = CultureInfo.GetCultureInfo(labels.Language);
            rows = FormatWideMergeRows(rows, shipmentFields, culture);
            totalRows = FormatWideMergeRows(totalRows, totalFields, culture);
            schema = schema.Keys.ToImmutableDictionary(key => key, _ => PdfTemplateType.Text);
            totalsSchema = totalsSchema.Keys.ToImmutableDictionary(key => key, _ => PdfTemplateType.Text);
            shipmentFields = [.. shipmentFields.Select(field => field with { Format = null })];
            totalFields = [.. totalFields.Select(field => field with { Format = null })];
            binderCulture = "en-GB";
        }
        var template = new PdfTemplate(document, [new("shipments", PdfTemplateType.Rows, Fields: schema),
            new("totals", PdfTemplateType.Rows, Fields: totalsSchema)], [
            new PdfBindRows(table.Id, "shipments", [.. shipmentFields]),
            new PdfBindRows("wide-merge-totals", "totals", [.. totalFields])
        ], binderCulture);
        var data = ImmutableDictionary<string, PdfTemplateValue>.Empty.Add("shipments", rows)
            .Add("totals", totalRows);
        return new StressCase($"org-wide-shipment-merge-{e.Key}",
            "Twenty-column customer shipment reconciliation with typed dates and EUR entries, four locales and archive replay.",
            document, MinimumPages: 64, Template: template, Data: new PdfTemplateData(data), VerifyArchive: true);

        PdfTemplateColumn LocalColumn(string field, string? format = null) => new(field, format) { Language = labels.Language };
    }

    private static PdfTemplateRows FormatWideMergeRows(PdfTemplateRows rows, PdfTemplateColumn[] fields, CultureInfo culture) =>
        new([.. rows.Value.Select(row => fields.ToImmutableDictionary(field => field.Field, field => row[field.Field] switch
        {
            PdfTemplateDate date => new PdfTemplateText(date.Value.ToString(field.Format, culture)),
            PdfTemplateNumber amount => new PdfTemplateText(amount.Value.ToString(field.Format, culture)),
            var text => text
        }))]);

    private static PdfColumn WideMergeNumber(double width) => PdfColumn.Fixed(width) with { Alignment = PdfTextAlignment.Right };

    private static ImmutableDictionary<string, PdfTemplateValue> WideMergeShipment(OrganisationEdition e,
        WideMergeLabels labels, DateOnly start, int row)
    {
        var customer = WideMergeCustomers[(e.Region + row - 1) % WideMergeCustomers.Length];
        var posted = start.AddDays((row - 1) / 4);
        var units = (row % 11 == 0 ? -1 : 1) * (row % 37 + 1);
        var price = 12.34m + ((row * 137 + e.Number * 53) % 72_400) * .01m;
        var discount = row % 5 == 0 ? units * 1.25m : 0m;
        var net = units * price - discount;
        var rate = row % 4 == 0 ? 0 : row % 3 == 0 ? 5 : 20;
        var tax = decimal.Round(net * rate / 100m, 2, MidpointRounding.AwayFromZero);
        var gross = net + tax;
        var balance = row % 7 == 0 ? 0m : row % 7 == 1
            ? decimal.Round(gross / 2m, 2, MidpointRounding.AwayFromZero) : gross;
        return ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("ref", new PdfTemplateText($"WMR-{e.Key}-{Label(row, "0000")}"))
            .Add("account", new PdfTemplateText($"{customer.Name}\n{customer.Account}"))
            .Add("depot", new PdfTemplateText(customer.Depot)).Add("locale", new PdfTemplateText(customer.Language))
            .Add("posted", new PdfTemplateDate(posted)).Add("due", new PdfTemplateDate(posted.AddDays(14 + row % 3 * 7)))
            .Add("item", new PdfTemplateText($"P-{Label(row % 153 + 1, "000")}"))
            .Add("lot", new PdfTemplateText($"L-{Label(row % 87 + 1, "00")}"))
            .Add("channel", new PdfTemplateText($"C-{Label(row % 5 + 1, "00")}"))
            .Add("route", new PdfTemplateText($"R-{Label(row % 13 + 1, "00")}"))
            .Add("units", new PdfTemplateNumber(units)).Add("price", new PdfTemplateNumber(price))
            .Add("discount", new PdfTemplateNumber(discount)).Add("net", new PdfTemplateNumber(net))
            .Add("rate", new PdfTemplateNumber(rate)).Add("tax", new PdfTemplateNumber(tax))
            .Add("gross", new PdfTemplateNumber(gross)).Add("balance", new PdfTemplateNumber(balance))
            .Add("state", new PdfTemplateText(labels.States[row % labels.States.Length]))
            .Add("review", new PdfTemplateText(row % 6 == 0 ? "" : $"RV-{Label(row % 37 + 1, "00")}"));
    }
}
