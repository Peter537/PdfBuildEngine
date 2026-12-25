using System.Globalization;
using PdfBuildEngine;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static IEnumerable<StressCase> CreateLongHistoryCases(OrganisationEdition e)
    {
        if (e.Number is not (1 or 48))
            yield break;

        var pageCount = e.Profile == 0 ? 257 : 1024;
        var start = new DateOnly(2028, 1, 1);
        var customer = e.Firm("Workshop Cooperative");
        string Reference(int page) => $"CH-{e.Key}-{Label(page - 1, "0000")}";
        DateOnly ServiceDate(int page) => start.AddDays(page - 2);
        string DateStamp(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var blocks = new List<PdfBlock>
        {
            Heading("history-index", "Customer loan history"),
            Text("history-scope", $"{customer} is a fictional equipment-loan customer. The depot recorded one request per day " +
                $"from {DateStamp(start)} to {DateStamp(ServiceDate(pageCount))}. Each case follows the request from intake to handover."),
            Text("history-guide", "Selected cases in date order")
        };
        int[] checkpoints = [2, 99, 100, 255, 256, 999, 1000];
        foreach (var page in checkpoints.Where(page => page < pageCount).Append(pageCount))
            blocks.Add(new PdfLink($"jump-{page}", $"{DateStamp(ServiceDate(page))}   {Reference(page)}   Page {page}", $"case-{page}"));

        string[] equipment = ["lighting kits", "work benches", "tool cabinets", "display stands"];
        for (var page = 2; page <= pageCount; page++)
        {
            var sequence = page - 1;
            var item = equipment[(sequence + e.Region) % equipment.Length];
            var requested = 4 + (sequence * 7 + e.Number) % 19;
            var outstanding = sequence % 5 == 0 ? 1 + sequence % 3 : 0;
            var serviceDate = ServiceDate(page);
            var returnDate = serviceDate.AddDays(7 + sequence % 3 * 7);
            var disposition = outstanding == 0
                ? "The customer accepted the full order. The depot closed the dispatch request."
                : $"The customer accepted a partial issue. The depot reserved the remaining {outstanding} for the next delivery.";

            blocks.Add(new PdfPageBreak($"break-{page}"));
            blocks.Add(Heading($"case-{page}", $"Case {Reference(page)}", 2));
            blocks.Add(Text($"date-{page}", $"{DateStamp(serviceDate)} / {customer}"));
            blocks.Add(Text($"intake-{page}", $"08:15  Intake recorded a request for {requested} {item}."));
            blocks.Add(Text($"issue-{page}", $"11:30  The depot issued {requested - outstanding} {item} against dispatch slip " +
                $"DS-{e.Key}-{Label(sequence, "0000")}. The equipment is due back on {DateStamp(returnDate)}."));
            blocks.Add(Text($"handover-{page}", $"15:45  {disposition}"));
            blocks.Add(new PdfLink($"return-{page}", "Return to the customer history index", "history-index"));
        }

        yield return OrganisationCase("long-customer-history",
            "A dated equipment-loan history with dispatch evidence, bookmarked cases and links across folio boundaries.",
            e, Document("Customer equipment-loan history", BookFlow(Size(360, 365), customer, blocks, 26)), pageCount);
    }
}
