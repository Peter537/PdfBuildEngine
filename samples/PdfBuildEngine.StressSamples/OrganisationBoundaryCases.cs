using System.Collections.Immutable;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static IEnumerable<StressCase> CreateOrganisationBoundaryCases(OrganisationEdition e)
    {
        yield return OrganisationCase("followup-access-record", "Narrow agency record with accented names, nonbreaking text, and language runs.",
            e, OrganisationAccessRecord(e));
        yield return OrganisationCase("followup-exhibit-ring", "Mixed-size exhibits with unique page labels and a chain of forward and return links.",
            e, OrganisationExhibitRing(e), 4, verifyArchive: e.Profile == 7);
        yield return OrganisationCase("followup-financial-cutoff", "Reconciled signed accruals across leap day and consecutive month ends.",
            e, OrganisationFinancialCutoff(e));
        yield return OrganisationCase("followup-kiosk-card", "Tiny fixed client card with icon geometry and tightly spaced descenders.",
            e, OrganisationKioskCard(e));
        var ledgerPages = e.Region == 5 && e.Profile == 7 ? 111 : 10 + e.Profile;
        yield return OrganisationCase("followup-ledger-boundary", "Agency index with linked folios at two and three digits.",
            e, OrganisationLedgerBoundary(e, ledgerPages), ledgerPages);
        yield return OrganisationCase("followup-route-overlay", "Reflected and sheared route drawings with a local clip and dashed curves.",
            e, OrganisationRouteOverlay(e));
        yield return OrganisationCase("followup-signed-variance", "Alternating line and bar charts for signed, tiny and zero amounts.",
            e, OrganisationSignedVariance(e));
        yield return OrganisationBoundChart(e);
    }

    private static PdfDocument OrganisationAccessRecord(OrganisationEdition e)
    {
        var language = e.Region % 2 == 0 ? "fr-CA" : "da-DK";
        var foreign = language == "fr-CA" ? "Dernière entrée : dossier révisé et prêt." : "Seneste indførsel: sagen er gennemgået.";
        var body = new List<PdfBlock>
        {
            Heading("access-record", $"Access record {e.Key}"),
            new PdfLink("open-outcome", "Read the final disposition", "outcome")
        };
        for (var i = 1; i <= 3 + e.Profile; i++)
        {
            body.Add(Heading($"session-{i}", $"Session AR-{e.Key}-{Label(i)}", 2));
            body.Add(new PdfParagraph($"entry-{i}", [
                new("Fictional contact: Zoë Åberg. Reference CS\u00A0"), new(e.Key),
                new(". Reviewed in the service window.\r"), new("\n" + foreign, language),
                new("\nRequest category: identity spelling and access preferences.")
            ]));
        }
        body.Add(Heading("outcome", "Final access disposition", 2));
        body.Add(Text("outcome-detail", "The corrected display label and language preference are approved for this test account."));
        return Document("Language access and identity record", BookFlow(Size(294 + e.Region * 11, 391), e.RegionName, body, 24));
    }

    private static PdfDocument OrganisationExhibitRing(OrganisationEdition e)
    {
        var count = 3 + e.Profile;
        var cover = BookFlow(A5, e.RegionName, new PdfBlock[]
        {
            Heading("exhibit-cover", $"Evidence exhibits {e.Key}"),
            Text("exhibit-guide", "Follow the exhibit links in order or return to this index from any exhibit.")
        }.Concat(Enumerable.Range(1, count).Select(i =>
            new PdfLink($"jump-{i}", $"Open exhibit XE-{e.Key}-{Label(i)}", $"exhibit-{i}"))), 29) with { Label = "Exhibit index" };
        var leaves = Enumerable.Range(1, count).Select(i =>
        {
            var width = 298 + (i % 3) * 46;
            var height = 222 + (i % 2) * 72;
            var code = $"XE-{e.Key}-{Label(i)}";
            return Sheet(Size(width, height),
                Band($"band-{i}", 0, 0, width, 9, Teal),
                TicketTitle($"exhibit-{i}", $"Inventory exhibit {code}", 22, 24, width - 44, 16),
                At(Text($"caption-{i}", $"Synthetic location: aisle {i}.\nVerified count: {e.Number * 5 + i * 3}."), 22, 75, width - 44, 44),
                At(new PdfLink($"next-{i}", i < count ? $"Continue to exhibit XE-{e.Key}-{Label(i + 1)}" : "Continue to the exhibit index",
                    i < count ? $"exhibit-{i + 1}" : "exhibit-cover"), 22, 134, width - 44, 23),
                At(new PdfLink($"return-{i}", "Return to the exhibit index", "exhibit-cover"), 22, 164, width - 44, 23))
                with { Label = code };
        });
        return Document("Chain of inventory exhibits", [cover, .. leaves]);
    }

    private static PdfDocument OrganisationFinancialCutoff(OrganisationEdition e)
    {
        var firstDay = new DateOnly(2028, 2, 9 + e.Region);
        var count = 52 + e.Profile * 9;
        var entries = Enumerable.Range(0, count).Select(index =>
        {
            var value = index % 7 == 0 ? 0 : (e.Number + index * 2) * 1.125m;
            return (Date: firstDay.AddDays(index), Value: decimal.Round(index % 3 == 0 ? -value : value, 2));
        }).ToArray();
        var rows = entries.Select((entry, i) => new[] { $"FC-{e.Key}-{Label(i + 1, "000")}",
            FormattableString.Invariant($"{entry.Date:yyyy-MM-dd}"), Money(entry.Value) });
        return Document("Financial cutoff reconciliation", BookFlow(Size(409 + e.Region * 12, 450), e.RegionName, [
            Heading("cutoff-heading", $"Financial cutoff register {e.Key}"),
            Text("cutoff-rule", "Amounts are rounded per entry. A negative value reverses an accrual."),
            Rows("cutoff-table", ["Accrual reference", "Posting date", "EUR"], rows,
                PdfColumn.Weight(1.4), PdfColumn.Weight(), PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right }),
            Text("cutoff-total", $"Reconciled total EUR {Money(entries.Sum(entry => entry.Value))}.")
        ], 25));
    }

    private static PdfDocument OrganisationKioskCard(OrganisationEdition e)
    {
        var width = 173 + e.Region * 7;
        var height = 129 + e.Profile * 2;
        var icon = new PdfVectorPath([PdfVectorStep.Move(2, 7), PdfVectorStep.Line(8, 13), PdfVectorStep.Line(19, 2)],
            Stroke: Teal, StrokeWidth: 2);
        return Document("Client collection kiosk card", Sheet(Size(width, height),
            Band("kiosk-band", 0, 0, width, 7, Amber),
            TicketTitle("kiosk-title", $"Collection {e.Key}", 10, 13, width - 20, 13),
            At(new PdfFigure("kiosk-mark", icon, "A check mark indicates the collection time is assigned."), 10, 42, 23, 21),
            At(Text("kiosk-client", "Pickup ready.\nBring your group pass.") with
                { Style = new PdfStyle { FontSize = 9.5, LineSpacing = 1.08 } }, 41, 42, width - 51, 36),
            At(Text("kiosk-slot", $"Group {e.Region + 1}. Slot {Label(e.Profile + 1)}.") with { Style = Small }, 10, 94, width - 20, 20))
            with { Label = $"K-{e.Key}" });
    }

    private static PdfDocument OrganisationLedgerBoundary(OrganisationEdition e, int count)
    {
        var blocks = new List<PdfBlock>
        {
            Heading("ledger-index", $"Agency case index {e.Key}"),
            new PdfLink("open-final", $"Open case page {count}", $"ledger-{count}")
        };
        for (var i = 2; i <= count; i++)
        {
            blocks.Add(new PdfPageBreak($"ledger-break-{i}"));
            blocks.Add(Heading($"ledger-{i}", $"Case LE-{e.Key}-{Label(i, "000")}"));
            blocks.Add(Text($"ledger-record-{i}", $"Record class {1 + (i + e.Region) % 4}. Decision batch {e.Profile + 1}."));
            if (i == count)
                blocks.Add(new PdfLink("ledger-return", "Return to the case index", "ledger-index"));
        }
        return Document("Agency decision archive", BookFlow(Size(299 + e.Region * 11, 221), e.RegionName, blocks, 23));
    }

    private static PdfDocument OrganisationRouteOverlay(OrganisationEdition e)
    {
        const double width = 447;
        var route = new PdfVectorPath([
            PdfVectorStep.Move(12 + e.Profile, 52), PdfVectorStep.Cubic(23, 129, 133, -5, 209, 65),
            PdfVectorStep.Line(273, 80), PdfVectorStep.Cubic(289, 130, 321, 143, 344, 93)],
            Stroke: Blue, StrokeWidth: 5, Dashes: [12, 4],
            Transform: e.Region % 2 == 0
                ? new PdfTransform(1, .02, .13, 1, 20, 18)
                : new PdfTransform(-1, .02, .13, 1, 378, 18),
            Clip: new PdfBox(24 + e.Profile, 24, 324, 106));
        return Document("Service district route overlay", Sheet(Size(width, 313),
            TicketTitle("overlay-title", $"Service route diagram {e.Key}", 26, 24, 395, 20),
            Band("overlay-backdrop", 26, 95, 395, 142, Pale),
            At(new PdfFigure("overlay-route", route, "A dashed line marks the fictional boundary service route."),
                26, 81, 395, 174),
            At(Text("overlay-caption", $"Synthetic servicing corridor for {e.RegionName}. The diagram shows the route inside the service window."),
                26, 267, 395, 32)));
    }

    private static PdfDocument OrganisationSignedVariance(OrganisationEdition e)
    {
        var zero = e.Profile == 0;
        var unit = e.Region % 2 == 0 ? .000001m : .01m;
        double[] values = zero ? [0, 0, 0, 0] : [(double)(unit * (e.Profile + 1)), (double)(-3 * unit), 0, (double)(2 * unit)];
        var chart = new PdfChart("variance-chart", e.Region % 2 == 0 ? PdfChartKind.Line : PdfChartKind.Bar,
            "Signed service variance", "Measured variance in four periods compared with the baseline.",
            ["W1", "W2", "W3", "W4"], [new("Variance", [.. values])],
            Culture: e.Region % 2 == 0 ? "en-GB" : "da-DK", AxisMinimum: zero && e.Region % 2 == 0 ? 0 : null,
            AxisMaximum: zero && e.Region % 2 != 0 ? 0 : null);
        return Document("Signed service variance", BookFlow(Size(486, 549), e.RegionName, [
            Heading("variance-heading", $"Service variance report {e.Key}"), chart,
            Text("variance-note", "Each period is checked against the same signed baseline.")
        ], 28));
    }

    private static StressCase OrganisationBoundChart(OrganisationEdition e)
    {
        var culture = e.Region % 2 == 0 ? "en-GB" : "da-DK";
        var points = Enumerable.Range(1, 3 + e.Profile).Select(i =>
            ImmutableDictionary<string, PdfTemplateValue>.Empty
                .Add("period", new PdfTemplateText($"W{Label(i)}"))
                .Add("requests", new PdfTemplateNumber((i * (e.Number + 1)) % 27))
                .Add("closed", new PdfTemplateNumber((i * (e.Number + 1)) % 27 * 2 / 3))).ToImmutableArray();
        var document = Document($"Client operations chart / Edition {e.Key}", BookFlow(Size(565, 550), e.RegionName, [
            Heading("queue-title", "Client operations chart"),
            Text("queue-summary", "Client reference"),
            new PdfChart("queue-chart", PdfChartKind.Bar, "Client operations by period",
                "Incoming requests and closures for each synthetic reporting period.",
                ["Initial"], [new("Requests", [0]), new("Closed", [0])], Culture: culture),
            Text("queue-end", "The chart and the attached source table use the same weekly counts.")
        ], 26));
        var schema = ImmutableDictionary<string, PdfTemplateType>.Empty.Add("period", PdfTemplateType.Text)
            .Add("requests", PdfTemplateType.Decimal).Add("closed", PdfTemplateType.Decimal);
        var template = new PdfTemplate(document, [
            new("client", PdfTemplateType.Text), new("points", PdfTemplateType.Rows, Fields: schema)
        ], [new PdfBindText("queue-summary", "client", Prefix: "Client: "),
            new PdfBindChart("queue-chart", "points", "period", ["requests", "closed"])], culture);
        var data = new PdfTemplateData(ImmutableDictionary<string, PdfTemplateValue>.Empty
            .Add("client", new PdfTemplateText($"Synthetic service queue CQ-{e.Key} / {e.RegionName}"))
            .Add("points", new PdfTemplateRows(points)));
        return new StressCase($"org-followup-client-chart-{e.Key}",
            "A reusable template binds varied week labels and two independent numeric fields to charts and source tables.",
            document, Template: template, Data: data);
    }
}
