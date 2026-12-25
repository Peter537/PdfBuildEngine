using System.Collections.Immutable;
using System.Globalization;
using PdfBuildEngine;
using PdfBuildEngine.Tests;
using PdfBuildEngine.Verification;

namespace PdfBuildEngine.StressSamples;

internal static partial class StressCases
{
    private static StressCase ValveAudit(int length, bool swapAmounts = false, bool displaceDestination = false, bool swapRows = false)
    {
        var index = Page(
            At(Heading("valve-index", "Valve exchange audit"), 36, 36, 540, 30),
            At(Text("valve-index-note", "Choose a return slip, the balance, or the separately signed authorisation."), 36, 74, 540, 24),
            At(new PdfLink("valve-open-slips", "Open valve slips", "valve-records"), 36, 113, 350, 22),
            At(new PdfLink("valve-open-balance", "Open the balance", "valve-balance"), 36, 142, 350, 22),
            At(new PdfLink("valve-open-authorisation", "Open the signed authorisation",
                displaceDestination ? "valve-neighbor" : "valve-authorisation"), 36, 171, 350, 22))
            with { Label = "Index VX" };

        var bodyRows = Enumerable.Range(1, length).Select(number => ImmutableArray.Create(
            FormattableString.Invariant($"VX-{number:0000}"),
            number == 299 ? "+102.99" : number % 2 == 0 ? "−1.01" : "+1.00",
            number == 296 ? "" : "Checked")).ToImmutableArray();
        if (swapAmounts || swapRows)
        {
            var first = bodyRows[294];
            var second = bodyRows[295];
            bodyRows = bodyRows.SetItem(294, swapRows ? second : first.SetItem(1, second[1]))
                .SetItem(295, swapRows ? first : second.SetItem(1, first[1]));
        }
        var table = new PdfTable("valve-records", ["Valve", "Change", "Status"], bodyRows,
            [PdfColumn.Fixed(54), PdfColumn.Fixed(54) with { Alignment = PdfTextAlignment.Right }, PdfColumn.Weight()])
        {
            StyleName = "matrix",
            Style = new PdfStyle { FontSize = 9, LineSpacing = 1, Padding = new PdfInsets(0) }
        };
        var balance = Heading("valve-balance", "Balance", 2) with
        {
            Style = new PdfStyle { FontSize = 12, LineSpacing = 16.0 / 12, Padding = new PdfInsets(0) }
        };
        var signedBalance = length == 298 ? "Closing balance: −1.49" : "Closing balance: +101.50";
        var body = new PdfPage(Size(300, 150), [], Flow: new PdfPageFlow(
            [table, balance, Text("valve-total", signedBalance) with { Style = new PdfStyle { FontSize = 8, LineSpacing = 1.25 } }],
            new PdfInsets(18, 108.5, 46, 24), Footer: "Valve exchange folio {page} of {pages}"))
            with { Label = "Valve slips" };

        var authorisation = new PdfPage(Size(720, 504),
        [
            At(Heading("valve-authorisation", "Balance", 2), 60, 276, 340, 28),
            At(Text("valve-authorisation-note", "Authorisation VA-103. Confirmed for dispatch."), 60, 320, 340, 26),
            At(Heading("valve-neighbor", "Balance", 2), 410, 276, 250, 28),
            At(Text("valve-neighbor-note", "Review copy only. Not signed."), 410, 320, 250, 26),
            At(new PdfLink("valve-return", "Return to the valve exchange index", "valve-index"), 60, 363, 600, 24)
        ]) { Label = "Authorisation" };
        var theme = Theme with
        {
            Roles = Theme.Roles!.SetItem("Footer", new PdfStyle { Font = "identifier", FontSize = 10, LineSpacing = 1.2 })
        };
        var id = FormattableString.Invariant($"pagination-valve-audit-{length}");
        VerificationProbe? probe = null;
        if (swapAmounts)
        {
            id += "-amount-fault";
            probe = new VerificationProbe(Fault: "valve-record", TextPage: 100,
                PageText: "VX-0295+1.00CheckedVX-0296−1.01");
        }
        if (swapRows)
        {
            id += "-row-order-fault";
            probe = new VerificationProbe(Fault: "valve-row-order", TextPage: 100,
                PageText: "VX-0295+1.00CheckedVX-0296−1.01");
        }
        if (displaceDestination)
        {
            id += "-destination-fault";
            probe = new VerificationProbe(Fault: "valve-destination", LinkId: "valve-open-authorisation",
                LinkTarget: "valve-authorisation", ChangedLinkPoint: new(103, 410, 228));
        }
        return new StressCase(id, "Valve records, a three-digit folio boundary and independently measured closing destinations.",
            Document("Valve exchange audit", index, body, authorisation) with { Theme = theme }, 103, Probe: probe,
            InkRegions: ValveInkRegions(length, swapRows));
    }

    private static ImmutableArray<RasterInkRegion> ValveInkRegions(int length, bool swapRows)
    {
        var result = ImmutableArray.CreateBuilder<RasterInkRegion>();
        int[] lateRows = [3, 2, 2, length == 299 ? 1 : 0];
        for (var index = 0; index < lateRows.Length; index++)
        {
            var page = 99 + index;
            var count = lateRows[index];
            if (count > 0)
                result.Add(new(page, new PdfBox(24, 19, 40, 9)));
            for (var row = 1; row <= count; row++)
            {
                var y = 19 + 18 * row;
                result.Add(new(page, new PdfBox(24, y, 42, 9)));
                result.Add(new(page, new PdfBox(80, y, 51, 9)));
                result.Add(new(page, new PdfBox(133, y, 49, 9), HasInk: !(page == 100 && row == (swapRows ? 1 : 2))));
            }
            result.Add(new(page, new PdfBox(24, 82, 50, 9), HasInk: page != 99));
            result.Add(new(page, new PdfBox(24, 94, 50, 9)));
        }
        var balanceY = length == 298 ? 18 : 54;
        result.Add(new(102, new PdfBox(24, balanceY + 1, 60, 12)));
        result.Add(new(102, new PdfBox(24, balanceY + 17, 93, 10)));
        result.Add(new(103, new PdfBox(60, 277, 70, 15)));
        result.Add(new(103, new PdfBox(410, 277, 70, 15)));
        result.Add(new(103, new PdfBox(60, 320, 140, 11)));
        result.Add(new(103, new PdfBox(410, 320, 115, 11)));
        result.Add(new(103, new PdfBox(320, 278, 58, 60), HasInk: false));
        return result.ToImmutable();
    }

    private static Dictionary<string, VerificationPoint> ValveWitnesses(int size) => new()
    {
        ["valve-index"] = new(1, 36, 756),
        ["valve-records"] = new(2, 24, 132),
        ["valve-balance"] = new(102, 24, size == 298 ? 132 : 96),
        ["valve-authorisation"] = new(103, 60, 228),
        ["valve-neighbor"] = new(103, 410, 228)
    };

    internal static IReadOnlyDictionary<int, List<string>> VerifyValveAudit(string id, PdfInspector pdf)
    {
        var length = id == "pagination-valve-audit-298" ? 298 : 299;
        var reading = new BusinessReadback(pdf);
        var rows = reading.Root.Descendants("/Table").Single().Children;
        if (reading.Pages.Length != 103 || rows.Length != length + 1 ||
            !rows[0].Children.Select(cell => cell.Value.Text).SequenceEqual(["Valve", "Change", "Status"]))
            throw new InvalidDataException("Valve archive page count, row count or header differs.");

        var expectedPages = new Dictionary<int, List<string>>();
        var amountControl = id.EndsWith("-amount-fault", StringComparison.Ordinal);
        var rowOrderControl = id.EndsWith("-row-order-fault", StringComparison.Ordinal);
        decimal total = 0;
        for (var index = 1; index <= length; index++)
        {
            var cells = rows[index].Children.Select(child => child.Value).ToArray();
            if (cells.Length != 3)
                throw new InvalidDataException("A valve record must contain three cells.");
            var adjacent = index is 295 or 296;
            var referenceIndex = rowOrderControl && adjacent ? 591 - index : index;
            var refValue = FormattableString.Invariant($"VX-{referenceIndex:0000}");
            var valueIndex = amountControl && adjacent ? 591 - index : referenceIndex;
            var expectedAmount = valueIndex == 299 ? "+102.99" : valueIndex % 2 == 0 ? "−1.01" : "+1.00";
            var expectedPage = index <= 294 ? 2 + (index - 1) / 3 : index <= 296 ? 100 : index <= 298 ? 101 : 102;
            var written = decimal.Parse(cells[1].Text.Replace('−', '-'), NumberStyles.Number | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture);
            if (cells[0].Text != refValue || cells[1].Text != expectedAmount ||
                cells[2].Text != (referenceIndex == 296 ? "" : "Checked") ||
                !rows[index].Value.Pages.SequenceEqual([expectedPage - 1]))
                throw new InvalidDataException("Valve record differs on the authored physical page: " + refValue);
            total += written;
            if (!expectedPages.TryGetValue(expectedPage - 1, out var markers))
                expectedPages.Add(expectedPage - 1, markers = []);
            markers.Add(refValue);
        }
        var expectedTotal = length == 298 ? -1.49m : 101.50m;
        var expectedClosing = length == 298 ? "Closing balance: −1.49" : "Closing balance: +101.50";
        if (total != expectedTotal ||
            !reading.Pages[101].Contains(expectedClosing, StringComparison.Ordinal) ||
            !reading.Pages[102].Contains("Authorisation VA-103", StringComparison.Ordinal))
            throw new InvalidDataException("The valve audit closing sections or arithmetic differ.");
        return expectedPages;
    }
}
