using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static readonly (string ShortName, string LegalName)[] LongLedgerCustomers =
    [
        ("Glasshouse", "Glasshouse Cooperative for Regional Growing,\nWinter Storage and Shared Equipment Services"),
        ("Foundry", "Foundry Mutual Association for Reclaimed\nMaterials, Workshop Access and Safety Audits"),
        ("Waterworks", "Waterworks Partnership for Reservoir\nMonitoring, Meter Tests and Field Maintenance"),
        ("Cold Stores", "Cold Stores Consortium for Multi-Site\nRefrigeration and Temperature Records"),
        ("Field Stations", "Field Stations Network for Mobile Laboratories,\nEquipment Hire and Sample Transport"),
        ("Public Markets", "Public Markets Federation for Covered Stall\nFacilities, Goods Lifts and Vendor Services")
    ];

    private static readonly string[] LongLedgerServices =
        ["meter inspection", "calibration", "equipment hire", "site visit", "storage", "parts handling", "sample transport"];

    private readonly record struct LedgerAmounts(decimal Net, decimal Vat)
    {
        internal decimal Gross => Net + Vat;

        internal LedgerAmounts Add(LedgerAmounts other) => new(Net + other.Net, Vat + other.Vat);
    }

    private static IEnumerable<StressCase> CreateLongAccountCases(OrganisationEdition e)
    {
        if (e.Number is 1 or 48)
            yield return OrganisationCase("long-account-ledger",
                "Multi-year synthetic customer ledger with signed rounded VAT, monthly subtotals and a closing balance for each customer.",
                e, LongAccountLedger(e), minimumPages: e.Number == 1 ? 250 : 400);
    }

    private static PdfDocument LongAccountLedger(OrganisationEdition e)
    {
        const int postingsPerMonth = 196;
        var firstMonth = new DateOnly(2024, 2, 1);
        var months = e.Number == 1 ? 20 : 32;
        var ledgerDate = firstMonth.AddMonths(months).AddDays(-1);
        var customers = new LedgerAmounts[LongLedgerCustomers.Length];
        var kinds = new (string Label, int Count, LedgerAmounts Amounts)[]
        {
            ("Invoice", 0, default), ("Credit", 0, default), ("Verification", 0, default)
        };
        var rows = new List<string[]>(months * (postingsPerMonth + 1));
        var right = PdfColumn.Fixed(66) with { Alignment = PdfTextAlignment.Right };
        for (var month = 0; month < months; month++)
        {
            var first = firstMonth.AddMonths(month);
            var days = DateTime.DaysInMonth(first.Year, first.Month);
            var subtotal = new LedgerAmounts();
            for (var posting = 0; posting < postingsPerMonth; posting++)
            {
                var reference = month * postingsPerMonth + posting + 1;
                var date = first.AddDays(posting * (days - 1) / (postingsPerMonth - 1));
                var customer = (reference - 1) % customers.Length;
                var kind = reference % 97 == 0 ? 2 : reference % 11 == 0 ? 1 : 0;
                var rate = kind == 2 || reference % 5 == 0 ? 0 : reference % 3 == 0 ? 5 : 20;
                var net = kind == 2 ? 0m : 19.125m + ((reference * 137 + e.Number * 53) % 87_500) * .01m;
                var signedNet = decimal.Round(kind == 1 ? -net : net, 2, MidpointRounding.AwayFromZero);
                var amount = new LedgerAmounts(signedNet, decimal.Round(signedNet * rate / 100m, 2, MidpointRounding.AwayFromZero));
                var entryType = kinds[kind].Label;
                var service = LongLedgerServices[(reference + e.Number) % LongLedgerServices.Length];

                customers[customer] = customers[customer].Add(amount);
                kinds[kind] = (entryType, kinds[kind].Count + 1, kinds[kind].Amounts.Add(amount));
                subtotal = subtotal.Add(amount);
                rows.Add([
                    $"TX-{e.Key}-{Label(reference, "00000")}", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    $"{LedgerCustomerKey(e, customer)} / {LongLedgerCustomers[customer].ShortName}\n{entryType} / {service}",
                    Label(rate, "0"), Money(amount.Net), Money(amount.Vat), Money(amount.Gross)
                ]);
            }

            rows.Add([
                $"SUB {first.ToString("yyyy-MM", CultureInfo.InvariantCulture)}", "", $"Monthly subtotal / {postingsPerMonth} postings", "",
                Money(subtotal.Net), Money(subtotal.Vat), Money(subtotal.Gross)
            ]);
        }

        var closingRows = new List<string[]>(customers.Length + 1);
        var opening = 0m;
        var total = new LedgerAmounts();
        for (var customer = 0; customer < customers.Length; customer++)
        {
            var balance = 375m + (customer + 1) * 125.25m + e.Number * 2.5m;
            var amount = customers[customer];
            opening += balance;
            total = total.Add(amount);
            closingRows.Add([
                $"{LedgerCustomerKey(e, customer)}\n{LongLedgerCustomers[customer].LegalName}",
                Money(balance), Money(amount.Net), Money(amount.Vat), Money(amount.Gross), Money(balance + amount.Gross)
            ]);
        }

        var closing = opening + total.Gross;
        closingRows.Add(["Portfolio total", Money(opening), Money(total.Net), Money(total.Vat), Money(total.Gross), Money(closing)]);
        var kindRows = kinds.Select(kind => new[]
        {
            kind.Label, Label(kind.Count, "0"), Money(kind.Amounts.Net), Money(kind.Amounts.Vat), Money(kind.Amounts.Gross)
        });
        var difference = closing - (opening + kinds[0].Amounts.Gross + kinds[1].Amounts.Gross);
        var title = "Customer account posting ledger";
        return Document(title, BookFlow(Size(A5.Height.Points, A5.Width.Points), $"Account ledger / {e.Key}", [
            Heading("long-ledger-title", title),
            Text("long-ledger-period", FormattableString.Invariant(
                $"Portfolio {e.Key} / {e.Firm("Account Services")} / Statement {firstMonth:yyyy-MM-dd} to {ledgerDate:yyyy-MM-dd}")),
            Text("long-ledger-policy",
                "Six synthetic commercial accounts share this EUR posting ledger. Amounts are rounded to cents per posting, with ties away from zero. VAT is calculated on the displayed net amount. Credits reduce the balance. Verification entries carry zero value."),
            new PdfLink("long-ledger-open-close", "Open the closing reconciliation", "long-ledger-closing"),
            Rows("long-ledger-postings", ["Posting ref", "Posted date", "Customer and service", "VAT %", "Net EUR", "VAT EUR", "Gross EUR"], rows,
                PdfColumn.Fixed(79), PdfColumn.Fixed(65), PdfColumn.Weight(),
                PdfColumn.Fixed(37) with { Alignment = PdfTextAlignment.Right }, right, right, right),
            new PdfPageBreak("long-ledger-closing-break"),
            Heading("long-ledger-closing", "Closing reconciliation", 2),
            Rows("long-ledger-customers", ["Customer account", "Opening EUR", "Net EUR", "VAT EUR", "Gross EUR", "Closing EUR"], closingRows,
                PdfColumn.Weight(), right, right, right, right, right),
            new PdfPageBreak("long-ledger-posting-types-break"),
            Heading("long-ledger-posting-types", "Reconciliation by posting type", 2),
            Rows("long-ledger-kinds", ["Posting type", "Entries", "Net EUR", "VAT EUR", "Gross EUR"], kindRows,
                PdfColumn.Weight(), PdfColumn.Fixed(56) with { Alignment = PdfTextAlignment.Right }, right, right, right),
            Text("long-ledger-proof",
                $"Opening EUR {Money(opening)} + invoice gross EUR {Money(kinds[0].Amounts.Gross)} + signed credit gross EUR {Money(kinds[1].Amounts.Gross)} = closing EUR {Money(closing)}. Reconciliation difference EUR {Money(difference)}."),
            new PdfLink("long-ledger-return", "Return to the ledger opening", "long-ledger-title")
        ], margin: 26));
    }

    private static string LedgerCustomerKey(OrganisationEdition e, int customer) => $"AC-{e.Key}-{Label(customer + 1)}";
}
