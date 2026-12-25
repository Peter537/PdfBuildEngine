using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private const int CommerceLinesPerMonth = 28;

    private sealed record CommerceCustomer(string Label, string Branch, string Language, string Currency,
        decimal EurosPerUnit, string Note, string Article);

    private static readonly CommerceCustomer[] CommerceCustomers =
    [
        new("Café des Écluses", "Dépôt d’été", "fr-FR", "EUR", 1m, "Vérifier la référence du dépôt avant de valider le lot.", "Filtre à mailles"),
        new("Cafe\u0301 des Écluses", "Dépôt d’hiver", "fr-FR", "EUR", 1m, "Le dépôt d’hiver utilise un compte distinct.", "Câble tressé"),
        new("Sølvbro Handel", "Østlager", "da-DK", "DKK", .1341m, "Kontrollér lagerets kode før bogføring.", "Målebånd"),
        new("Río de Vidrio", "Almacén sur", "es-ES", "EUR", 1m, "Conserve la referencia del envío y el número de lote.", "Válvula de latón"),
        new("Grünwald Geräte", "Werk Süd", "de-DE", "CHF", 1.0432m, "Bitte die Belegnummer und die Menge prüfen.", "Prüfgerät"),
        new("Armazém do Pátio", "Armazém B", "pt-PT", "EUR", 1m, "Confirme o número da guia e a referência do lote.", "Válvula de pressão"),
        new("Åsäng Verkstad", "Västra lagret", "sv-SE", "SEK", .0908m, "Kontrollera lagrets kod och antalet före bokföring.", "Mäthjul"),
        new("Fjord & Fen", "West depot", "en-GB", "GBP", 1.1736m, "Match the depot and the account before posting.", "Returnable reel")
    ];

    private sealed record CommerceRegister(string Rule, PdfTable Table, string Closing);

    private static IEnumerable<StressCase> CreateWideCommerceCases(OrganisationEdition e)
    {
        yield return OrganisationCase("wide-export-invoices",
            "Cross-border invoice register with local-currency posting, tax, per-line euro conversion and credits.",
            e, CommerceBook(e, "Cross-border invoice register", 1120, InvoiceRegister), minimumPages: 52);
        yield return OrganisationCase("wide-returns-disposition",
            "Returns inspection book linking split and missing units to customer credits and disposal decisions.",
            e, CommerceBook(e, "Customer returns and credit authorisations", 1080, ReturnsRegister), minimumPages: 52);
        yield return OrganisationCase("wide-contract-prices",
            "Contract price catalogue comparing tier thresholds, quoted quantities and negotiated basket savings.",
            e, CommerceBook(e, "Negotiated price catalogue", 1160, ContractRegister), minimumPages: 52);
        yield return OrganisationCase("wide-marketplace-settlement",
            "Marketplace remittance statements with returns, fees and a rolling reserve control.",
            e, CommerceBook(e, "Marketplace remittance statements", 1200, SettlementRegister), minimumPages: 52);
    }

    private static PdfDocument CommerceBook(OrganisationEdition e, string title, int width,
        Func<OrganisationEdition, int, DateOnly, CommerceRegister> createRegister)
    {
        var pages = new List<PdfPage>();
        var first = new DateOnly(2024, 1, 1).AddMonths(e.Profile);
        for (var month = 0; month < 26 + e.Region; month++)
        {
            var start = first.AddMonths(month);
            var period = start.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var customer = CommerceCustomers[(month + e.Number) % CommerceCustomers.Length];
            var register = createRegister(e, month, start);
            var header = $"{e.Firm("Trade Services")} / {title} / {period} / {e.Key}";
            pages.Add(BookFlow(Size(width, 535), header, [
                Heading($"title-{month}", $"{title} / {period}"),
                Text($"rule-{month}", register.Rule),
                new PdfParagraph($"office-{month}", [
                    new($"Synthetic customer file {e.Key} / {customer.Branch} / "),
                    new(customer.Note, customer.Language)
                ]),
                register.Table,
                Text($"control-{month}", register.Closing)
            ], margin: 26) with { Label = period });
        }
        return Document(title, [.. pages]);
    }

    private static int CommercePartyIndex(int line, OrganisationEdition e) => (line + e.Number) % CommerceCustomers.Length;

    private static CommerceCustomer CommerceParty(int line, OrganisationEdition e) => CommerceCustomers[CommercePartyIndex(line, e)];

    private static string CommerceAccount(int line, OrganisationEdition e) =>
        $"AC-{e.Key}-{Label(CommercePartyIndex(line, e) + 1)}";

    private static string CommerceDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static decimal CommerceCents(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    private static PdfColumn CommerceNumber(int width) => PdfColumn.Fixed(width) with { Alignment = PdfTextAlignment.Right };

    private static string CommerceLocalAmount(decimal value, string language)
    {
        var english = Money(value);
        return language switch
        {
            "en-GB" => english,
            "fr-FR" or "sv-SE" => english.Replace(',', '\u202F').Replace('.', ','),
            _ => english.Replace(',', '_').Replace('.', ',').Replace('_', '.')
        };
    }

    private static CommerceRegister InvoiceRegister(OrganisationEdition e, int month, DateOnly start)
    {
        var rows = new List<string[]>();
        decimal invoiceTotal = 0, creditTotal = 0;
        for (var i = 0; i < CommerceLinesPerMonth; i++)
        {
            var line = month * CommerceLinesPerMonth + i;
            var party = CommerceParty(line, e);
            var day = start.AddDays(i);
            var units = (line % 9 == 0 ? -1 : 1) * (2 + (line * 3 + e.Number) % 31);
            var price = 37.85m + (line * 7 + e.Number) % 83 + .05m * i;
            var net = units * price;
            var rate = (line % 4) switch { 0 => 0, 1 => 5, _ => 20 };
            var tax = CommerceCents(net * rate / 100m);
            var payable = CommerceCents((net + tax) * party.EurosPerUnit);
            if (payable < 0) creditTotal += payable;
            else invoiceTotal += payable;
            rows.Add([
                $"{(units < 0 ? "CR" : "IV")}-{e.Key}-{Label(line + 1, "0000")}", CommerceAccount(line, e),
                $"{party.Label}\n{party.Branch}", party.Article, CommerceDate(day), CommerceDate(day.AddDays(30)),
                party.Currency, Label(units, "0"), CommerceLocalAmount(price, party.Language),
                CommerceLocalAmount(net, party.Language), Label(rate, "0"), CommerceLocalAmount(tax, party.Language),
                CommerceLocalAmount(net + tax, party.Language),
                party.EurosPerUnit.ToString("F4", CultureInfo.InvariantCulture), Money(payable)
            ]);
        }
        var table = WithRowLanguages(Rows($"invoices-{month}",
            ["Document", "Account", "Bill to / branch", "Article", "Issued", "Due", "CCY", "Qty", "Unit price",
             "Net", "Tax %", "Tax", "Gross", "EUR / CCY", "Gross EUR"], rows,
            PdfColumn.Fixed(83), PdfColumn.Fixed(66), PdfColumn.Weight(1.4), PdfColumn.Weight(1.15),
            PdfColumn.Fixed(66), PdfColumn.Fixed(66), PdfColumn.Fixed(38), CommerceNumber(34), CommerceNumber(59),
            CommerceNumber(72), CommerceNumber(40), CommerceNumber(66), CommerceNumber(75), CommerceNumber(64), CommerceNumber(81)),
            Enumerable.Range(0, CommerceLinesPerMonth)
                .Select(i => CommerceParty(month * CommerceLinesPerMonth + i, e).Language),
            2, 3, 8, 9, 11, 12);
        return new("Quantities are signed. Apply the illustrated tax rate to the net amount and round to cents. Multiply each gross amount by its euro rate and round before adding the euro column.",
            table, $"Monthly control / Invoice EUR {Money(invoiceTotal)} + signed credit EUR {Money(creditTotal)} = gross receivable EUR {Money(invoiceTotal + creditTotal)}.");
    }

    private static CommerceRegister ReturnsRegister(OrganisationEdition e, int month, DateOnly start)
    {
        var rows = new List<string[]>();
        var requested = 0;
        var inspected = 0;
        var credited = 0;
        decimal refund = 0;
        for (var i = 0; i < CommerceLinesPerMonth; i++)
        {
            var line = month * CommerceLinesPerMonth + i;
            var party = CommerceParty(line, e);
            var expected = 1 + (line * 7 + e.Number) % 13;
            var received = line % 11 == 0 ? 0 : expected - (line % 5 == 0 ? 1 : 0);
            var refused = line % 4 == 0 ? Math.Min(2, received) : 0;
            var scrap = line % 3 == 0 ? Math.Min(1, received - refused) : 0;
            var restock = received - refused - scrap;
            var eligible = restock + scrap;
            var price = 18.25m + (line * 13 + e.Number) % 51;
            var credit = -(eligible * price);
            requested += expected;
            inspected += received;
            credited += eligible;
            refund += credit;
            rows.Add([
                $"RT-{e.Key}-{Label(line + 1, "0000")}", CommerceAccount(line, e), $"{party.Label}\n{party.Branch}",
                $"SO-{e.Key}-{Label(line + 501, "0000")}", party.Article, CommerceDate(start.AddDays(i)),
                Label(expected, "0"), Label(received, "0"), Label(expected - received, "0"), Label(restock, "0"),
                Label(scrap, "0"), Label(refused, "0"), Label(eligible, "0"), Money(price), Money(credit),
                received == 0 ? "Awaiting lot" : received != expected ? "Part received" : refused > 0 ? "Review refusal" : "Complete"
            ]);
        }
        var table = WithRowLanguages(Rows($"returns-{month}",
            ["Return ID", "Account", "Returning branch", "Sale reference", "Article", "Opened", "Claimed", "Seen",
             "Missing", "Restock", "Scrap", "Refused", "Credit qty", "Unit EUR", "Credit EUR", "Inspection"], rows,
            PdfColumn.Fixed(77), PdfColumn.Fixed(65), PdfColumn.Weight(1.45), PdfColumn.Fixed(80), PdfColumn.Weight(1.2),
            PdfColumn.Fixed(65), CommerceNumber(48), CommerceNumber(35), CommerceNumber(47), CommerceNumber(46),
            CommerceNumber(38), CommerceNumber(46), CommerceNumber(51), CommerceNumber(56), CommerceNumber(65), PdfColumn.Fixed(80)),
            Enumerable.Range(0, CommerceLinesPerMonth)
                .Select(i => CommerceParty(month * CommerceLinesPerMonth + i, e).Language),
            2, 4);
        return new("Inspect each returned unit as restock, scrap or refused. Credit restocked and scrapped units. A missing unit stays open against its sales reference.",
            table, $"Monthly control / Claimed {requested} units, inspected {inspected}, still missing {requested - inspected}. Credited {credited} units. Signed credit total EUR {Money(refund)}.");
    }

    private static CommerceRegister ContractRegister(OrganisationEdition e, int month, DateOnly start)
    {
        var rows = new List<string[]>();
        decimal listTotal = 0, quoteTotal = 0;
        for (var i = 0; i < CommerceLinesPerMonth; i++)
        {
            var line = month * CommerceLinesPerMonth + i;
            var party = CommerceParty(line, e);
            var minimum = 5 + line % 6;
            var bulk = minimum + 12 + line % 9;
            var qty = (i % 5) switch { 0 => minimum - 1, 1 => minimum, 2 => bulk - 1, 3 => bulk, _ => bulk + 7 };
            var list = 45.95m + (line * 5 + e.Number) % 106;
            var trade = CommerceCents(list * .925m);
            var volume = CommerceCents(list * .875m);
            var applied = qty >= bulk ? volume : qty >= minimum ? trade : list;
            var quoted = qty * applied;
            var sku = CommercePartyIndex(line, e) * 20 + (line / CommerceCustomers.Length) % 20 + 1;
            listTotal += qty * list;
            quoteTotal += quoted;
            rows.Add([
                $"QT-{e.Key}-{Label(line + 1, "0000")}", CommerceAccount(line, e), $"{party.Label}\n{party.Branch}",
                $"SKU-{Label(sku, "000")}", party.Article,
                CommerceDate(start), CommerceDate(start.AddMonths(1).AddDays(-1)), Money(list), Label(minimum, "0"),
                Money(trade), Label(bulk, "0"), Money(volume), Label(qty, "0"), Money(applied), Money(quoted), Money(qty * list - quoted)
            ]);
        }
        var table = WithRowLanguages(Rows($"prices-{month}",
            ["Quote line", "Account", "Contract holder", "Stock code", "Description", "From", "Through", "List EUR",
             "Trade min", "Trade EUR", "Bulk min", "Bulk EUR", "Quote qty", "Used EUR", "Basket EUR", "Saved EUR"], rows,
            PdfColumn.Fixed(81), PdfColumn.Fixed(67), PdfColumn.Weight(1.45), PdfColumn.Fixed(68), PdfColumn.Weight(1.2),
            PdfColumn.Fixed(65), PdfColumn.Fixed(65), CommerceNumber(57), CommerceNumber(55), CommerceNumber(60),
            CommerceNumber(52), CommerceNumber(57), CommerceNumber(55), CommerceNumber(60), CommerceNumber(72), CommerceNumber(69)),
            Enumerable.Range(0, CommerceLinesPerMonth)
                .Select(i => CommerceParty(month * CommerceLinesPerMonth + i, e).Language),
            2, 4);
        return new("Monthly customer quote in EUR. Each threshold is inclusive and applies to the whole line. Trade is 7.5% below list and bulk is 12.5% below list. Round unit rates before extending the basket.",
            table, $"Basket comparison / List EUR {Money(listTotal)} less negotiated savings EUR {Money(listTotal - quoteTotal)} = quoted basket EUR {Money(quoteTotal)}.");
    }

    private static CommerceRegister SettlementRegister(OrganisationEdition e, int month, DateOnly start)
    {
        var rows = new List<string[]>();
        decimal payoutTotal = 0;
        var openingPerSeller = 67.75m + e.Number * .55m + month * .25m;
        var sellerReserves = Enumerable.Repeat(openingPerSeller, CommerceCustomers.Length).ToArray();
        var opening = sellerReserves.Sum();
        var held = opening;
        for (var i = 0; i < CommerceLinesPerMonth; i++)
        {
            var line = month * CommerceLinesPerMonth + i;
            var party = CommerceParty(line, e);
            var sales = 140.80m + (line * 337 + e.Number) % 2750;
            var returns = i % 7 == 0 ? -sales - 24.50m : i % 3 == 0 ? -CommerceCents(sales * .25m) : 0m;
            var rate = (line % 3) switch { 0 => 3, 1 => 5, _ => 7 };
            var fee = -CommerceCents(sales * rate / 100m);
            var freight = i % 4 == 0 ? 0m : -8.70m - i;
            var withheld = CommerceCents(Math.Max(0m, sales + returns) * .04m);
            var seller = CommercePartyIndex(line, e);
            var released = i % 5 == 0 ? Math.Min(sellerReserves[seller], 125.25m) : 0m;
            sellerReserves[seller] += withheld - released;
            held += withheld - released;
            var payout = sales + returns + fee + freight - withheld + released;
            payoutTotal += payout;
            rows.Add([
                $"ST-{e.Key}-{Label(line + 1, "0000")}", CommerceAccount(line, e), $"{party.Label}\n{party.Branch}",
                CommerceDate(start.AddDays(i)), Money(sales), Money(returns),
                Label(rate, "0"), Money(fee), Money(freight), Money(withheld), Money(released), Money(sellerReserves[seller]), Money(held), Money(payout),
                payout < 0 ? "Debit" : "Remit"
            ]);
        }
        var table = WithRowLanguages(Rows($"remittances-{month}",
            ["Clearing ref", "Seller ID", "Seller / outlet", "Booked", "Sales EUR", "Returns EUR",
             "Fee %", "Fee EUR", "Freight EUR", "Withheld EUR", "Release EUR", "Seller reserve", "Pool EUR", "Payout EUR", "Direction"], rows,
            PdfColumn.Fixed(83), PdfColumn.Fixed(70), PdfColumn.Weight(), PdfColumn.Fixed(68),
            CommerceNumber(77), CommerceNumber(78), CommerceNumber(45), CommerceNumber(70), CommerceNumber(74),
            CommerceNumber(78), CommerceNumber(76), CommerceNumber(85), CommerceNumber(76), CommerceNumber(80), PdfColumn.Fixed(65)),
            Enumerable.Range(0, CommerceLinesPerMonth)
                .Select(i => CommerceParty(month * CommerceLinesPerMonth + i, e).Language),
            2);
        return new($"Batch BT-{e.Key}-{Label(month + 1)} opens a separate reserve of EUR {Money(openingPerSeller)} for each seller. Subtract the hold and add that seller’s release to signed sales, returns, fees and freight.",
            table, $"Batch control / Opening reserve EUR {Money(opening)}, net reserve movement EUR {Money(held - opening)}, closing reserve EUR {Money(held)}. Aggregate payout EUR {Money(payoutTotal)}.");
    }
}
