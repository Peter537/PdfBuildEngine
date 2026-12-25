using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private sealed record CreditCustomer(string Name, string FirstBranch, string SecondBranch, string Locale,
        string Currency, decimal EuroRate, string Cleared, string Held, string ProofDue);

    private static readonly CreditCustomer[] CreditCustomers =
    [
        new("Café des Dunes", "Dépôt\u00A0Nord", "Quai d’été", "fr-FR", "EUR", 1m, "Soldé", "À reporter", "Pièce requise"),
        new("Cafe\u0301 des Dunes", "Atelier du port", "Quai d’hiver", "fr-FR", "EUR", 1m, "Soldé", "À reporter", "Justificatif dû"),
        new("Rüti & Söhne", "Außendienst", "Büro Zürich", "de-CH", "CHF", 1.0542m, "Erledigt", "Übertrag", "Beleg fehlt"),
        new("Água d’Ouro", "Pátio da Sé", "Armazém Sul", "pt-PT", "EUR", 1m, "Liquidado", "A transportar", "Falta prova"),
        new("Küstenmaß", "Büro West", "Halle Süd", "de-DE", "EUR", 1m, "Erledigt", "Übertrag", "Beleg fehlt"),
        new("Peña del Río", "Nave del Sur", "Depósito A", "es-ES", "EUR", 1m, "Liquidado", "Saldo a favor", "Falta el aval"),
        new("A\u030Asäng & Söner", "Västra kajen", "Östra hallen", "sv-SE", "SEK", .0889m, "Avslutat", "Tillgodo", "Underlag saknas"),
        new("Ærø Kølelager", "Østre sal", "Søndre kaj", "da-DK", "DKK", .1340m, "Afregnet", "Til gode", "Bilag mangler"),
        new("Fen & Croft", "Old quay", "Civic market", "en-GB", "GBP", 1.1725m, "Settled", "Carry forward", "Proof due"),
        new("Étain du Lac", "Entrepôt\u00A0Est", "Marché d’été", "fr-CA", "CAD", .6843m, "Réglé", "Solde créditeur", "Pièce requise"),
        new("Città del Rame", "Scalo di città", "Molo più alto", "it-IT", "EUR", 1m, "Saldato", "Da riportare", "Prova mancante"),
        new("Suðurbrú ehf.", "Við ána", "Þjónustuver", "is-IS", "EUR", 1m, "Uppgert", "Inneign", "Vantar kvittun")
    ];

    private readonly record struct CreditMovement(string Currency, decimal Issued, decimal Applied, decimal Refunded,
        decimal EuroRate);

    private static StressCase CreateCenturyCommerceCase(OrganisationEdition e)
    {
        const int postings = 3072;
        var first = new DateOnly(2023, 12, 1);
        var accounts = CreditCustomers.Length * 2;
        var opening = Enumerable.Range(0, accounts).Select(i => 315.75m + i * 27.13m).ToArray();
        var balances = opening.ToArray();
        var movements = new List<CreditMovement>(postings);
        var rows = new List<string[]>(postings);
        string[] reasons = ["Freight rebate", "Price dispute", "Goods return", "Rate revision"];
        decimal appliedEuroTotal = 0, refundedEuroTotal = 0;

        for (var i = 0; i < postings; i++)
        {
            var entry = i + 1;
            var serial = Label(entry, "0000");
            var account = i * 7 % accounts;
            var customer = CreditCustomers[account / 2];
            var branch = account % 2 == 0 ? customer.FirstBranch : customer.SecondBranch;
            var culture = CultureInfo.GetCultureInfo(customer.Locale);
            var posted = first.AddDays(i / 8);
            var received = posted.AddDays(-(1 + entry % 5));
            var prior = balances[account];
            var issued = entry % 11 == 0 ? 0m : 21.50m + (entry * 3793 % 281_000) / 100m;
            var available = prior + issued;
            var proofDue = entry % 13 == 0 && available > 0;
            var demand = entry % 5 == 0 ? 0m : 93.21m + (entry * 5981 % 340_000) / 100m;
            var applied = proofDue ? 0m : Math.Min(available, demand);
            var residual = available - applied;
            var refunded = proofDue ? 0m : (entry % 7) switch
            {
                0 or 1 => residual,
                2 or 3 => CommerceCents(residual / 2),
                _ => 0m
            };
            var closing = residual - refunded;
            balances[account] = closing;
            var rate = customer.Currency == "EUR" ? 1m : customer.EuroRate + (i / 8 % 7 - 3) * .0001m;
            var appliedEuro = CommerceCents(applied * rate);
            var refundedEuro = CommerceCents(refunded * rate);
            appliedEuroTotal += appliedEuro;
            refundedEuroTotal += refundedEuro;
            movements.Add(new CreditMovement(customer.Currency, issued, applied, refunded, rate));

            var matched = new List<string>(3);
            if (applied > 0)
                matched.Add($"IV-{serial}");
            if (refunded > 0)
                matched.Add($"RF-{serial}");
            if (proofDue)
                matched.Add($"RQ-{serial}");
            var advice = proofDue ? customer.ProofDue : closing == 0 ? customer.Cleared : customer.Held;
            if (proofDue || refunded > 0)
                advice += $"\r\n{(proofDue ? "Request" : "Advice")} {serial}\n{CommerceDate(posted)}";
            var state = proofDue ? "Proof due" : closing == 0 ? "Cleared" : applied + refunded > 0 ? "Part held" : "Held";

            rows.Add([
                $"XC-{serial}", received.ToString("d", culture), posted.ToString("d", culture),
                $"AR-{Label(account + 1, "000")}", $"{customer.Name}\n{branch}", customer.Locale, customer.Currency,
                issued == 0 ? "—" : $"CN-{serial}", issued == 0 ? "Carry review" : reasons[(i + i / accounts) % reasons.Length],
                Local(prior), Local(issued), Local(-applied), Local(-refunded), Local(closing),
                rate.ToString("F4", CultureInfo.InvariantCulture), Money(-appliedEuro), Money(-refundedEuro),
                matched.Count == 0 ? "—" : string.Join("\n", matched), state, advice
            ]);

            string Local(decimal value) => value.ToString("N2", culture).Replace('-', '−');
        }

        var ledger = WithRowLanguages(Rows("credit-postings",
            ["Entry ID", "Advice\nreceived", "Posted", "Account", "Customer / branch", "Locale", "CCY",
             "Credit ref", "Reason", "Opening", "Issued", "Applied", "Refunded", "Carry", "EUR per\nunit",
             "Applied\nEUR", "Refunded\nEUR", "Matched item", "Status", "Customer advice"], rows,
            PdfColumn.Fixed(55), PdfColumn.Fixed(54), PdfColumn.Fixed(54), PdfColumn.Fixed(42), PdfColumn.Fixed(105),
            PdfColumn.Fixed(36), PdfColumn.Fixed(31), PdfColumn.Fixed(53), PdfColumn.Fixed(65), CommerceNumber(58),
            CommerceNumber(58), CommerceNumber(58), CommerceNumber(58), CommerceNumber(58), CommerceNumber(55),
            CommerceNumber(64), CommerceNumber(64), PdfColumn.Fixed(73), PdfColumn.Fixed(61), PdfColumn.Weight()),
            rows.Select(row => row[5]), 1, 2, 4, 9, 10, 11, 12, 13, 19) with
        {
            Style = TableInk with { FontSize = 8.25, TableHeaderFill = Warm }
        };
        ledger = ledger with
        {
            CellLanguages = [.. ledger.CellLanguages.Where(cell => cell.Column != 19 ||
                (cell.Language != "en-GB" && !rows[cell.Row - 1][19].Contains('\n')))]
        };
        const string title = "Cross-border customer credit clearing";
        var content = new List<PdfBlock>
        {
            Heading("credit-opening", title),
            Text("credit-scope", $"Synthetic desk journal from {CommerceDate(first)} through {CommerceDate(first.AddDays((postings - 1) / 8))}. Each branch has its own account, including customers with identically displayed legal names. Locale governs dates and local amounts. CCY is the account’s contract currency."),
            Text("credit-policy", "Add issued credits and the two signed deductions to opening credit to obtain carry. Invoice applications use IV references, bank refunds use RF, and RQ requests suspend both. Multiply each deduction by the posting-day euro rate and round to cents, half away from zero."),
            new PdfParagraph("credit-languages", [
                new("The advice column quotes the local desk. "),
                new("«À reporter»", "fr-FR"), new(" and "), new("“Til gode”", "da-DK"),
                new(" carry credit forward. "), new("«Falta el aval»", "es-ES"), new(" and "),
                new("“Beleg fehlt”", "de-CH"), new(" request supporting evidence.")
            ]),
            new PdfLink("credit-to-control", "Open the closing currency reconciliation", "credit-closing"),
            ledger,
            new PdfPageBreak("credit-control-break"),
            Heading("credit-closing", "Closing currency reconciliation"),
            Text("credit-period", $"Posted through XC-{Label(postings, "0000")} across {accounts} accounts. Each closing figure is the sum of the last carry on the accounts in that currency. Review figures use English number formatting.")
        };
        foreach (var currency in movements.GroupBy(posting => posting.Currency).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var bookAccounts = Enumerable.Range(0, accounts).Where(i => CreditCustomers[i / 2].Currency == currency.Key).ToArray();
            var initial = bookAccounts.Sum(i => opening[i]);
            var final = bookAccounts.Sum(i => balances[i]);
            var credits = currency.Sum(p => p.Issued);
            var applied = currency.Sum(p => p.Applied);
            var refunded = currency.Sum(p => p.Refunded);
            if (initial + credits - applied - refunded != final)
                throw new InvalidOperationException($"Customer credits do not reconcile for {currency.Key}.");
            content.Add(Text($"credit-control-{currency.Key}", $"{currency.Key} / {currency.Count()} postings. Opening {Money(initial)} + issued {Money(credits)} + applied {Money(-applied)} + refunded {Money(-refunded)} = closing {Money(final)}."));
        }
        var converted = movements.Sum(m => CommerceCents(m.Applied * m.EuroRate) + CommerceCents(m.Refunded * m.EuroRate));
        if (converted != appliedEuroTotal + refundedEuroTotal)
            throw new InvalidOperationException("The converted applications and refunds do not reconcile.");
        content.Add(Text("credit-cleared-eur", $"Cleared in EUR / Invoice applications {Money(appliedEuroTotal)} and bank refunds {Money(refundedEuroTotal)}. Total value cleared {Money(converted)}."));
        content.Add(new PdfLink("credit-to-opening", "Return to the opening journal", "credit-opening"));
        return OrganisationCase("century-commerce", "A continuous 20-column customer credit journal with localized advice, signed cash and invoice clearing, and an independent account balance reconciliation.",
            e, Document(title, BookFlow(Size(1238, 360), $"{e.Firm("Credit Clearing")} / Journal {e.Key}", content, margin: 18)),
            minimumPages: 250);
    }
}
