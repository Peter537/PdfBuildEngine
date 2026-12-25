using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    internal static IEnumerable<StressCase> CreateCompanyClientAdditions()
    {
        for (var region = 0; region < CompanyRegions.Length; region++)
        for (var cycle = 0; cycle < CompanyCycles.Length; cycle++)
        {
            var edition = new CompanyEdition(region, cycle);
            yield return CompanyCase("export-quote", "A fixed-price quote converts each EUR line at a named rate and totals both currencies.",
                edition, CompanyExportQuote(edition));
            yield return CompanyCase("sla-statement", "Four weeks with no outages exercise zero values at one explicit chart limit.",
                edition, CompanySlaStatement(edition));
            yield return CompanyCase("return-kit", "Return instructions link to a separate shipping label for each carton and back.",
                edition, CompanyReturnKit(edition), minimumPages: 2 + cycle);
            yield return CompanyCase("usage-reconciliation", "A cumulative meter rolls forward daily, separating retry traffic from billable requests.",
                edition, CompanyUsageReconciliation(edition), minimumPages: cycle >= 2 ? 2 : 1);
        }
    }

    private static PdfDocument CompanyExportQuote(CompanyEdition e)
    {
        string[] currencies = ["USD", "GBP", "DKK", "CHF"];
        decimal[] rates = [1.0810m, .8720m, 7.4630m, .9510m];
        string[] items = ["Counter display", "Shelf insert", "Aisle sign", "Floor stand"];
        decimal[] unitPrices = [126.75m, 18.90m, 32.45m, 84.10m];
        var currency = currencies[e.Region];
        var rate = rates[e.Region] + e.Cycle * .0025m;
        var rows = new List<string[]>();
        var eurTotal = 0m;
        var localTotal = 0m;
        for (var i = 0; i < items.Length; i++)
        {
            var quantity = 1 + ((e.Number + i * 2) % 8);
            var euros = quantity * unitPrices[i];
            var local = decimal.Round(euros * rate, 2, MidpointRounding.AwayFromZero);
            eurTotal += euros;
            localTotal += local;
            rows.Add([items[i], quantity.ToString(CultureInfo.InvariantCulture), Money(unitPrices[i]), Money(euros), Money(local)]);
        }

        var reference = $"QX-{e.Key}";
        var numeric = PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right };
        var issue = new DateOnly(2026, 1 + e.Cycle * 3, 5 + e.Region);
        var dateFormat = CultureInfo.InvariantCulture;
        var page = Sheet(Size(610 + e.Region * 18, 405),
            Band("quote-band", 0, 0, 10, 405, Teal),
            TicketTitle("quote-title", "Export supply quotation", 30, 23, 530, 21),
            At(Text("quote-issuer", $"{e.Firm("Display Works")} / Prepared for Alder Stores / {reference}"), 30, 65, 543, 24),
            At(Text("quote-dates", $"Issued {issue.ToString("dd MMM yyyy", dateFormat)}   /   Valid through {issue.AddDays(30).ToString("dd MMM yyyy", dateFormat)}"),
                30, 94, 543, 24),
            At(Rows("quote-lines", ["Equipment", "Qty", "Unit EUR", "Line EUR", "Line " + currency], rows,
                PdfColumn.Weight(2), numeric, numeric, numeric, numeric), 30, 129, 548, 119),
            Divider("quote-rule", 30, 249, 548),
            At(Text("quote-rate", FormattableString.Invariant($"Quote rate: EUR 1 = {currency} {rate:F4}. Each line is rounded to two decimals.")),
                30, 263, 548, 34),
            At(Text("quote-totals", $"Goods total EUR {Money(eurTotal)}\nOffer total {currency} {Money(localTotal)}") with { Style = Amount },
                30, 306, 548, 47),
            At(Text("quote-accept", $"To accept, quote {reference} on a purchase order in {currency}. Freight and taxes are excluded.") with { Style = Small },
                30, 363, 548, 29));
        return Document($"Export quotation {reference}", page with { Label = reference });
    }

    private static PdfDocument CompanySlaStatement(CompanyEdition e)
    {
        var start = new DateOnly(2026, 1 + e.Cycle * 3, 1 + e.Region);
        var countIncidents = e.Cycle % 2 == 0;
        var chart = new PdfChart("weekly-sla", countIncidents ? PdfChartKind.Bar : PdfChartKind.Line,
            countIncidents ? "Qualifying incidents" : "Downtime impact on availability",
            countIncidents ? "All four weeks had zero qualifying incidents." : "Downtime changed weekly availability by zero percentage points in all four weeks.",
            ["Week 1", "Week 2", "Week 3", "Week 4"], [new(countIncidents ? "Incidents" : "Signed change", [0, 0, 0, 0])],
            countIncidents ? "count" : "percentage points", AxisMinimum: countIncidents ? 0 : null,
            AxisMaximum: countIncidents ? null : 0, FlowHeight: 175);
        var period = $"{start.ToString("dd MMM", CultureInfo.InvariantCulture)} through {start.AddDays(27).ToString("dd MMM yyyy", CultureInfo.InvariantCulture)}";
        return CompanyFlow("Service availability statement", e.Firm("Managed Hosting"), e, Size(490 + 12 * e.Region, 555), [
            Text("sla-period", $"Agreement SLA-{e.Key} / {period}. Monitoring covered all 40,320 minutes."),
            chart,
            Text("sla-result", "Availability achieved 100.00%. Contract minimum 99.90%. Service credit EUR 0.00."),
            Text("sla-method", "Downtime is recorded as a negative change from 100% availability. Scheduled maintenance is excluded. This period had no scheduled maintenance.")
        ]);
    }

    private static PdfDocument CompanyReturnKit(CompanyEdition e)
    {
        string[] goods = ["Sample case", "Display cradle", "Cable set", "Transit cover"];
        var reference = $"RTN-{e.Key}";
        var count = 1 + e.Cycle;
        var instructions = new List<PdfBlock>
        {
            Heading("packing", "Packing your return"),
            Text("authorization", $"{e.Firm("Trade Lending")} / Return {reference} / {count} carton(s)"),
            new PdfList("steps", [new("1", "Pack each item in its own carton.\nReuse the original cushioning."),
                new("2", "Remove old routing labels.\nAttach the matching label to the top of each carton."),
                new("3", "Keep the carrier receipt.\nWait for delivery confirmation from the returns desk.")], PdfListNumbering.Decimal),
            Heading("cartons", "Carton labels", 2)
        };
        var labels = new List<PdfPage>();
        for (var i = 0; i < count; i++)
        {
            var carton = $"{reference}-{Label(i + 1)}";
            var destination = $"shipping-{i}";
            instructions.Add(new PdfLink($"open-{i}", $"{carton} / {goods[i]}", destination));
            labels.Add(Sheet(MetricSize(100, 150),
                Band($"stripe-{i}", 0, 0, 283, 16, Amber),
                TicketTitle(destination, $"{carton} Return label", 18, 28, 248, 16),
                At(Text($"reference-{i}", $"{carton}\nCarton {i + 1} of {count} / {goods[i]}"), 18, 78, 246, 50),
                Divider($"rule-{i}", 18, 143, 246),
                At(Text($"address-{i}", $"Deliver to\n{e.Firm("Trade Lending")}\nReturns receiving, Dock {e.Region + 1}\n18 Larkspur Yard\n{CompanyRegions[e.Region]} Industrial Park"),
                    18, 160, 246, 103),
                At(Text($"routing-{i}", $"Intake lane {Label(11 + e.Region + i)}\nReturn authority {reference}"), 18, 281, 246, 53),
                At(new PdfLink($"instructions-{i}", "Open packing instructions", "packing"), 18, 370, 245, 26)) with { Label = carton });
        }
        var front = BookFlow(A5, "Customer returns", instructions, 30) with { Label = "Packing" };
        return Document($"Return kit {reference}", [front, .. labels]);
    }

    private static PdfDocument CompanyUsageReconciliation(CompanyEdition e)
    {
        var rows = new List<string[]>();
        var opening = 9000 + e.Number * 125;
        var meter = opening;
        var excluded = 0;
        var days = 7 * (1 + e.Cycle);
        var start = new DateOnly(2026, 1 + 3 * e.Cycle, 1);
        for (var day = 0; day < days; day++)
        {
            var requests = 84 + (day * 17 + e.Number) % 63;
            var retries = day % 5 == 0 ? 0 : (day + e.Region) % 8;
            var next = meter + requests;
            rows.Add([start.AddDays(day).ToString("dd MMM", CultureInfo.InvariantCulture), Number(meter), Number(next), Number(retries), Number(requests - retries)]);
            meter = next;
            excluded += retries;
        }

        var numeric = PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right };
        return CompanyFlow("Request usage reconciliation", e.Firm("Metered Cloud"), e, Size(450 + e.Region * 17, 410), [
            Text("meter-reference", $"Usage statement UR-{e.Key}. Gateway {Label(e.Region + 1)} counted retries in the raw meter."),
            Rows("meter-readings", ["Day", "Opening", "Closing", "Retries", "Billable"], rows, PdfColumn.Weight(1.1), numeric, numeric, numeric, numeric),
            Heading("meter-close", "Billing reconciliation", 2),
            Text("meter-totals", $"Opening meter {Number(opening)}\nClosing meter {Number(meter)}\nGross requests {Number(meter - opening)}\nExcluded retries {Number(excluded)}\nBillable requests {Number(meter - opening - excluded)}"),
            Text("meter-policy", $"UR-{e.Key} closes after {days} days. Each request accepted after a retry is billed once.")
        ]);
    }
}
