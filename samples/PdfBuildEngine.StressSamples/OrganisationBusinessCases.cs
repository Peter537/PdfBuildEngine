using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static readonly PdfPageSize BusinessLetter = Size(612, 792);
    private static readonly PdfPageSize BusinessLandscape = Size(792, 612);

    private static IEnumerable<StressCase> CreateBusinessCases(OrganisationEdition e)
    {
        yield return OrganisationCase("business-credit-review",
            "Synthetic B2B credit review with invoices sorted by due date, reconciled exposure and an explicit limit headroom.",
            e, BusinessCreditReview(e));
        yield return OrganisationCase("business-builders-progress-claim",
            "Construction progress claim with a long schedule of values, cumulative certification, five-percent retention and contract balance.",
            e, BusinessBuildersClaim(e), minimumPages: 2);
        yield return OrganisationCase("business-software-onboarding",
            "Software deployment plan with a linked launch index and separate setup sheets for workspace, data and training.",
            e, BusinessSoftwareOnboarding(e), minimumPages: 4);
        yield return OrganisationCase("business-hospitality-function-order",
            "Hospitality function order reconciling covers, service portions and seating zones with a linked illustrated floor plan.",
            e, BusinessHospitalityOrder(e), minimumPages: 2);
        yield return OrganisationCase("business-manufacturing-qa-certificate",
            "Manufacturing inspection certificate with sorted lot IDs, inclusive gauge limits, a measurement chart and a synthetic inspection image.",
            e, BusinessManufacturingQa(e), minimumPages: 2);
        yield return OrganisationCase("business-wholesale-dispatch",
            "Wholesale dispatch reconciliation with sorted SKUs, packed and backordered quantities, line values and linked narrow carton labels.",
            e, BusinessWholesaleDispatch(e), minimumPages: 3);
        yield return OrganisationCase("business-media-clearance-packet",
            "Film production packet with a cross-midnight shoot plan, sorted clip rights, runtime cap, storyboard image and linked sections.",
            e, BusinessMediaClearance(e), minimumPages: 4);
        yield return OrganisationCase("business-agriculture-intake-settlement",
            "Agricultural grain intake with sorted weigh tickets, reconciled gross/tare/net mass, inclusive moisture limits and a narrow scale slip.",
            e, BusinessAgricultureIntake(e), minimumPages: 2);
    }

    private static PdfDocument BusinessCreditReview(OrganisationEdition e)
    {
        var invoices = Enumerable.Range(1, 5 + e.Profile % 3)
            .Select(i =>
            {
                var dueDay = (i * 7 + e.Region * 3 + e.Profile) % 28 + 1;
                var gross = decimal.Round(615.25m + i * 284.65m + e.Region * 43.20m + e.Profile * 19.75m, 2);
                var paidRate = ((i + e.Profile) % 3) switch { 0 => .25m, 1 => .50m, _ => .75m };
                var paid = decimal.Round(gross * paidRate, 2);
                return (Reference: $"INV-{Label(i, "000")}", DueDay: dueDay, Gross: gross, Paid: paid, Balance: gross - paid);
            })
            .OrderBy(invoice => invoice.DueDay)
            .ThenBy(invoice => invoice.Reference, StringComparer.Ordinal)
            .ToArray();

        var grossTotal = invoices.Sum(invoice => invoice.Gross);
        var paidTotal = invoices.Sum(invoice => invoice.Paid);
        var receivables = invoices.Sum(invoice => invoice.Balance);
        var commitments = 1_275.00m + e.Region * 185.50m + e.Profile * 92.25m;
        var exposure = receivables + commitments;
        var creditLimit = 12_500m + e.Region * 1_275m + e.Profile * 615m;
        var headroom = creditLimit - exposure;
        var rows = invoices.Select(invoice => new[]
        {
            invoice.Reference,
            $"2026-06-{Label(invoice.DueDay, "00")}",
            Money(invoice.Gross),
            Money(invoice.Paid),
            Money(invoice.Balance)
        });

        return BusinessFlow("Trade account credit review", e, BusinessLandscape, [
            Text("credit-terms", $"Review AC-{e.Key} for {e.RegionName} Components. Policy limit is EUR {Money(creditLimit)}; exposure includes posted receivables and unshipped commitments."),
            Rows("credit-invoices", ["Invoice", "Due date", "Invoiced EUR", "Paid EUR", "Open EUR"], rows,
                PdfColumn.Weight(1.2), PdfColumn.Weight(1.3), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight()),
            Heading("credit-reconciliation", "Exposure reconciliation", 2),
            Text("credit-totals", $"Invoice total EUR {Money(grossTotal)}\nReceipts applied EUR {Money(paidTotal)}\nOpen receivables EUR {Money(receivables)}\nUnshipped commitments EUR {Money(commitments)}\nTotal exposure EUR {Money(exposure)}\nLimit headroom EUR {Money(headroom)}"),
            Text("credit-rule", $"All open items are listed in due-date order. New orders may proceed while exposure stays at or below EUR {Money(creditLimit)}.")
        ]);
    }

    private static PdfDocument BusinessBuildersClaim(OrganisationEdition e)
    {
        var count = 24 + e.Profile;
        var phases = Enumerable.Range(1, count)
            .Select(i =>
            {
                var scheduled = decimal.Round(12_250m + i * 1_375.35m + e.Region * 285.75m, 2);
                var priorRate = .14m + .02m * (i % 3);
                var currentRate = .07m + .015m * ((i + e.Profile) % 4);
                var previous = decimal.Round(scheduled * priorRate, 2);
                var current = decimal.Round(scheduled * currentRate, 2);
                var retained = decimal.Round(current * .05m, 2);
                return (Code: $"WP-{Label(i, "000")}", Scheduled: scheduled, Previous: previous,
                    Current: current, Retained: retained);
            })
            .OrderBy(phase => phase.Code, StringComparer.Ordinal)
            .ToArray();

        var contractTotal = phases.Sum(phase => phase.Scheduled);
        var previouslyCertified = phases.Sum(phase => phase.Previous);
        var thisClaim = phases.Sum(phase => phase.Current);
        var retention = phases.Sum(phase => phase.Retained);
        var certifiedToDate = previouslyCertified + thisClaim;
        var paymentDue = thisClaim - retention;
        var remainingContract = contractTotal - certifiedToDate;
        var completion = decimal.Round(certifiedToDate / contractTotal * 100m, 1);
        var rows = phases.Select(phase => new[]
        {
            phase.Code, Money(phase.Scheduled), Money(phase.Previous), Money(phase.Current), Money(phase.Retained)
        });

        return BusinessFlow("Building works progress claim", e, BusinessLandscape, [
            Text("claim-reference", $"Claim BC-{e.Key} / Project {e.RegionName} Works / Valuation date 28 June 2026. Retention is 5% of each current-period line, rounded to cents."),
            Rows("claim-schedule", ["Work package", "Scheduled EUR", "Previously EUR", "This claim EUR", "Retention EUR"], rows,
                PdfColumn.Weight(1.2), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight()),
            Heading("claim-totals", "Certificate totals", 2),
            Text("claim-reconciliation", $"Original contract EUR {Money(contractTotal)}\nPreviously certified EUR {Money(previouslyCertified)}\nCurrent work EUR {Money(thisClaim)}\nRetention held this period EUR {Money(retention)}\nPayment due EUR {Money(paymentDue)}\nCertified to date EUR {Money(certifiedToDate)} / {completion.ToString("F1", CultureInfo.InvariantCulture)}%\nUncertified contract balance EUR {Money(remainingContract)}"),
            Text("claim-cap", "Cumulative certification must not exceed the original contract value. Each line remains below its scheduled value after the current claim.")
        ], margin: 26);
    }

    private static PdfDocument BusinessSoftwareOnboarding(OrganisationEdition e)
    {
        string[][] modules =
        [
            ["Workspace setup", "Create the synthetic Northstar workspace.", "Assign eight role-based seats and confirm two administrator seats."],
            ["Data import", "Load the sample product catalogue and validate its row count.", "Reconcile imported and accepted records before cutover."],
            ["Team training", "Run one operator session and one administrator session.", "Record completion against the launch checklist; no personal data is included."]
        ];
        var indexBlocks = new List<PdfBlock>
        {
            Heading("onboarding-index", "Software launch plan"),
            Text("onboarding-reference", $"Implementation SW-{e.Key} for {e.RegionName} Instruments. The plan contains three workstreams and a {11 + e.Profile % 3}-day launch window."),
            Text("onboarding-checks", "Launch gate: confirm access, reconcile the import, then complete both training sessions."),
            Heading("onboarding-modules", "Workstream sheets", 2)
        };
        for (var i = 0; i < modules.Length; i++)
            indexBlocks.Add(new PdfLink($"open-module-{i}", $"Open {modules[i][0]} sheet", $"module-{i}"));
        indexBlocks.Add(Text("onboarding-total", "A workstream is complete only when its evidence and owner signoff are recorded."));

        var pages = new List<PdfPage>
        {
            BookFlow(A5, "Software onboarding", indexBlocks, margin: 25) with { Label = "Launch plan" }
        };
        for (var i = 0; i < modules.Length; i++)
        {
            var ordinal = i + 1;
            var pageBlocks = new PdfBlock[]
            {
                Heading($"module-{i}", $"Workstream {Label(ordinal)} / {modules[i][0]}"),
                Text($"module-reference-{i}", $"Project SW-{e.Key} / Owner team {e.RegionName} / Target day {3 + i * 4 + e.Profile % 3}."),
                new PdfList($"module-steps-{i}",
                [
                    new("1", modules[i][1]),
                    new("2", modules[i][2]),
                    new("3", i == 0 ? "Record the approved seat count before invitations are sent." : "Attach the completion record to the launch plan.")
                ], PdfListNumbering.Decimal),
                new PdfLink($"module-back-{i}", "Return to the launch plan", "onboarding-index")
            };
            pages.Add(BookFlow(A5, "Software onboarding", pageBlocks, margin: 25) with { Label = $"Workstream {ordinal}" });
        }
        return Document("Software customer onboarding", [.. pages]);
    }

    private static PdfDocument BusinessHospitalityOrder(OrganisationEdition e)
    {
        var groups = new[]
        {
            (Zone: "Harbour room", Covers: 36 + e.Profile),
            (Zone: "Garden room", Covers: 28 + e.Region),
            (Zone: "Gallery room", Covers: 19 + (e.Number % 9))
        };
        var guestCount = groups.Sum(group => group.Covers);
        var reserve = 3 + e.Profile % 4;
        var portions = guestCount + reserve;
        var vegetarian = 11 + e.Region + e.Profile % 5;
        var standard = guestCount - vegetarian;
        var rows = groups.Select(group => new[]
        {
            group.Zone, Label(group.Covers), Label(group.Covers + 2), "Table " + Label(1 + Array.IndexOf(groups, group), "00")
        });

        var order = Sheet(BusinessLetter,
            Band("function-band", 0, 0, 12, 792, Teal),
            TicketTitle("function-order", "Banquet function service order", 38, 34, 530, 23),
            At(Text("function-ref", $"Event FO-{e.Key} / {e.Firm("Civic Hotel")} / 18 July 2026, 18:30–22:15"), 38, 75, 530, 32),
            At(Text("function-headcount", $"Confirmed covers {guestCount} / Vegetarian menus {vegetarian} / Standard menus {standard} / Kitchen reserve {reserve} / Portions to prepare {portions}."),
                38, 119, 530, 54),
            At(Rows("function-zones", ["Seating zone", "Covers", "Place settings", "Table ID"], rows,
                PdfColumn.Weight(1.5), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight(1.2)), 38, 188, 530, 167),
            At(Text("function-reconciliation", $"Zone covers reconcile to {guestCount}. Place settings include two spares in each zone ({groups.Length * 2} total); kitchen portions add {reserve} additional reserve plates. Menu counts reconcile: {vegetarian} vegetarian + {standard} standard = {guestCount} covers."),
                38, 375, 530, 91),
            At(Text("function-service", "Service sequence: doors 18:30 / first course 19:00 / main course 19:45 / clear room by 22:15. The client-facing schedule uses aggregate counts only."),
                38, 480, 530, 65),
            At(new PdfLink("open-floor-plan", "Open the seating and service floor plan", "function-floor-plan"), 38, 568, 530, 27));

        var plan = new PdfVectorPath(
        [
            PdfVectorStep.Move(18, 18), PdfVectorStep.Line(442, 18), PdfVectorStep.Line(442, 262),
            PdfVectorStep.Line(18, 262), PdfVectorStep.Close(),
            PdfVectorStep.Move(30, 64), PdfVectorStep.Line(430, 64),
            PdfVectorStep.Move(144, 64), PdfVectorStep.Line(144, 250),
            PdfVectorStep.Move(294, 64), PdfVectorStep.Line(294, 250),
            PdfVectorStep.Move(185, 244), PdfVectorStep.Line(255, 244), PdfVectorStep.Line(255, 225),
            PdfVectorStep.Line(185, 225), PdfVectorStep.Close()
        ], Stroke: Teal, StrokeWidth: 2, Fill: Pale);
        var floor = Sheet(BusinessLandscape,
            TicketTitle("function-floor-plan", "Seating zones and accessible service aisle", 32, 28, 720, 22),
            At(new PdfFigure("function-layout", plan,
                "Synthetic floor plan with three seating zones separated by a clear centre aisle and a service point at the rear."),
                34, 84, 472, 294),
            At(Text("function-layout-key", $"Harbour room: {groups[0].Covers} covers / Garden room: {groups[1].Covers} covers / Gallery room: {groups[2].Covers} covers. Keep the centre aisle clear during plated service."),
                530, 105, 224, 150),
            At(new PdfLink("floor-return", "Return to the function order", "function-order"), 530, 301, 224, 32));

        return Document("Hospitality function order", order with { Label = "Service order" }, floor with { Label = "Floor plan" });
    }

    private static PdfDocument BusinessManufacturingQa(OrganisationEdition e)
    {
        const decimal minimum = 49.50m;
        const decimal maximum = 50.50m;
        var samples = Enumerable.Range(1, 24)
            .Select(i =>
            {
                var measurement = i switch
                {
                    1 => minimum,
                    2 => maximum,
                    3 => minimum - .01m,
                    4 => maximum + .01m,
                    _ => 49.60m + ((i * 3 + e.Number) % 9) * .10m
                };
                return (Code: $"LOT-{Label((i * 17) % 24 + 1, "000")}", Measurement: measurement,
                    Disposition: measurement >= minimum && measurement <= maximum ? "Accept" : "Hold");
            })
            .OrderBy(sample => sample.Code, StringComparer.Ordinal)
            .ToArray();
        var accepted = samples.Count(sample => sample.Disposition == "Accept");
        var held = samples.Length - accepted;
        var rows = samples.Select(sample => new[]
        {
            sample.Code, sample.Measurement.ToString("F2", CultureInfo.InvariantCulture), "mm", sample.Disposition
        });
        var sampleChart = new PdfChart("qa-sample-chart", PdfChartKind.Line,
            "Gauge readings and tolerance limits for the first eight sorted lots",
            "The chart shows eight synthetic lot measurements with horizontal lines at the inclusive 49.50 and 50.50 millimetre acceptance limits.",
            [.. samples.Take(8).Select(sample => sample.Code)],
            [
                new("Measured", [.. samples.Take(8).Select(sample => (double)sample.Measurement)]),
                new("Lower limit", [.. Enumerable.Repeat((double)minimum, 8)]),
                new("Upper limit", [.. Enumerable.Repeat((double)maximum, 8)])
            ],
            "mm", AxisMinimum: 49.4, AxisMaximum: 50.6);

        return BusinessFlow("Precision component inspection certificate", e, BusinessLetter, [
            Text("qa-reference", FormattableString.Invariant($"Certificate QA-{e.Key} / {e.Firm("Valve Works")} / Gauge G-{e.Region + 1}. Nominal dimension 50.00 mm; acceptance interval {minimum:F2} through {maximum:F2} mm, inclusive.")),
            sampleChart,
            Rows("qa-lot-register", ["Sorted lot", "Measured", "Unit", "Disposition"], rows,
                PdfColumn.Weight(1.5), PdfColumn.Weight(), PdfColumn.Weight(.55), PdfColumn.Weight()),
            Text("qa-reconciliation", $"Lots inspected {samples.Length} / Accepted {accepted} / Held for review {held}. Both exact-limit readings are accepted; readings outside either limit are held."),
            Image("qa-inspection-image", "raster-png", PdfImageFormat.Png,
                "Synthetic color-grid image representing an inspection station and gauge fixture.", height: 96),
            Text("qa-signoff", "Disposition applies to the recorded measurement only. A held lot stays on the review rack until the quality lead records release or rework.")
        ]);
    }

    private static PdfDocument BusinessWholesaleDispatch(OrganisationEdition e)
    {
        var items = Enumerable.Range(1, 7 + e.Profile % 3)
            .Select(i =>
            {
                var ordered = 8 + (i * 3 + e.Number) % 17;
                var shortage = i % 4 == 0 ? 1 + e.Profile % 3 : 0;
                var packed = ordered - shortage;
                var unit = decimal.Round(3.45m + i * .83m + e.Region * .17m, 2);
                return (Sku: $"SKU-{Label((i * 7) % 19 + 1, "000")}", Ordered: ordered,
                    Packed: packed, Backorder: shortage, Unit: unit);
            })
            .OrderBy(item => item.Sku, StringComparer.Ordinal)
            .ToArray();
        var cartonCount = 2 + e.Profile % 3;
        var packedValue = items.Sum(item => item.Packed * item.Unit);
        var backorderValue = items.Sum(item => item.Backorder * item.Unit);
        var totalOrdered = items.Sum(item => item.Ordered);
        var totalPacked = items.Sum(item => item.Packed);
        var totalBackorder = items.Sum(item => item.Backorder);
        var rows = items.Select(item => new[]
        {
            item.Sku, Label(item.Ordered), Label(item.Packed), Label(item.Backorder), Money(item.Unit), Money(item.Backorder * item.Unit)
        });

        var blocks = new List<PdfBlock>
        {
            Heading("dispatch-index", "Wholesale dispatch and backorder note"),
            Text("dispatch-reference", $"Order WH-{e.Key} / {e.RegionName} Trade Supply / Pick wave {Label(e.Profile + 1)}. SKU rows are sorted alphabetically."),
            Rows("dispatch-lines", ["SKU", "Ordered", "Packed", "Backorder", "Unit EUR", "Backorder EUR"], rows,
                PdfColumn.Weight(1.2), PdfColumn.Weight(.72), PdfColumn.Weight(.72), PdfColumn.Weight(.85), PdfColumn.Weight(), PdfColumn.Weight()),
            Heading("dispatch-reconciliation", "Quantity and value reconciliation", 2),
            Text("dispatch-totals", $"Order quantity {totalOrdered} = packed {totalPacked} + backorder {totalBackorder}.\nPacked value EUR {Money(packedValue)} / backorder value EUR {Money(backorderValue)} / full order value EUR {Money(packedValue + backorderValue)}.\nShipment uses {cartonCount} cartons; each label lists the SKU quantities assigned to that carton."),
            Text("dispatch-cartons", "Use the link on each carton label to return to this reconciliation. Backordered units remain on the order and are excluded from carton labels.")
        };
        for (var carton = 0; carton < cartonCount; carton++)
            blocks.Add(new PdfLink($"open-carton-{carton}", $"Open carton {carton + 1} of {cartonCount}", $"carton-{carton + 1}"));
        var pages = new List<PdfPage> { BookFlow(BusinessLetter, "Wholesale distribution", blocks, margin: 30) with { Label = "Dispatch note" } };
        var cartonGroups = Enumerable.Range(0, cartonCount)
            .Select(carton => items.Where((_, index) => index % cartonCount == carton).ToArray())
            .ToArray();
        for (var carton = 0; carton < cartonCount; carton++)
        {
            var cartonItems = cartonGroups[carton];
            var cartonId = $"carton-{carton + 1}";
            var quantity = cartonItems.Sum(item => item.Packed);
            var mass = decimal.Round(1.25m + quantity * (.31m + e.Region * .005m), 1);
            var skuList = string.Join("\n", cartonItems.Select(item => $"{item.Sku}     {item.Packed} units"));
            var label = Sheet(MetricSize(100, 170),
                Band($"carton-band-{carton}", 0, 0, 283, 17, Amber),
                TicketTitle(cartonId, $"Carton {carton + 1} of {cartonCount}", 17, 28, 249, 17),
                At(Text($"carton-reference-{carton}", $"Order WH-{e.Key}\n{e.RegionName} Trade Supply\nSynthetic dispatch label"), 17, 66, 249, 56),
                At(Text($"carton-items-{carton}", $"Contents / {quantity} units\n{skuList}"), 17, 133, 249, 236),
                At(Text($"carton-mass-{carton}", $"Gross {mass.ToString("F1", CultureInfo.InvariantCulture)} kg\nKeep label upright."), 17, 382, 249, 45),
                At(new PdfLink($"carton-return-{carton}", "Open dispatch reconciliation", "dispatch-reconciliation"), 17, 440, 249, 24)) with { Label = $"Carton {carton + 1}" };
            pages.Add(label);
        }
        return Document("Wholesale customer dispatch", [.. pages]);
    }

    private static PdfDocument BusinessMediaClearance(OrganisationEdition e)
    {
        var clips = Enumerable.Range(1, 8)
            .Select(i =>
            {
                var selected = 9 + (i * 5 + e.Profile) % 16;
                var permitted = selected + 5 + (i % 3) * 4;
                var regions = 1 + (i + e.Region) % 4;
                return (Code: $"CLP-{Label(i, "000")}", Selected: selected, Permitted: permitted, Regions: regions);
            })
            .OrderBy(clip => clip.Code, StringComparer.Ordinal)
            .ToArray();
        var totalSelected = clips.Sum(clip => clip.Selected);
        var totalPermitted = clips.Sum(clip => clip.Permitted);
        var productionCap = 720 + e.Profile * 30;
        var startMinute = 21 * 60 + e.Region * 5;
        var duration = 195 + e.Profile * 10;
        var endMinute = startMinute + duration;
        var clipRows = clips.Select(clip => new[]
        {
            clip.Code, $"00:{Label(clip.Selected)}", $"00:{Label(clip.Permitted)}", Label(clip.Regions), "Cleared"
        });

        var index = BookFlow(A5, "Film production packet", [
            Heading("media-index", "Production clearance packet"),
            Text("media-reference", $"Project FP-{e.Key} / {e.RegionName} Picture Unit / Synthetic editorial material only."),
            Text("media-limits", $"Selected footage totals {Label(totalSelected)} seconds against an edit cap of {Label(productionCap)} seconds. Each clip stays within its own permitted duration."),
            Heading("media-sections", "Packet sections", 2),
            new PdfLink("media-open-call", "Open the shoot day call sheet", "shoot-plan"),
            new PdfLink("media-open-rights", "Open the clip rights register", "rights-register"),
            new PdfLink("media-open-storyboard", "Open the storyboard and shot path", "storyboard"),
            Text("media-return", "Keep the clearance register with the call sheet when the edit changes.")
        ], margin: 25) with { Label = "Index" };
        var shoot = BookFlow(A5, "Film production packet", [
            Heading("shoot-plan", "Shoot day call sheet"),
            Text("shoot-reference", $"Call sheet CS-{e.Key} / Unit {Label(e.Region + 1)} / Call {FormatClock(startMinute)} / Wrap {FormatClock(endMinute)} next day."),
            Rows("shoot-sequence", ["Sequence", "Start", "Duration", "Location"],
            [
                ["Load-in", FormatClock(startMinute), "00:35", "Studio A"],
                ["Interior scene", FormatClock(startMinute + 35), "01:10", "Set 4"],
                ["Exterior scene", FormatClock(startMinute + 105), "01:00", "Backlot"],
                ["Strike", FormatClock(startMinute + 165), FormatDuration(duration - 165), "Studio A"]
            ], PdfColumn.Weight(1.2), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight(1.3)),
            Text("shoot-total", $"Production window {Label(duration / 60)} h {Label(duration % 60)} min. The work period crosses midnight; all listed times use the same local clock."),
            new PdfLink("shoot-return", "Return to the packet index", "media-index")
        ], margin: 25) with { Label = "Call sheet" };
        var rights = BookFlow(BusinessLetter, "Film production packet", [
            Heading("rights-register", "Clip rights and permitted use"),
            Text("rights-reference", $"Rights review MR-{e.Key}. The listed clips are synthetic stock IDs; no individual likeness or private recording is represented."),
            Rows("clip-register", ["Clip ID", "Selected", "Licensed", "Territories", "Status"], clipRows,
                PdfColumn.Weight(1.1), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight()),
            Heading("rights-reconciliation", "Runtime control", 2),
            Text("rights-totals", $"Selected runtime {Label(totalSelected)} seconds / Total licensed runtime across clips {Label(totalPermitted)} seconds / Project edit cap {Label(productionCap)} seconds / Remaining project allowance {Label(productionCap - totalSelected)} seconds."),
            Text("rights-rule", "Use only in the listed number of licensed territories and remove any clip when its permit expires. The project edit cap is not a substitute for a per-clip right."),
            new PdfLink("rights-return", "Return to the packet index", "media-index")
        ], margin: 30) with { Label = "Rights register" };
        var storyboardPanels = new PdfVectorPath(
        [
            PdfVectorStep.Move(18, 26), PdfVectorStep.Line(190, 26), PdfVectorStep.Line(190, 120), PdfVectorStep.Line(18, 120), PdfVectorStep.Close(),
            PdfVectorStep.Move(215, 26), PdfVectorStep.Line(387, 26), PdfVectorStep.Line(387, 120), PdfVectorStep.Line(215, 120), PdfVectorStep.Close()
        ], Stroke: Teal, StrokeWidth: 2, Fill: Pale);
        var storyboardPath = new PdfVectorPath(
        [
            PdfVectorStep.Move(45, 101), PdfVectorStep.Line(77, 62), PdfVectorStep.Line(117, 93), PdfVectorStep.Line(164, 48),
            PdfVectorStep.Move(239, 52), PdfVectorStep.Line(285, 52), PdfVectorStep.Line(340, 95)
        ], Stroke: Teal, StrokeWidth: 2);
        var storyboard = Sheet(BusinessLandscape,
            TicketTitle("storyboard", "Storyboard / camera move from wide frame to close detail", 32, 27, 720, 22),
            At(Image("storyboard-frame", "raster-png", PdfImageFormat.Png,
                "Synthetic color-grid reference frame for a fictional product detail shot.", height: 188), 38, 80, 332, 218),
            At(new PdfArtifact("storyboard-panels", storyboardPanels), 397, 82, 391, 180),
            At(new PdfFigure("storyboard-path", storyboardPath,
                "In the wide frame the camera rises, dips, and rises again. In the close frame it moves right and then down."), 397, 82, 391, 180),
            At(Text("storyboard-notes", $"Project FP-{e.Key} / slate {Label(e.Profile + 1)} / camera movement follows the marked lines. Use cleared stock only; the synthetic frame is a layout reference."),
                397, 282, 357, 72),
            At(new PdfLink("storyboard-return", "Return to the packet index", "media-index"), 397, 378, 357, 27));

        return Document("Film production clearance packet", index, shoot, rights, storyboard with { Label = "Storyboard" });
    }

    private static PdfDocument BusinessAgricultureIntake(OrganisationEdition e)
    {
        var count = 9 + e.Profile;
        var loads = Enumerable.Range(1, count)
            .Reverse()
            .Select(i =>
            {
                var gross = 24_850m + i * 1_245m + e.Region * 275m;
                var tare = 6_150m + (i % 4) * 85m;
                var net = gross - tare;
                var moisture = i switch
                {
                    1 => 12.0m,
                    2 => 16.0m,
                    3 => 16.1m,
                    _ => 12.5m + ((i * 7 + e.Number) % 34) * .1m
                };
                return (Ticket: $"WB-{Label(i, "000")}", Gross: gross, Tare: tare, Net: net,
                    Moisture: moisture, Accepted: moisture >= 12m && moisture <= 16m);
            })
            .OrderBy(load => load.Ticket, StringComparer.Ordinal)
            .ToArray();
        var acceptedLoads = loads.Where(load => load.Accepted).ToArray();
        var acceptedMass = acceptedLoads.Sum(load => load.Net);
        var heldMass = loads.Where(load => !load.Accepted).Sum(load => load.Net);
        var pricePerTonne = 228.50m + e.Region * 3.75m + e.Profile * 1.25m;
        var settlement = decimal.Round(acceptedMass / 1000m * pricePerTonne, 2);
        var rows = loads.Select(load => new[]
        {
            load.Ticket, Label((int)load.Gross), Label((int)load.Tare), Label((int)load.Net),
            load.Moisture.ToString("F1", CultureInfo.InvariantCulture), load.Accepted ? "Accept" : "Hold"
        });

        var summary = BookFlow(BusinessLetter, "Grain intake settlement", [
            Heading("intake-summary", "Harvest intake and settlement"),
            Text("intake-reference", $"Season AG-{e.Key} / {e.RegionName} Grain Depot / Wheat grade W2. Ticket register is sorted by weighbridge reference."),
            Text("intake-limit", "Moisture acceptance is 12.0% through 16.0%, inclusive. A held load is excluded from the settlement mass."),
            Rows("intake-register", ["Ticket", "Gross kg", "Tare kg", "Net kg", "Moisture %", "Status"], rows,
                PdfColumn.Weight(1.1), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight()),
            Heading("intake-totals-heading", "Mass and price reconciliation", 2),
            Text("intake-totals", $"Accepted loads {acceptedLoads.Length} / held loads {loads.Length - acceptedLoads.Length}.\nAccepted net mass {Label((int)acceptedMass)} kg / held net mass {Label((int)heldMass)} kg.\nAccepted tonnes { (acceptedMass / 1000m).ToString("F3", CultureInfo.InvariantCulture)} × EUR {Money(pricePerTonne)} per tonne = settlement EUR {Money(settlement)}."),
            new PdfLink("intake-open-slip", "Open the narrow weighbridge settlement slip", "scale-slip")
        ], margin: 30) with { Label = "Intake summary" };
        var featured = loads.First(load => load.Ticket == "WB-001");
        var scale = Sheet(MetricSize(76, 260),
            Band("scale-header", 0, 0, 215, 15, Teal),
            TicketTitle("scale-slip", "Grain scale ticket", 14, 27, 187, 16),
            At(Text("scale-reference", $"{featured.Ticket} / AG-{e.Key}\n{e.RegionName} Grain Depot\nSynthetic delivery record"), 14, 63, 187, 66),
            Divider("scale-rule", 14, 139, 187),
            At(Text("scale-weighing", $"Gross {Label((int)featured.Gross)} kg\nTare {Label((int)featured.Tare)} kg\nNet {Label((int)featured.Net)} kg\nMoisture {featured.Moisture.ToString("F1", CultureInfo.InvariantCulture)}%\nDisposition {(featured.Accepted ? "Accepted" : "Held")}"),
                14, 157, 187, 146),
            At(Text("scale-limit", "Accepted moisture interval: 12.0% to 16.0%, inclusive."), 14, 315, 187, 63),
            At(new PdfLink("scale-return", "Return to intake summary", "intake-summary"), 14, 391, 187, 25)) with { Label = featured.Ticket };
        return Document("Agricultural grain intake settlement", summary, scale);
    }

    private static PdfDocument BusinessFlow(string title, OrganisationEdition e, PdfPageSize pageSize,
        IEnumerable<PdfBlock> blocks, double margin = 32)
    {
        var content = new PdfBlock[]
        {
            Heading("business-title", title),
            Text("business-edition", $"{e.RegionName} / Business file {e.Key}")
        }.Concat(blocks);
        return Document(title, BookFlow(pageSize, title, content, margin));
    }

    private static string FormatClock(int minuteOfDay)
    {
        var minute = ((minuteOfDay % (24 * 60)) + 24 * 60) % (24 * 60);
        return $"{Label(minute / 60)}:{Label(minute % 60)}";
    }

    private static string FormatDuration(int minutes) => $"{Label(minutes / 60)}:{Label(minutes % 60)}";
}
