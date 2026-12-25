using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static readonly string[] CompanyRegions = ["Northbank", "Meridian", "Lakeside", "Westport"];
    private static readonly string[] CompanyCycles = ["pilot", "standard", "quarter", "year"];

    private readonly record struct CompanyEdition(int Region, int Cycle)
    {
        internal int Number => Region * CompanyCycles.Length + Cycle + 1;
        internal string Key => Label(Number);
        internal string Firm(string business) => $"{CompanyRegions[Region]} {business}";
        internal string Scope => $"{CompanyCycles[Cycle]} edition {Key}";
    }

    internal static IEnumerable<StressCase> CreateCompanyCorpus()
    {
        for (var region = 0; region < CompanyRegions.Length; region++)
        for (var cycle = 0; cycle < CompanyCycles.Length; cycle++)
        {
            var edition = new CompanyEdition(region, cycle);
            yield return CompanyCase("sales-invoice", "Client invoice with extended amounts, line tax and a reconciled total.", edition, CompanyInvoice(edition));
            yield return CompanyCase("claims-evidence", "Client dispute packet with individually labeled evidence and return links.", edition, CompanyDispute(edition), 3);
            yield return CompanyCase("membership-pass", "Client entitlement pass with asymmetric two-sided bilingual instructions.", edition, CompanyPass(edition), 2);
            yield return CompanyCase("service-renewal", "Client renewal letter with allowance, threshold and signed adjustment.", edition, CompanyRenewal(edition));
            yield return CompanyCase("cold-chain", "Warehouse excursion and hold ledger with unique time-ordered batches.", edition, CompanyColdChain(edition));
            yield return CompanyCase("coverage-rota", "Internal landscape staff coverage matrix with early and late headcounts.", edition, CompanyRota(edition));
            yield return CompanyCase("batch-traveller", "Internal production sequence with explicit dispositions and multiline procedures.", edition, CompanyTraveller(edition));
            yield return CompanyCase("handover-packet", "Internal handover index, nested headings and tagged signoff items.", edition, CompanyHandover(edition), 2);
            yield return CompanyCase("replacement-fares", "Public operator fares, including a service after midnight and a mixed-size stop index.", edition, CompanyFares(edition), 2);
            yield return CompanyCase("site-closure", "Public closure notice with accessible route diagram and signed local clip.", edition, CompanyClosure(edition));
            yield return CompanyCase("service-metrics", "Public results with a trend line, source table and reference threshold.", edition, CompanyMetrics(edition));
            yield return CompanyCase("emissions-statement", "Public emissions statement with signed adjustments and a categorical bar chart.", edition, CompanyEmissions(edition));
            yield return CompanyCase("installation-docket", "Installer docket with source images, clipping and captioned vector detail.", edition, CompanyInstallation(edition), 2);
            yield return CompanyCase("asset-custody", "Compact custody labels with independently identifiable assets and right-aligned values.", edition, CompanyCustody(edition), 2);
            yield return CompanyCase("records-register", "Staff records register with explicit folios, including a three-digit transition.", edition, CompanyRegister(edition), 4);
            yield return CompanyCase("trade-catalogue", "Supplier catalogue with reused image assets, labelled leaves and archive replay.", edition, CompanyCatalogue(edition), 2,
                verifyArchive: edition.Cycle == 0);
        }
        foreach (var sample in CreateCompanyClientAdditions()
            .Concat(CreateCompanyOperationsAdditions())
            .Concat(CreateCompanyPublicAdditions())
            .Concat(CreateCompanySpecialAdditions()))
            yield return sample;
    }

    private static StressCase CompanyCase(string kind, string purpose, CompanyEdition edition, PdfDocument document,
        int minimumPages = 1, bool verifyArchive = false) =>
        new($"company-{kind}-{edition.Key}", purpose, document with { Title = $"{document.Title} / Edition {edition.Key}" },
            minimumPages, VerifyArchive: verifyArchive);

    private static PdfDocument CompanyFlow(string title, string company, CompanyEdition edition, PdfPageSize size,
        IEnumerable<PdfBlock> blocks, double margin = 30)
    {
        var opening = new PdfBlock[]
        {
            Heading("document-title", title),
            Text("edition", $"{company} / {edition.Scope}")
        };
        return Document(title, BookFlow(size, company, opening.Concat(blocks), margin));
    }

    private static PdfDocument CompanyInvoice(CompanyEdition e)
    {
        var net = 0m;
        var tax = 0m;
        var lines = new List<string[]>();
        for (var i = 1; i <= 7 + e.Cycle * 11 + e.Region; i++)
        {
            var quantity = 2 + (i + e.Number) % 11;
            var unit = 3.25m + i * .17m + e.Number * .11m;
            var extension = quantity * unit;
            var lineTax = decimal.Round(extension * (i % 4 == 0 ? 0 : .20m), 2);
            net += extension;
            tax += lineTax;
            lines.Add(["SL-" + Label(i, "000"), Label(quantity), Money(unit), Money(extension), Money(lineTax)]);
        }
        var value = PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right };
        return CompanyFlow("Trade sales invoice", e.Firm("Office Supply"), e, Size(388 + e.Region * 20, 470), [
            Rows("lines", ["Item", "Units", "Unit EUR", "Net EUR", "Tax EUR"], lines, PdfColumn.Fixed(68), value, value, value, value),
            Text("totals", $"Invoice totals EUR\nNet {Money(net)}\nTax {Money(tax)}\nPayable {Money(net + tax)}"),
            Text("terms", "Dispatch references must accompany each remittance.")
        ]);
    }

    private static PdfDocument CompanyDispute(CompanyEdition e)
    {
        var links = Enumerable.Range(1, 2 + e.Cycle).Select(i =>
            new PdfLink($"open-{i}", $"Review attachment AX-{Label(i)}", $"attachment-{i}"));
        var cover = BookFlow(A5, e.Firm("Customer Assurance"), new PdfBlock[]
        {
            Heading("case", "Dispute evidence index"),
            Text("claim", $"Case C{e.Key} concerns a delivery time recorded before the agreed window.")
        }.Concat(links));
        var evidence = Enumerable.Range(1, 2 + e.Cycle).Select(i =>
        {
            var label = "AX-" + Label(i);
            var size = i % 2 == 0 ? Landscape : A5;
            var width = size.Width.Points - 64;
            return Sheet(size, TicketTitle($"attachment-{i}", $"Attachment {label}", 32, 32, width, 20),
                At(Text($"record-{i}", $"Evidence {label} / Case C{e.Key}\nRecorded checkpoint {36 + i * 3 + e.Region}."),
                    32, 83, width, 57),
                At(new PdfLink($"return-{i}", "Return to the evidence index", "case"), 32, 165, width, 35)) with { Label = label };
        });
        return Document("Customer dispute evidence", [cover with { Label = "Index" }, .. evidence]);
    }

    private static PdfDocument CompanyPass(CompanyEdition e)
    {
        var width = 182 + e.Region * 13;
        var face = Sheet(Size(width, 119), Band("strip", 0, 0, width, 20, Pale),
            TicketTitle("front", "Member pass", 12, 27, width - 24, 14),
            At(Text("member", $"Member MP-{e.Key} / Level {1 + e.Cycle}") with { Style = Compact }, 12, 56, width - 24, 16),
            At(new PdfLink("help", "Read access terms", "terms") { Style = Compact }, 12, 81, width - 24, 17));
        var back = Sheet(Size(width, 143), TicketTitle("terms", "Access terms", 12, 12, width - 24, 13),
            At(new PdfParagraph("terms-text", [new("Keep this card at the desk.\n"), new("Vis kortet ved skranken.", "da-DK")])
                { Style = Compact }, 12, 38, width - 24, 37),
            At(new PdfLink("back", "Return to member pass", "front") { Style = Compact }, 12, 99, width - 24, 20));
        return Document($"{e.Firm("Fitness")} membership {e.Key}", face with { Label = "Pass" }, back with { Label = "Terms" });
    }

    private static PdfDocument CompanyRenewal(CompanyEdition e)
    {
        var allowance = 25 + e.Cycle * 20;
        var credit = (e.Region - 2) * 18.75m;
        var subtotal = (allowance * 13.5m) + credit;
        var clauses = new PdfList("clauses", [
            new("1", "Confirm the covered addresses.\nRemove locations that closed before renewal."),
            new("2", $"The annual plan includes {allowance} service hours."),
            new("3", "Order additional hours separately through the account desk.")
        ], PdfListNumbering.Decimal);
        return CompanyFlow("Renewal confirmation", e.Firm("Facilities"), e, Size(430 + e.Cycle * 20, 425), [
            Text("intro", "The following schedule applies to the upcoming service period."),
            clauses, Text("adjustment", $"Adjustment EUR {Money(credit)}\nEstimated subtotal EUR {Money(subtotal)}"),
            Text("signature", "Confirmed by the account operations team.")
        ]);
    }

    private static PdfDocument CompanyColdChain(CompanyEdition e)
    {
        const decimal minimum = 2m;
        const decimal maximum = 4m;
        var rows = Enumerable.Range(1, 14 + e.Cycle * 29 + e.Region * 5).Select(i =>
        {
            var reading = (e.Number, i) switch
            {
                (16, 3) => minimum,
                (16, 4) => maximum,
                _ => 1.5m + ((i * 3 + e.Number) % 11) * .35m
            };
            return new[] { "CC-" + Label(i, "000"), $"{Label(6 + i / 12)}:{Label(i % 12 * 5)}",
                FormattableString.Invariant($"{reading:F2}"), reading is < minimum or > maximum ? "Hold\nPending" : "Release" };
        });
        var table = Rows("readings", ["Batch", "Time", "C", "Action"], rows, PdfColumn.Fixed(66), PdfColumn.Weight(),
            PdfColumn.Weight(), PdfColumn.Weight(1.5));
        if (e.Cycle == 0)
            table = table with { Style = TableInk with { FontSize = 11, LineSpacing = 1, Padding = new PdfInsets(0, 4, 0, 4) } };
        return CompanyFlow("Cold-chain release ledger", e.Firm("Food Logistics"), e, Size(396 + e.Region * 16, 420), [
            Text("range", FormattableString.Invariant($"Release range {minimum:F2} through {maximum:F2} C, inclusive.")),
            table,
            Text("review", "Shift leader reviews every held batch before loading.")
        ]);
    }

    private static PdfDocument CompanyRota(CompanyEdition e)
    {
        const int minimumCrew = 20;
        var rows = Enumerable.Range(1, 8 + e.Cycle * 6).Select(i =>
        {
            var early = 8 + (e.Number + i) % 12;
            var late = 5 + (e.Number * i) % 10;
            return new[] { $"Team RT-{Label(i)}", Label(early), Label(late), Label(early + late),
                early + late >= minimumCrew ? "Covered" : "Standby" };
        });
        return CompanyFlow("Crew coverage matrix", e.Firm("Ground Services"), e, Size(690 + e.Region * 22, 376), [
            Rows("cover", ["Team", "Early", "Late", "Combined", "Desk status"], rows),
            Text("dispatch", $"Covered requires at least {Label(minimumCrew)} crew across both shifts. Send standby changes to the duty planner.")
        ], 32);
    }

    private static PdfDocument CompanyTraveller(CompanyEdition e)
    {
        var blocks = new List<PdfBlock>();
        for (var i = 1; i <= 2 + e.Cycle; i++)
        {
            blocks.Add(Heading($"stage-{i}", $"Process stage PT-{Label(i)}", 2));
            blocks.Add(new PdfList($"checks-{i}", [
                new("I", "Read the work instruction.\nRecord the fixture reference before loading."),
                new("II", "Accept a measured span from 48.5 to 49.5 mm, inclusive."),
                new("III", $"Send out-of-band pieces to queue Q-{e.Region + 1}.")
            ], PdfListNumbering.UpperRoman));
        }
        blocks.Add(Text("final", "Release: process owner records the final disposition."));
        return CompanyFlow("Batch traveller", e.Firm("Precision Works"), e, Size(395 + e.Region * 14, 468), blocks);
    }

    private static PdfDocument CompanyHandover(CompanyEdition e)
    {
        var blocks = new List<PdfBlock>
        {
            Heading("handover", "Shift handover"),
            Text("period", $"Desk DH-{e.Key} / {e.Firm("Field Maintenance")}"),
            new PdfLink("find-action", "Open the unresolved actions", "actions"),
            new PdfPageBreak("actions-sheet"),
            Heading("actions", "Unresolved actions", 2)
        };
        blocks.AddRange(Enumerable.Range(1, 3 + e.Cycle * 3).Select(i =>
            Text($"action-{i}", $"Action HA-{Label(i)} / Window {14 + i}. Confirm access with the duty planner.")));
        blocks.Add(new PdfList("signoff", [
            new("1", "Record the incoming supervisor."),
            new("2", "Acknowledge every open action.")
        ], PdfListNumbering.Decimal));
        blocks.Add(new PdfLink("back", "Return to the shift overview", "handover"));
        return Document("Maintenance handover", BookFlow(Size(427 + e.Region * 15, 360), "Operations handover", blocks));
    }

    private static PdfDocument CompanyFares(CompanyEdition e)
    {
        var routes = Enumerable.Range(1, 5 + e.Cycle).Select(i => new[] {
            "Route RF-" + Label(i), i % 2 == 0 ? "00:15 next day" : "23:45",
            Money(1.25m + .30m * i + .05m * e.Region)
        });
        var index = Sheet(Landscape, TicketTitle("stops", "Temporary stop list", 36, 29, 720, 21),
            At(Rows("routes", ["Route", "Last departure", "Fare EUR"], routes), 36, 84, 720, 286),
            At(new PdfLink("return", "Return to the public fare notice", "notice"), 36, 409, 700, 33));
        var notice = Sheet(A6, TicketTitle("notice", "Replacement fares", 22, 29, 242, 18),
            At(Text("operator", $"{e.Firm("Rail")}\nEffective timetable {e.Key}"), 22, 78, 249, 49),
            At(Text("overnight", "Departures after 00:00 are listed on the next service date."), 22, 151, 249, 69),
            At(new PdfLink("details", "Open routes and departures", "stops"), 22, 267, 249, 32));
        return Document("Public replacement fares", notice with { Label = "Notice" }, index with { Label = "Routes" });
    }

    private static PdfDocument CompanyClosure(CompanyEdition e)
    {
        var route = new PdfVectorPath([PdfVectorStep.Move(0, 30), PdfVectorStep.Line(75, 30),
            PdfVectorStep.Line(120, 55), PdfVectorStep.Line(254, 55)], Stroke: Teal, StrokeWidth: 5,
            Dashes: [12, 4], Clip: new PdfBox(12 + e.Cycle * 2, 14, 214, 66),
            Transform: new PdfTransform(1, e.Region % 2 == 0 ? .15 : -.15, 0, 1, 9, 46));
        var width = 355 + e.Region * 21;
        return Document("Public site closure", Sheet(Size(width, 386),
            Band("head", 0, 0, width, 17, Amber),
            TicketTitle("title", "Temporary entrance closure", 27, 29, width - 54, 17),
            At(Text("route-date", $"{e.Firm("Market Hall")}\nUse entrance EC-{e.Key} during repairs."), 27, 74, width - 54, 57),
            Band("map", 27, 143, width - 54, 120, Pale),
            At(new PdfFigure("detour", route, "A dashed path moves from the closed gate to the temporary entrance."),
                36, 145, width - 71, 116),
            At(Text("caption", "Dashed route: temporary accessible entrance."), 28, 272, width - 56, 44)));
    }

    private static PdfDocument CompanyMetrics(CompanyEdition e)
    {
        string[] periods = ["Jan", "Feb", "Mar", "Apr", "May", "Jun"];
        double[] scores = [.. periods.Select((_, i) => (double)(78 + (e.Number + 3 * i) % 20))];
        var chart = new PdfChart("series", PdfChartKind.Line, "On-time service rate",
            "The service line shows the percent of jobs completed on time for six periods.",
            [.. periods], [new("Actual", [.. scores]), new("Target", [90, 90, 90, 90, 90, 90])],
            "percent", AxisMinimum: 72, AxisMaximum: 100);
        return CompanyFlow("Service performance bulletin", e.Firm("Network Services"), e, Size(575 + e.Region * 19, 590), [
            chart, Rows("figures", ["Period", "On time %"], periods.Select((month, i) => new[] { month, Label((int)scores[i]) })),
            Text("method", "Rates compare completed jobs with the planned service schedule.")
        ]);
    }

    private static PdfDocument CompanyEmissions(CompanyEdition e)
    {
        string[] labels = ["Fleet", "Depot", "Power", "Credit"];
        int[] values = [21 + e.Number, 17 + e.Region * 2, 9 + e.Cycle * 3, -5 - e.Cycle];
        var chart = new PdfChart("carbon", PdfChartKind.Bar, "Operational emissions",
            "Fleet, depot and power are positive contributions. Purchased credits reduce the total.",
            [.. labels], [new("t CO2e", [.. values.Select(v => (double)v)])],
            "t CO2e", AxisMinimum: -10, AxisMaximum: 45);
        return CompanyFlow("Operational emissions", e.Firm("Transit Freight"), e, Size(510 + e.Region * 21, 620), [
            chart, Rows("sources", ["Source", "t CO2e"], labels.Select((label, i) => new[] { label, Label(values[i], "0") })),
            Text("total", $"Net operational total: {values.Sum()} t CO2e.")
        ]);
    }

    private static PdfDocument CompanyInstallation(CompanyEdition e)
    {
        var photo = Sheet(A5, TicketTitle("front", "Installation record", 30, 29, 350, 21),
            At(Text("reference", $"{e.Firm("Fitout")} / Fixture IN-{e.Key}"), 30, 83, 350, 37),
            At(Image("proof", "raster-png", PdfImageFormat.Png, "Synthetic photograph of the fixture location."), 30, 139, 350, 215),
            At(new PdfLink("detail", "Open placement detail", "placement"), 30, 391, 350, 30));
        var outline = new PdfVectorPath([PdfVectorStep.Move(10, 40), PdfVectorStep.Cubic(18, 96, 94, 5, 150, 53),
            PdfVectorStep.Line(150, 83), PdfVectorStep.Close()], Fill: Blue, Opacity: .60,
            Clip: new PdfBox(14 + e.Cycle * 2, 10, 116, 77), Transform: new PdfTransform(1, .05 * e.Region, .12, 1, 5, 8));
        var diagram = Sheet(Size(325 + 23 * e.Region, 299), TicketTitle("placement", "Placement detail", 27, 26, 268, 19),
            At(new PdfFigure("profile", outline, "The profile arch is cropped by the bracket window."), 30, 86, 246, 142),
            At(new PdfLink("return", "Return to installation record", "front"), 27, 239, 273, 30));
        return Document("Fixture installation docket", photo, diagram);
    }

    private static PdfDocument CompanyCustody(CompanyEdition e)
    {
        var width = 198 + e.Region * 15;
        return Document("Asset custody tags", [.. Enumerable.Range(1, 2 + e.Cycle).Select(i =>
        {
            var tag = $"CU-{e.Key}-{Label(i)}";
            return Sheet(Size(width, 172), Band($"edge-{i}", 0, 0, 7, 172, Teal),
                TicketTitle($"title-{i}", $"Asset {tag}", 19, 17, width - 38, 14),
                At(Text($"custodian-{i}", e.Firm("Tool Hire") + "\nCustody owner: stores") with { Style = Compact },
                    19, 62, width - 38, 42),
                At(Text($"value-{i}", "Value EUR " + Money(181m + e.Number * 15 + i * 24)) with { Style = Amount },
                    19, 119, width - 38, 27)) with { Label = tag };
        })]);
    }

    private static PdfDocument CompanyRegister(CompanyEdition e)
    {
        var blocks = new List<PdfBlock>();
        var count = new[] { 4, 9, 23, e.Region == 3 ? 101 : 36 }[e.Cycle];
        for (var i = 1; i <= count; i++)
        {
            if (i > 1)
                blocks.Add(new PdfPageBreak($"leaf-{i}"));
            blocks.Add(Heading($"record-{i}", $"Record DR-{Label(i, "000")}"));
            blocks.Add(Text($"entry-{i}", $"Case RG-{e.Key}. Archive shelf {10 + (i + e.Region) % 9}. Retention review cycle {1 + e.Cycle}."));
        }
        return Document("Document retention register", BookFlow(Size(318 + e.Region * 16, 267), e.Firm("Records"), blocks, 27));
    }

    private static PdfDocument CompanyCatalogue(CompanyEdition e)
    {
        var width = 404 + e.Region * 24;
        return Document("Trade product catalogue", [.. Enumerable.Range(1, 2 + e.Cycle).Select(i =>
        {
            var code = "PC-" + Label(i);
            return Sheet(Size(width, 432), TicketTitle($"product-{i}", $"Product {code}", 28, 26, width - 56, 20),
                At(Text($"supplier-{i}", e.Firm("Shop Equipment")), 28, 69, width - 56, 31),
                At(new PdfImage($"image-{i}", i % 2 == 0 ? "raster-png-copy" : "raster-png", PdfImageFormat.Png,
                    $"Synthetic trade photograph for {code}.", $"Supplier plate {code}."), 28, 113, width - 56, 194),
                At(Text($"availability-{i}", $"Availability: {6 + (e.Number + i) % 21} units. Quote reference {code}."),
                    28, 352, width - 56, 43)) with { Label = code };
        })]);
    }
}
