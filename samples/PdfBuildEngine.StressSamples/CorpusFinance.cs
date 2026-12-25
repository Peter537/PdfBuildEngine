using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static PdfDocument RefundReceipt()
    {
        var labels = new[] { "Field notebook", "Map sleeve", "Map sleeve return", "Ink refill", "Compass case",
            "Voucher applied", "Sticker set", "Service adjustment" };
        var costs = new[] { 12.75m, 4.50m, -4.50m, 7.99m, 9.99m, -2.00m, 2.25m, 1.90m };
        return Document("Return receipt R-058", Sheet(MetricSize(58, 160),
            Band("receipt-top", 9, 9, 146, 6, Teal),
            TicketTitle("receipt", "Return receipt", 9, 22, 146),
            At(Text("receipt-ref", "RETURN R-058\nSynthetic counter 04") with { Style = Compact }, 9, 49, 145, 27),
            Divider("receipt-divider", 9, 80, 146, dashed: true),
            At(Rows("receipt-items", ["Item", "EUR"], labels.Zip(costs, (label, cost) => new[] { label, Money(cost) }),
                PdfColumn.Fixed(101), PdfColumn.Weight()), 9, 91, 146, 180),
            Divider("receipt-total-rule", 9, 279, 146),
            At(Text("receipt-total-label", "Balance due"), 9, 293, 78, 23),
            At(Text("receipt-total", Money(costs.Sum()) + "\u00A0€") with { Style = Amount }, 89, 292, 66, 24),
            At(Text("receipt-footer", "Retain for your records.\nReceipt end R-058.") with { Style = Compact }, 9, 350, 146, 30)
        ));
    }

    private static PdfDocument CreditNote()
    {
        var rates = new[] { 25m, 12m, 0m };
        var net = new[] { -320m, 45m, -10m };
        var tax = net.Zip(rates, (amount, rate) => amount * rate / 100).ToArray();
        var descriptions = new[] { "Returned display cabinets", "Replacement hinges", "Non-taxable delivery adjustment" };
        var numericColumn = PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right };
        var items = Rows("credit-lines", ["Adjustment", "Net", "VAT rate", "VAT", "Gross"],
            descriptions.Select((title, i) =>
                new[] { title, Money(net[i]), rates[i].ToString(System.Globalization.CultureInfo.InvariantCulture) + "%",
                    Money(tax[i]), Money(net[i] + tax[i]) }),
            PdfColumn.Weight(2.5), numericColumn, numericColumn, numericColumn, numericColumn);
        return Document("VAT credit note CN-204", Sheet(PdfPageSize.A4,
            Band("credit-bg", 32, 29, 531, 88, Pale),
            TicketTitle("credit", "Credit note CN-204", 49, 48, 470, 25),
            At(Text("credit-date", "Issued 18 September 2025"), 50, 89, 300, 20),
            At(Text("credit-address", "Sample customer\nFictional procurement department\nSynthetic project 204"), 50, 151, 262, 58),
            At(Text("credit-reference", "Original invoice IN-032\nCurrency EUR\nReason: partial return") with { Style = Amount },
                304, 151, 238, 58),
            At(items, 49, 243, 493, 151),
            Divider("credit-rule", 49, 399, 493),
            At(Text("credit-subtotals", $"Net {Money(net.Sum())}\nVAT {Money(tax.Sum())}\nTotal credit {Money(net.Sum() + tax.Sum())}")
                with { Style = Amount }, 274, 421, 268, 73),
            At(Text("credit-terms", "The credit applies to the next statement. No payment is requested."), 49, 549, 475, 36)));
    }

    private static PdfDocument Remittance()
    {
        return Document("Remittance advice RA-105", Sheet(A5,
            TicketTitle("remit", "Remittance advice", 33, 42, 340, 22),
            At(Text("remit-id", "Payer copy RA-105"), 34, 90, 330, 26),
            At(Rows("remit-table", ["Allocation", "Applied", "Discount", "Payment"], [
                ["INV-012", "50.00", "5.50", "44.50"], ["INV-014 (partial)", "17.00", "0.00", "17.00"],
                ["Total", "67.00", "5.50", "61.50"]], PdfColumn.Weight(1.8), PdfColumn.Weight(),
                PdfColumn.Weight(), PdfColumn.Weight()), 34, 135, 350, 120),
            At(Text("remit-check", "INV-014 retains a balance of 23.00 EUR."), 34, 291, 347, 28),
            Divider("tear-line", 24, 360, 370, dashed: true),
            Band("slip-bg", 24, 393, 370, 139, Warm),
            At(Heading("remit-slip", "Detach and retain", 2), 34, 409, 342, 28),
            At(Text("remit-copy", "Payer copy RA-105\nPayment received 61.50 EUR"), 34, 453, 342, 46)));
    }

    private static PdfDocument UtilityBill()
    {
        var chart = new PdfChart("utility-chart", PdfChartKind.Bar, "Meter use by period",
            "Use was highest in January and decreased in each later period.", ["Jan", "Feb", "Mar", "Apr"],
            [new("Electricity", [410, 350, 290, 220])], "kWh", AxisMinimum: 0, AxisMaximum: 500)
        { Style = Small };
        return Document("Utility statement U-054",
            Sheet(PdfPageSize.A4,
                Band("utility-bg", 35, 38, 525, 76, Pale),
                TicketTitle("utility-title", "Utility statement", 47, 55, 440, 24),
                At(Text("utility-amount", "Statement U-054\nBalance EUR 87.40") with { Style = Amount }, 310, 124, 245, 42),
                At(chart, 47, 196, 495, 490),
                At(new PdfLink("utility-next", "Read the itemized charges", "utility-charges"), 47, 716, 450, 26)),
            Sheet(PdfPageSize.A4,
                At(Heading("utility-charges", "Itemized charges", 2), 49, 41, 496, 35),
                At(Rows("utility-lines", ["Service", "Usage", "Unit", "Charge"], [
                    ["Electricity", "220", "kWh", "66.00"], ["Water", "4", "m³", "12.40"],
                    ["Service", "1", "month", "9.00"], ["Total", "", "", "87.40"]]), 49, 104, 496, 180),
                At(new PdfLink("utility-return", "Return to the summary", "utility-title"), 49, 321, 485, 26)));
    }

    private static PdfDocument TrialBalance()
    {
        var headers = new[] { "Account", "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };
        var values = Enumerable.Range(1, 27).Select(account => Enumerable.Range(1, 12)
            .Select(month => (account % 4 == 0 ? -1 : 1) * (account * 113 + month * 83.17m)).ToArray()).ToArray();
        var data = values.Select((periods, index) => new[] { "TB-" + Label(index + 1, "000") }
            .Concat(periods.Select(Money)).ToArray()).ToList();
        data.Add(["Clearing account", .. Enumerable.Range(0, 12).Select(month => Money(-values.Sum(account => account[month])))]);
        return Document("Landscape trial balance", Sheet(A3Wide,
            TicketTitle("trial-title", "Trial balance across twelve periods", 54, 42, 1050, 28),
            At(Text("trial-note", "Amounts in EUR. Debits are positive. Credits carry a minus sign. Each month balances to zero."),
                54, 97, 1050, 25),
            At(Rows("trial-grid", headers, data) with { Style = TableInk with { Alignment = PdfTextAlignment.Right } },
                54, 141, 1080, 640)));
    }

    private static PdfDocument AuditRegister()
    {
        var rows = Enumerable.Range(1, 450).Select(i => new[]
        {
            "AUD-" + Label(i, "0000"), "Unit " + Label(1 + i % 17), i % 8 == 0 ? "Escalated" : "Verified",
            i % 33 == 0 ? "Reviewed sample\nReconciled register\nFiled exception"
                : i % 11 == 0 ? "Reviewed sample\nReconciled register" : "Complete"
        });
        return Document("Controls audit register", BookFlow(PdfPageSize.A4, "Audit register",
            [Heading("audit-title", "Controls audit register"),
                Rows("audit-records", ["Record", "Cost unit", "Status", "Note"], rows,
                    PdfColumn.Fixed(110), PdfColumn.Fixed(85), PdfColumn.Fixed(90), PdfColumn.Weight()),
                Text("audit-end", "Register closes after AUD-0450.")]));
    }

    private static PdfDocument StatementBatch()
    {
        var pages = new List<PdfPage>();
        for (var i = 1; i <= 100; i++)
        {
            var sequence = "STMT-" + Label(i, "000");
            var balance = 200m + i;
            pages.Add(BookFlow(PdfPageSize.Letter, "Statement batch", [
                Heading($"statement-{i}", sequence),
                Text($"statement-subtitle-{i}", $"Synthetic monthly account {Label(i, "000")}. Currency EUR."),
                Rows($"statement-lines-{i}", ["Entry", "Movement", "Balance"], [
                ["Opening", "0.00", Money(balance)], ["Credit", "25.10", Money(balance + 25.10m)],
                ["Charge", "−4.05", Money(balance + 21.05m)]]),
                Text($"statement-close-{i}", $"Close of account {sequence}.")]) with { Label = sequence });
        }
        return Document("100 monthly statements", [.. pages]);
    }

    private static PdfDocument AnnualReport()
    {
        var chapters = new[] { "Operating income", "Capital expenditure", "Energy use", "Operating margin", "Net assets", "Five-year summary" };
        var pages = new List<PdfPage>
        {
            Sheet(PdfPageSize.A4, Band("annual-cover", 36, 41, 522, 216, Pale),
                TicketTitle("annual", "Annual report 2025", 54, 77, 452, 32),
                At(Text("annual-issuer", "North Pier Cooperative\nSynthetic reporting period 2025"), 55, 158, 452, 49),
                At(new PdfLink("annual-jump", "Go to the five-year summary", "annual-section-5"), 55, 305, 452, 35))
        };
        for (var i = 0; i < chapters.Length; i++)
        {
            var summary = i == 5;
            var title = summary ? "Five-year operating income" : chapters[i];
            var metric = summary ? 0 : i;
            var values = Enumerable.Range(0, 5).Select(period => 21d + 3 * metric - 6 * (period % 2) + 4 * period).ToArray();
            var chart = new PdfChart($"annual-chart-{i}", i % 2 == 0 ? PdfChartKind.Line : PdfChartKind.Bar, title,
                $"The highest recorded value for {title.ToLowerInvariant()} is in 2025.",
                ["2021", "2022", "2023", "2024", "2025"], [new(summary ? "Operating income" : "Actual", [.. values])],
                i == 2 ? "MWh" : i == 3 ? "%" : "EUR '000") { Style = Small };
            var width = summary ? 752 : 490;
            pages.Add(Sheet(summary ? PdfPageSize.A4.Rotate() : PdfPageSize.A4,
                At(Heading($"annual-section-{i}", title, 2), 42, 42, width, 33),
                At(chart, 42, 97, width, 385),
                At(Text($"annual-note-{i}", $"The data above are synthetic. Schedule FIN-{i + 1}."), 42, 503, width, 38)));
        }
        return Document("North Pier Cooperative annual report", [.. pages]);
    }

    private static PdfDocument InsurancePolicy()
    {
        var introduction = new List<PdfBlock> { Heading("policy-title", "Property policy declaration") };
        var continuation = new List<PdfBlock>();
        for (var i = 1; i <= 54; i++)
            (i <= 20 ? introduction : continuation).Add(Text($"policy-condition-{i}", $"Condition {Label(i)}. Report a material change to the insured premises before the next renewal. "
                + "Keep service records, an inventory and dated inspection notes. The schedule lists limits by coverage section."));
        continuation.Add(Heading("policy-end", "Endorsement schedule", 2));
        continuation.Add(Rows("policy-limits", ["Coverage", "Limit (EUR)"], [
            ["Building", "250,000.00"], ["Equipment", "75,000.00"], ["Stock", "25,000.00"], ["Total", "350,000.00"]]));
        continuation.Add(Text("policy-final", "END-054. The deductible is 2,500 EUR per covered event."));
        var page = new PdfPage(Legal, [
            Band("policy-side", 33, 69, 139, 257, Dust),
            At(Text("policy-scope", "POLICY AP-054\n\nFictional property\nCoverage 350,000 EUR\nDeductible 2,500 EUR"),
                43, 88, 117, 130),
            At(new PdfLink("policy-end-link", "See endorsement", "policy-end"), 43, 253, 117, 40)],
            ReadingOrder: ["policy-title", "policy-scope", "policy-end-link", .. introduction.Skip(1).Select(block => block.Id)],
            Flow: new PdfPageFlow([.. introduction], new PdfInsets(35, 38, 38, 189), "Property policy", "{page} of {pages}"));
        return Document("Fictional property policy", page, BookFlow(Legal, "Property policy", continuation));
    }
}
