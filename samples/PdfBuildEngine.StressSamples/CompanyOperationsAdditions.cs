using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static IEnumerable<StressCase> CreateCompanyOperationsAdditions()
    {
        for (var region = 0; region < CompanyRegions.Length; region++)
        for (var cycle = 0; cycle < CompanyCycles.Length; cycle++)
        {
            var edition = new CompanyEdition(region, cycle);
            yield return CompanyCase("order-match", "Purchase order, receipt and invoice match with split payment and linked exceptions.",
                edition, CompanyOrderMatch(edition), 2);
            yield return CompanyCase("holiday-cutoff", "Compact closure notice and dispatch decision sheet with exact-cutoff cases.",
                edition, CompanyHolidayCutoff(edition), 2);
            yield return CompanyCase("outage-approval", "Outage approval packet with sequential shifts and a blocking staffing rule.",
                edition, CompanyOutageApproval(edition), 3);
            yield return CompanyCase("custody-events", "Linked, individually acknowledged custody events with a tracked seal change.",
                edition, CompanyCustodyEvents(edition), 3);
        }
    }

    private static PdfDocument CompanyOrderMatch(CompanyEdition e)
    {
        var payable = 0m;
        var held = 0m;
        var lines = new List<string[]>();
        var exceptions = new List<string[]>();
        for (var i = 1; i <= 12 + e.Cycle * 13 + e.Region * 2; i++)
        {
            var line = $"PM-{e.Key}-{Label(i, "000")}";
            var ordered = 10 + (i + e.Number) % 25;
            var received = ordered - (i % 4 == 0 ? 3 : 0);
            var billed = ordered + (i % 4 == 1 ? 2 : 0) - (i % 4 == 2 ? 1 : 0);
            var unit = 7.15m + i * .29m + e.Region;
            var approved = Math.Min(ordered, Math.Min(received, billed));
            payable += approved * unit;
            held += (billed - approved) * unit;
            lines.Add([line, Label(ordered, "0"), Label(received, "0"), Label(billed, "0"), Money(unit), Money(approved * unit)]);
            if (billed != received)
            {
                var action = billed > ordered ? "Buyer checks disputed invoice units"
                    : billed > received ? "Receiving checks outstanding units"
                    : "Buyer checks the next invoice";
                exceptions.Add([line, Money((billed - approved) * unit), action]);
            }
        }

        var numeric = PdfColumn.Weight() with { Alignment = PdfTextAlignment.Right };
        return CompanyFlow("Purchase order reconciliation", e.Firm("Industrial Supply"), e,
            Size(515 + e.Region * 21, 450 + e.Cycle * 15), [
                Heading("match-summary", $"Accounts payable review PM-{e.Key}", 2),
                Text("match-rule", "Release the lowest quantity shown on the order, goods receipt and invoice. Hold only the remaining billed units."),
                Text("match-payment", $"Invoice EUR {Money(payable + held)}\nApproved EUR {Money(payable)}\nHeld EUR {Money(held)}"),
                new PdfLink("match-open-exceptions", "Open receiving and invoice exceptions", "match-exceptions"),
                Rows("match-lines", ["Order line", "Ordered", "Received", "Billed", "Unit EUR", "Payable EUR"], lines,
                    PdfColumn.Fixed(82), numeric, numeric, numeric, numeric, numeric),
                new PdfPageBreak("match-exception-break"),
                Heading("match-exceptions", "Receiving and invoice exceptions"),
                Rows("match-exception-lines", ["Order line", "Held EUR", "Review owner and action"], exceptions,
                    PdfColumn.Fixed(82), PdfColumn.Fixed(72) with { Alignment = PdfTextAlignment.Right }, PdfColumn.Weight()),
                new PdfLink("match-back", "Return to the payment summary", "match-summary")
            ]);
    }

    private static PdfDocument CompanyHolidayCutoff(CompanyEdition e)
    {
        var lastDay = new DateOnly(2027, 12, 2 + e.Cycle * 7);
        var closed = lastDay.AddDays(1);
        var reopen = closed.AddDays(3 + e.Region);
        var lastDayText = lastDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var closedText = closed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var reopenText = reopen.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var cutoff = 11 * 60 + (e.Region * 3 + e.Cycle) * 15;
        var noticeWidth = 300 + e.Region * 14;
        var notice = Sheet(Size(noticeWidth, 300),
            Band("cutoff-stripe", 0, 0, noticeWidth, 9, Amber),
            TicketTitle("cutoff-notice", "Holiday dispatch cutoff", 23, 26, noticeWidth - 46, 18),
            At(Text("cutoff-desk", $"{e.Firm("Distribution")}\nWarehouse notice HC-{e.Key}"), 23, 62, noticeWidth - 46, 39),
            At(Text("cutoff-hours", $"Last dispatch date {lastDayText}.\nSame-day order cutoff {OperationClock(cutoff)} local.\nClosure starts {closedText}.\nDispatch resumes {reopenText}."),
                23, 119, noticeWidth - 46, 82),
            At(Text("cutoff-rule", "Orders arriving at or after the cutoff enter the reopening queue."), 23, 204, noticeWidth - 46, 35),
            At(new PdfLink("cutoff-open-desk", "Open dispatch decision sheet", "cutoff-decisions"), 23, 254, noticeWidth - 46, 22))
            with { Label = "Cutoff notice" };

        int[] offsets = [-15, -1, 0, 1, 9, 17, 23, 31];
        var decisions = offsets.Take(5 + e.Cycle).Select((offset, i) => new[] {
            $"HC-{e.Key}-{Label(i + 1)}", lastDayText, OperationClock(cutoff + offset),
            offset < 0 ? "Last dispatch" : "Reopening queue", offset < 0 ? lastDayText : reopenText
        });
        var deskWidth = 590 + e.Region * 24;
        var deskHeight = 345 + e.Cycle * 12;
        var desk = Sheet(Size(deskWidth, deskHeight),
            TicketTitle("cutoff-decisions", "Dispatch decision sheet", 28, 26, deskWidth - 56, 19),
            At(Text("cutoff-decision-rule", $"HC-{e.Key} / Arrival times are local. The cutoff applies to the last dispatch date only."),
                28, 62, deskWidth - 56, 28),
            At(Rows("cutoff-queue", ["Order", "Received date", "Arrival", "Queue", "Dispatch date"], decisions,
                PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Fixed(64), PdfColumn.Weight(1.35), PdfColumn.Weight()),
                28, 104, deskWidth - 56, deskHeight - 164),
            At(new PdfLink("cutoff-back", "Return to the posted cutoff notice", "cutoff-notice"), 28, deskHeight - 45, deskWidth - 56, 22))
            with { Label = "Dispatch decisions" };
        return Document("Warehouse holiday dispatch cutoff", notice, desk);
    }

    private static PdfDocument CompanyOutageApproval(CompanyEdition e)
    {
        var firstShift = new DateTime(2027, 3, 2 + e.Cycle * 5 + e.Region, 6, 0, 0);
        var shifts = Enumerable.Range(0, 2 + e.Cycle).Select(i =>
        {
            var required = 6 + (i + e.Region) % 3;
            var confirmed = required + (i + e.Number) % 3;
            if (e.Number % 3 == 0 && i == e.Cycle)
                confirmed = required - 1;
            return (Index: i, Start: firstShift.AddHours(i * 12), Required: required, Confirmed: confirmed);
        }).ToArray();
        var blocked = shifts.Any(shift => shift.Confirmed < shift.Required);
        var status = blocked ? "Approval withheld" : "Approved for the listed shifts";
        var cover = BookFlow(Size(390 + e.Region * 15, 390), e.Firm("Plant Services"), [
            Heading("outage-approval", "Planned outage approval"),
            Text("outage-reference", $"Work order OA-{e.Key} / {e.Firm("Plant Services")}"),
            Heading("outage-status", status, 2),
            Text("outage-rule", "Each 12-hour shift needs its minimum confirmed crew. A short shift holds the entire request."),
            Text("outage-owner", blocked ? "Duty supervisor action: assign cover and review the request again."
                : "Duty supervisor recorded the approval for the confirmed roster."),
            .. shifts.Select(shift => new PdfLink($"open-shift-{shift.Index}",
                $"Review shift OA-{e.Key}-{Label(shift.Index + 1)}", $"outage-shift-{shift.Index}"))
        ], 28) with { Label = "Approval" };

        var sheets = shifts.Select(shift =>
        {
            var i = shift.Index;
            var shiftCode = $"OA-{e.Key}-{Label(i + 1)}";
            var width = 475 + e.Region * 20;
            var blockedShift = shift.Confirmed < shift.Required;
            return Sheet(Size(width, 264 + (i % 2) * 25),
                Band($"shift-bar-{i}", 0, 0, width, 9, blockedShift ? Amber : Teal),
                TicketTitle($"outage-shift-{i}", $"Staffing review {shiftCode}", 26, 27, width - 52, 19),
                At(Text($"shift-window-{i}", $"Start {OutageTime(shift.Start)} local\nEnd {OutageTime(shift.Start.AddHours(12))} local"),
                    26, 67, width - 52, 37),
                At(Rows($"shift-crew-{i}", ["Minimum crew", "Confirmed crew", "Outstanding", "Staffing decision"], [
                    [Label(shift.Required, "0"), Label(shift.Confirmed, "0"), Label(Math.Max(0, shift.Required - shift.Confirmed), "0"),
                        blockedShift ? "Cover required" : "Minimum met"]
                ], PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight(), PdfColumn.Weight(1.6)), 26, 114, width - 52, 45),
                At(Text($"shift-note-{i}", blockedShift ? "Contingency: duty supervisor must confirm relief coverage."
                    : "Shift lead confirms the listed crew at the pre-outage briefing."), 26, 170, width - 52, 29),
                At(new PdfLink($"shift-back-{i}", "Return to outage approval", "outage-approval"), 26, 218, width - 52, 22))
                with { Label = shiftCode };
        });
        return Document("Industrial outage staffing approval", [cover, .. sheets]);
    }

    private static PdfDocument CompanyCustodyEvents(CompanyEdition e)
    {
        string[] custodians = ["Equipment intake", "Packing desk", "Dock coordinator", "Depot clerk", "Inspection bench", "Records store", "Release desk"];
        string[] signers = ["A. Vale", "N. Ortiz", "E. Lund", "M. Finch", "J. Shaw", "K. Silva", "T. Moss"];
        var transferCount = 3 + e.Cycle;
        var originalSeal = $"S-{e.Key}-01";
        var replacementSeal = $"S-{e.Key}-02";
        var replacesSeal = e.Number % 2 == 0;
        var day = new DateOnly(2027, 6, 12 + e.Cycle).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return Document("Equipment custody event log", [.. Enumerable.Range(1, transferCount).Select(i =>
        {
            var code = $"CT-{e.Key}-{Label(i)}";
            var width = 325 + e.Region * 17 + (i % 2) * 33;
            var height = 292 + (i % 2) * 18;
            var incoming = replacesSeal && i > 2 ? replacementSeal : originalSeal;
            var outgoing = replacesSeal && i >= 2 ? replacementSeal : originalSeal;
            var eventNote = incoming == outgoing ? "Seal intact on receipt." : "Inspection complete. Replacement seal applied before release.";
            var signoffWidth = (width - 46) / 2;
            var navigation = new List<PdfPlacement>();
            if (i > 1)
                navigation.Add(At(new PdfLink($"custody-prev-{i}", "Previous event", $"custody-event-{i - 1}"), 23, height - 38, 115, 22));
            if (i < transferCount)
                navigation.Add(At(new PdfLink($"custody-next-{i}", "Next event", $"custody-event-{i + 1}"), width - 115, height - 38, 92, 22));

            return Sheet(Size(width, height), [
                Band($"custody-spine-{i}", 0, 0, 7, height, Blue),
                TicketTitle($"custody-event-{i}", $"Custody event {code}", 23, 24, width - 46, 17),
                At(Text($"custody-asset-{i}", $"Asset CASE-{e.Key} / {e.Firm("Calibration")}"), 23, 60, width - 46, 23),
                At(Text($"custody-time-{i}", $"{day} at {OperationClock(7 * 60 + e.Region * 15 + i * 53)} local"), 23, 88, width - 46, 22),
                At(Rows($"custody-record-{i}", ["Released by", "Accepted by", "Seal in", "Seal out"], [
                    [custodians[i - 1], custodians[i], incoming, outgoing]
                ], PdfColumn.Weight(1.5), PdfColumn.Weight(1.5), PdfColumn.Weight(), PdfColumn.Weight()),
                    23, 120, width - 46, 49),
                At(Text($"custody-seal-{i}", eventNote), 23, 179, width - 46, 30),
                At(Text($"custody-release-{i}", $"Release acknowledgment\n{signers[i - 1]}"), 23, 217, signoffWidth, 30),
                At(Text($"custody-accept-{i}", $"Receipt acknowledgment\n{signers[i]}"), 23 + signoffWidth, 217, signoffWidth, 30),
                .. navigation]) with { Label = code };
        })]);
    }

    private static string OperationClock(int minutes) => $"{Label(minutes / 60)}:{Label(minutes % 60)}";

    private static string OutageTime(DateTime time) => time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
